import { expect, test, type Browser, type Locator, type Page } from "@playwright/test";

import { hourlyPrebill } from "./prebill-fixture";
import { signIn } from "./sign-in";

/**
 * The edited mark (docs/specs/prebill-review-ux-v2.md §8; build step 5), as diego.billing (Faturista): a line is edited while a field
 * differs from its original. The changed cell is tinted and says its original; typing the original back clears the mark; the ● opens
 * what changed, with a ↺ per field; O puts the focused line back; the navigator counts the section's edited lines. An hourly
 * arrangement with two 1-hour entries at R$ 400,00, set up through the API by ana.admin. Synthetic data only.
 */

async function setTime(page: Page, row: Locator, time: string) {
  // Type-to-edit (build step 4): a digit on the focused Revis. cell opens it; Enter saves.
  // (Esc first: a click on the cell already focused opens its editor.)
  await row.locator("[data-column='billable']").click();
  await page.keyboard.press("Escape");
  await page.keyboard.type(time);
  await page.keyboard.press("Enter");
  await expect(page.getByTestId("lines-message")).toContainText("Tempo revisado (cobrado) salvo");
}

async function openSection(browser: Browser, page: Page) {
  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  const { prebillId, matterId } = await hourlyPrebill(admin);
  await admin.close();
  await signIn(page, "diego.billing");
  await page.goto(`/prebills/${prebillId}/matters/${matterId}`);
  await expect(page.getByTestId("prebill-line")).toHaveCount(2);
  return matterId;
}

test.describe("at 1366×768", () => {
  test.use({ viewport: { width: 1366, height: 768 } });

  test("Diego sees what he changed, types a time back, restores one field from the ● and a line with O", async ({
    browser,
    page,
  }) => {
    test.setTimeout(180_000);
    const matterId = await openSection(browser, page);
    const first = page.getByTestId("prebill-line").first();
    const billable = first.locator('[data-column="billable"]');

    // 1:00 → 0:30: the row is edited, the time cell and the amount are tinted and say their originals; the navigator counts one.
    await setTime(page, first, "0:30");
    await expect(first).toHaveAttribute("data-edited", "");
    await expect(billable.locator("[data-changed]")).toHaveCount(1);
    await expect(billable).toHaveAttribute("title", /Original: 1,00/);
    await expect(first.locator('[data-column="value"] [data-changed]')).toHaveCount(1);
    await expect(first.locator('[data-column="day"] [data-changed]')).toHaveCount(0);
    const navRow = page.locator(`[data-testid="nav-row"][data-matter="${matterId}"]`);
    await expect(navRow.getByTestId("nav-edited")).toContainText("1 ed.");

    // Typed back by hand: the original again, so the mark goes away (a comparison, as in LegalDesk 12).
    await setTime(page, first, "1:00");
    await expect(first).not.toHaveAttribute("data-edited", "");
    await expect(first.getByTestId("line-edited")).toHaveCount(0);
    await expect(navRow.getByTestId("nav-edited")).toHaveCount(0);

    // The ● lists what changed; the ↺ of the time puts only it back.
    await setTime(page, first, "0:30");
    await first.getByTestId("line-edited").click();
    const changes = page.getByTestId("line-changes");
    await expect(changes.locator('[data-field="billableMinutes"]')).toContainText("Tempo revisado — era 1,00");
    await expect(changes.locator('[data-field="value"]')).toHaveAttribute("data-disabled", "");
    await changes.locator('[data-field="billableMinutes"]').click();
    await expect(page.getByTestId("lines-message")).toContainText("Voltar ao original salvo em 1 lançamento(s)");
    await expect(first.getByTestId("line-minutes")).toHaveText("1,00");
    await expect(first.getByTestId("line-edited")).toHaveCount(0);

    // O on the focused line: the whole line back (Enter saved the time and moved down a line, so ↑ goes back to it).
    await setTime(page, first, "0:30");
    await page.keyboard.press("ArrowUp");
    await expect(page.getByRole("grid")).toHaveAttribute("aria-activedescendant", (await billable.getAttribute("id"))!);
    await page.keyboard.press("o");
    await expect(page.getByTestId("lines-message")).toContainText("Voltar ao original salvo em 1 lançamento(s)");
    await expect(first.getByTestId("line-minutes")).toHaveText("1,00");
    await expect(first).not.toHaveAttribute("data-edited", "");
  });
});

test.describe("at 390 px (a phone)", () => {
  test.use({ viewport: { width: 390, height: 844 } });

  test("Diego's edited line shows its mark and goes back from the ●", async ({ browser, page }) => {
    test.setTimeout(180_000);
    await openSection(browser, page);
    const first = page.getByTestId("prebill-line").first();
    await setTime(page, first, "0:30");
    await expect(first.locator('[data-column="billable"] [data-changed]')).toHaveCount(1);
    await first.getByTestId("line-edited").click();
    const all = page.getByTestId("line-change-all");
    await expect(all).toBeInViewport();
    await all.click();
    await expect(page.getByTestId("lines-message")).toContainText("Voltar ao original salvo em 1 lançamento(s)");
    await expect(first.getByTestId("line-edited")).toHaveCount(0);
  });
});
