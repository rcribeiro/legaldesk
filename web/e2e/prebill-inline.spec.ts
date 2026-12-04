import { expect, test, type Page } from "@playwright/test";

import { hourlyPrebill } from "./prebill-fixture";
import { accessToken, signIn } from "./sign-in";

/**
 * Inline editing in the review grid (docs/specs/prebill-review-ux-v2.md §4, §13.4; build step 4), as diego.billing (Faturista): a
 * time typed straight into its cell (type-to-edit) and saved with Tab, with Desfazer; a refusal shown under its cell; the Activity
 * Type changed in its combobox; Ctrl+D copying a time to a checked line; a Billing-Reviewed line read only until "Desfazer revisão
 * e editar". An hourly arrangement with two 1-hour entries at R$ 400,00, set up through the API by ana.admin, plus a second Activity
 * Type with a unique name. Synthetic data only.
 */

/** The alpha of an element's background: 1 is fully opaque. */
async function alphaOf(locator: import("@playwright/test").Locator): Promise<number> {
  const colour = await locator.evaluate((el) => getComputedStyle(el).backgroundColor);
  const parts = /rgba?\(([^)]+)\)/.exec(colour)?.[1]?.split(/[ ,/]+/) ?? [];
  return parts.length > 3 ? Number(parts[3]) : parts.length === 3 ? 1 : 0;
}

async function setUp(page: Page, browser: import("@playwright/test").Browser) {
  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  const fixture = await hourlyPrebill(admin);
  const name = `Reunião inline ${Date.now() % 100_000_000}`;
  const created = await admin.request.post("/api/activity-types", {
    headers: { Authorization: `Bearer ${await accessToken(admin)}` },
    data: { name },
  });
  expect(created.ok(), await created.text()).toBe(true);
  await admin.close();
  await signIn(page, "diego.billing");
  await page.goto(`/prebills/${fixture.prebillId}/matters/${fixture.matterId}`);
  await expect(page.getByTestId("prebill-line")).toHaveCount(2);
  return { ...fixture, activityName: name };
}

