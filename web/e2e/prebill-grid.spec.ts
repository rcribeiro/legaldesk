import { expect, test, type Page } from "@playwright/test";

import { hourlyPrebill } from "./prebill-fixture";
import { signIn } from "./sign-in";

/**
 * The review grid v2 (docs/specs/prebill-review-ux-v2.md §2.5, §3, §4.4; build step 3), as diego.billing (Faturista): the 14
 * columns with every field of an entry on one row, the totals row and the pager always on screen, the spreadsheet focus (arrows,
 * Home/End, Ctrl+End), "Ir para a linha", the density and the optional columns remembered for him, and Todos os casos grouped by
 * Matter. An hourly arrangement with two 1-hour entries at R$ 400,00, set up through the API by ana.admin. Synthetic data only.
 */

async function onePageNoScroll(page: Page) {
  const overflow = await page.evaluate(() => {
    const main = document.getElementById("main")!;
    return {
      down: main.scrollHeight - main.clientHeight,
      sideways: document.documentElement.scrollWidth - document.documentElement.clientWidth,
    };
  });
  expect(overflow.down).toBeLessThanOrEqual(1);
  expect(overflow.sideways).toBeLessThanOrEqual(1);
}

test.describe("at 1366×768", () => {
  test.use({ viewport: { width: 1366, height: 768 } });

  test("Diego reads every field of an entry on one row, moves cell by cell, jumps to a line and keeps his density and columns", async ({
    browser,
    page,
  }) => {
    test.setTimeout(180_000);
    const admin = await browser.newPage();
    await signIn(admin, "ana.admin");
    const { prebillId, matterId } = await hourlyPrebill(admin);
    await admin.close();

    await signIn(page, "diego.billing");
    await page.goto(`/prebills/${prebillId}/matters/${matterId}`);
    const grid = page.getByRole("grid");
    const lines = page.getByTestId("prebill-line");
    await expect(lines).toHaveCount(2);

    // Every column of §3 (with amounts: Diego sees them), one row per entry.
    const header = (id: string) => grid.locator(`[role=columnheader][data-column='${id}']`);
    for (const [id, text] of [
      ["day", "Data"],
      ["billedAs", "Cobrar como"],
      ["cat", "Cat."],
      ["activity", "Tipo de atividade"],
      ["narrative", "Descrição"],
      ["worked", "Trab."],
      ["billable", "Revis."],
      ["productive", "Prod."],
      ["rate", "Taxa"],
      ["value", "Valor"],
      ["situation", "Situação"],
    ] as const) {
      await expect(header(id)).toHaveText(text);
    }
    const first = lines.first();
    const cell = (id: string) => first.locator(`[data-column='${id}']`);
    await expect(cell("billedAs")).toContainText("Advogada Horas");
    await expect(cell("cat")).toHaveText(/^H\d+/);
    await expect(cell("narrative")).toContainText("Pesquisa fictícia");
    await expect(cell("worked")).toHaveText("1,00");
    await expect(cell("billable")).toHaveText("1,00");
    await expect(cell("rate")).toHaveText("400,00");
    await expect(cell("value")).toHaveText("400,00");
    await expect(cell("situation")).toHaveText("Cobrável");

    // The totals row and the pager, both on screen without scrolling the page.
    await expect(page.getByTestId("grid-totals-lines")).toHaveText("2 lançamentos");
    await expect(page.getByTestId("grid-totals-billable")).toHaveText("2,00");
    await expect(page.getByTestId("grid-totals-value")).toHaveText("800,00");
    await expect(page.getByTestId("grid-totals")).toBeInViewport();
    await expect(page.getByTestId("pager-position")).toHaveText("Lançamentos 1–2 de 2");
    await expect(page.getByTestId("pager-page")).toHaveText("Página 1 de 1");
    await expect(page.getByTestId("pager-position")).toBeInViewport();
    await onePageNoScroll(page);

    // The focused cell moves as in a spreadsheet.
    await grid.focus();
    await expect(grid).toHaveAttribute("aria-activedescendant", /-r0-c0$/);
    await page.keyboard.press("ArrowRight");
    await expect(grid).toHaveAttribute("aria-activedescendant", /-r0-c1$/);
    await page.keyboard.press("End");
    const columns = await grid.locator("[role=columnheader]").count();
    await expect(grid).toHaveAttribute("aria-activedescendant", new RegExp(`-r0-c${columns - 1}$`));
    await page.keyboard.press("Control+End");
    await expect(grid).toHaveAttribute("aria-activedescendant", new RegExp(`-r1-c${columns - 1}$`));
    await page.keyboard.press("Home");
    await page.keyboard.press("Control+Home");
    await expect(grid).toHaveAttribute("aria-activedescendant", /-r0-c0$/);

    // Ir para a linha: a number out of range says why; line 2 is focused.
    const goTo = page.getByTestId("pager-goto");
    await goTo.fill("9");
    await goTo.press("Enter");
    await expect(page.getByRole("alert").filter({ hasText: "Digite um número de 1 a 2." })).toBeVisible();
    await goTo.fill("2");
    await goTo.press("Enter");
    await expect(page.getByTestId("pager-focused")).toHaveText("Linha focada: #2");
    await expect(grid).toHaveAttribute("aria-activedescendant", /-r1-c0$/);

    // Density: comfortable rows, remembered after a reload; then back to compact.
    await page.getByTestId("grid-density").click();
    await page.getByTestId("grid-density-comfortable").click();
    await expect(grid).toHaveAttribute("data-density", "comfortable");
    expect((await first.boundingBox())!.height).toBeCloseTo(44, 0);
    await page.reload();
    await expect(page.getByRole("grid")).toHaveAttribute("data-density", "comfortable");
    await page.getByTestId("grid-density").click();
    await page.getByTestId("grid-density-compact").click();
    await expect(page.getByRole("grid")).toHaveAttribute("data-density", "compact");
    expect((await page.getByTestId("prebill-line").first().boundingBox())!.height).toBeCloseTo(24, 0);

    // Optional columns: Profissional que trabalhou on, then off again.
    await page.getByTestId("grid-columns").click();
    await page.getByTestId("grid-column-worker").click();
    await page.keyboard.press("Escape");
    await expect(header("worker")).toHaveText("Profissional que trabalhou");
    await expect(page.getByTestId("prebill-line").first().locator("[data-column='worker']")).toContainText(
      "Advogada Horas",
    );
    await page.getByTestId("grid-columns").click();
    await page.getByTestId("grid-column-worker").click();
    await page.keyboard.press("Escape");
    await expect(header("worker")).toHaveCount(0);

    // Todos os casos: the listed Matters' entries, a title row per Matter, the totals over them; the title opens the Matter.
    await page.getByTestId("nav-all").click();
    await expect(page.getByTestId("grid-group")).toHaveCount(1);
    await expect(page.getByTestId("prebill-line")).toHaveCount(2);
    await expect(page.getByTestId("grid-totals-lines")).toHaveText("2 lançamentos em 1 casos");
    await expect(page.getByTestId("lines-read-only")).toBeVisible();
    await onePageNoScroll(page);
    await page.getByTestId("grid-group-open").click();
    await expect(page).toHaveURL(new RegExp(`/prebills/${prebillId}/matters/${matterId}`));
  });
});

test.describe("at 390 px (a phone)", () => {
  test.use({ viewport: { width: 390, height: 844 } });

  test("Diego's grid scrolls sideways inside itself; the page doesn't, and the pager stays on screen", async ({
    browser,
    page,
  }) => {
    test.setTimeout(180_000);
    const admin = await browser.newPage();
    await signIn(admin, "ana.admin");
    const { prebillId, matterId } = await hourlyPrebill(admin);
    await admin.close();

    await signIn(page, "diego.billing");
    await page.goto(`/prebills/${prebillId}/matters/${matterId}`);
    await expect(page.getByTestId("prebill-line")).toHaveCount(2);
    await expect(page.getByTestId("pager-position")).toBeInViewport();
    await expect(page.getByTestId("grid-totals")).toBeVisible();
    await onePageNoScroll(page);
    const grid = page.getByRole("grid");
    expect(await grid.evaluate((element) => element.scrollWidth > element.clientWidth)).toBe(true);
  });
});