test.describe("at 1366×768", () => {
  test.use({ viewport: { width: 1366, height: 768 } });

  test("Diego types a time, changes the activity, sees a refusal in its cell, fills down with Ctrl+D and edits a reviewed line", async ({
    browser,
    page,
  }) => {
    test.setTimeout(180_000);
    const { activityName } = await setUp(page, browser);
    const lines = page.getByTestId("prebill-line");
    const first = lines.first();
    const second = lines.nth(1);
    const cell = (line: typeof first, id: string) => line.locator(`[data-column='${id}']`);
    const message = page.getByTestId("lines-message");
    const grid = page.getByRole("grid");

    // Type-to-edit: a digit on the focused Revis. cell opens it with that digit; Tab saves and goes to Prod.
    await cell(first, "billable").click();
    await page.keyboard.press("0");
    await page.keyboard.type(",5");
    await page.keyboard.press("Tab");
    await expect(message).toContainText("Tempo revisado (cobrado) salvo");
    await expect(message).toContainText("800,00");
    await expect(message).toContainText("600,00");
    await expect(first.getByTestId("line-minutes")).toHaveText("0,50");
    await expect(grid).toHaveAttribute("aria-activedescendant", (await cell(first, "productive").getAttribute("id"))!);

    // Desfazer puts the time back.
    await page.getByTestId("lines-undo").click();
    await expect(first.getByTestId("line-minutes")).toHaveText("1,00");

    // A refusal comes back in the cell: productive time above the time worked.
    await cell(first, "productive").click();
    await page.keyboard.press("5");
    await page.keyboard.press("Enter");
    await expect(page.getByTestId("cell-refusal")).toContainText("o tempo produtivo não pode passar do trabalhado");
    // It floats over the grid on an opaque surface, never see-through over the totals row under it.
    expect(await page.getByTestId("cell-refusal").evaluate((note) => getComputedStyle(note).backgroundColor)).not.toBe(
      "rgba(0, 0, 0, 0)",
    );
    await expect(first.getByTestId("line-productive")).not.toHaveText("5,00");

    // The Activity Type in its combobox: type part of the name, Enter chooses.
    await cell(first, "activity").dblclick();
    const combo = page.getByRole("combobox", { name: /Tipo de atividade/ });
    await expect(combo).toBeFocused();
    // Part of the name: its unique number, so Activity Types left by earlier runs (or a retry) don't match.
    await combo.fill(activityName.slice(-8));
    await expect(page.getByTestId("cell-combo-option").first()).toContainText(activityName);
    // Its list floats over the rows on a fully opaque surface (alpha 1), readable over the grid.
    expect(await alphaOf(page.getByTestId("cell-combo-options").locator(".."))).toBe(1);
    await page.keyboard.press("Enter");
    await expect(first.getByTestId("line-activity")).toHaveText(activityName);
    await expect(message).toContainText("Tipo de atividade salvo");

    // Ctrl+D: check the second line, focus the first line's time (1,5 typed there) and copy it down.
    await cell(first, "billable").click();
    await page.keyboard.type("1,5");
    await page.keyboard.press("Enter");
    // Above the 1,00 worked, so the grid flags it with ▲.
    await expect(first.getByTestId("line-minutes")).toHaveText("▲1,50");
    await page.keyboard.press(" ");
    await expect(second).toHaveAttribute("aria-selected", "true");
    await page.keyboard.press("ArrowUp");
    await page.keyboard.press("Control+d");
    await expect(message).toContainText("salvo em 1 lançamento(s)");
    await expect(second.getByTestId("line-minutes")).toHaveText("▲1,50");

    // A Billing-Reviewed line is read only; "Desfazer revisão e editar" opens its cell in one step.
    // The first line's Revis. cell is still focused (clicking it again would open its editor): R marks the line.
    await page.keyboard.press("Escape");
    await expect(grid).toHaveAttribute("aria-activedescendant", (await cell(first, "billable").getAttribute("id"))!);
    await page.keyboard.press("r");
    await expect(first.getByTestId("line-reviewed")).toBeVisible();
    await page.keyboard.press("Enter");
    await expect(page.getByTestId("cell-reviewed")).toContainText("marcado como revisado");
    await page.getByTestId("cell-undo-review").click();
    const editor = page.getByRole("textbox", { name: /Tempo revisado/ });
    await expect(editor).toBeFocused();
    await expect(first.getByTestId("line-reviewed")).toHaveCount(0);
    await editor.fill("2");
    await page.keyboard.press("Enter");
    await expect(first.getByTestId("line-minutes")).toHaveText("▲2,00");
  });

  test("Diego picks a day in the calendar under the Data cell, or types a short day; the whole date shows while editing", async ({
    browser,
    page,
  }) => {
    test.setTimeout(180_000);
    await setUp(page, browser);
    const lines = page.getByTestId("prebill-line");
    const day = (n: number) => lines.nth(n).locator("[data-column='day']");
    const message = page.getByTestId("lines-message");

    await day(0).dblclick();
    const editor = page.getByRole("textbox", { name: /^Data de/ });
    await expect(editor).toBeFocused();
    // The editor floats over its cell, as wide as a whole date: nothing of 10/03/2025 is cut by the 62 px column.
    await expect(editor).toHaveValue("10/03/2025");
    expect(
      await editor.evaluate((input: HTMLInputElement) => input.scrollWidth - input.clientWidth),
    ).toBeLessThanOrEqual(0);
    const picker = page.getByTestId("cell-date-editor");
    expect(await alphaOf(picker)).toBe(1);
    // The fee period is March 2025: no other month to go to, and it says so.
    await expect(picker.getByRole("button", { name: "Mês anterior" })).toBeDisabled();
    await expect(picker.getByRole("button", { name: "Próximo mês" })).toBeDisabled();
    await expect(picker).toContainText("01/03/2025 a 31/03/2025");

    // ↓ goes into the calendar on the day being edited; → the next day; Enter picks it and saves.
    await page.keyboard.press("ArrowDown");
    await expect(picker.locator("[data-day='2025-03-10']")).toBeFocused();
    await page.keyboard.press("ArrowRight");
    await page.keyboard.press("Enter");
    await expect(message).toContainText("Data salvo");
    await expect(day(0)).toContainText("11/03/25");

    // A short day typed on the cell still works: "12" is that day of the line's month.
    await day(1).click();
    await page.keyboard.type("12");
    await page.keyboard.press("Enter");
    await expect(day(1)).toContainText("12/03/25");
  });

  test("the totals row never cuts big totals: 1.000.000 entries, 1.234.567,50 h and R$ 987.654.321,00 at 1280 px", async ({
    browser,
    page,
  }) => {
    test.setTimeout(180_000);
    await page.setViewportSize({ width: 1280, height: 800 });
    // The summary of a Pre-bill a million lines long, as the server would answer it (same shape, bigger sums).
    await page.route(/\/api\/prebills\/[^/]+\/lines\/summary/, async (route) => {
      const response = await route.fetch();
      const body = (await response.json()) as Record<string, unknown>;
      await route.fulfill({
        response,
        json: { ...body, rows: 1_000_000, lines: 1_000_000, minutes: 74_074_050, value: 987_654_321 },
      });
    });
    await setUp(page, browser);
    const billable = page.getByTestId("grid-totals-billable");
    await expect(billable).toHaveText("1.234.567,50");
    await expect(page.getByTestId("grid-totals-value")).toHaveText("987.654.321,00");
    await expect(page.getByTestId("grid-totals-lines")).toContainText("1.000.000");
    for (const density of ["compact", "comfortable"]) {
      if (density !== "compact") {
        await page.getByTestId("grid-density").click();
        // Menus are opaque too.
        expect(await alphaOf(page.getByRole("menu"))).toBe(1);
        await page.getByTestId(`grid-density-${density}`).click();
      }
      for (const id of ["grid-totals-billable", "grid-totals-value", "grid-totals-lines"]) {
        // Each total fits its cell (which spans the empty columns beside it): nothing is clipped.
        const room = await page.getByTestId(id).evaluate((el) => {
          const cell = el.closest("[role='gridcell']")!;
          const style = getComputedStyle(cell);
          const inner = cell.clientWidth - parseFloat(style.paddingLeft) - parseFloat(style.paddingRight);
          return inner - el.getBoundingClientRect().width;
        });
        expect(room, `${id} in ${density}`).toBeGreaterThanOrEqual(0);
      }
    }
    await page.getByTestId("grid-density").click();
    await page.getByTestId("grid-density-compact").click();
  });
});

test.describe("at 390 px (a phone)", () => {
  test.use({ viewport: { width: 390, height: 844 } });

  test("Diego taps a time twice, types it and saves; the page doesn't scroll", async ({ browser, page }) => {
    test.setTimeout(180_000);
    await setUp(page, browser);
    const first = page.getByTestId("prebill-line").first();
    const billable = first.locator("[data-column='billable']");
    await billable.click();
    await billable.click();
    const editor = page.getByRole("textbox", { name: /Tempo revisado/ });
    await expect(editor).toBeFocused();
    await editor.fill("0:30");
    await page.keyboard.press("Enter");
    await expect(first.getByTestId("line-minutes")).toHaveText("0,50");
    await expect(page.getByTestId("lines-message")).toContainText("Tempo revisado (cobrado) salvo");
    await expect(page.getByTestId("pager-position")).toBeInViewport();
    const overflow = await page.evaluate(() => {
      const main = document.getElementById("main")!;
      return main.scrollHeight - main.clientHeight;
    });
    expect(overflow).toBeLessThanOrEqual(1);
  });
});
