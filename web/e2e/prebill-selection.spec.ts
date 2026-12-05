import { expect, test, type Page } from "@playwright/test";

import { hourlyPrebill } from "./prebill-fixture";
import { signIn } from "./sign-in";

/**
 * The selection bar (docs/specs/prebill-review-ux-v2.md §2.3, build step 7a): with two lines checked the toolbar becomes the bar,
 * with their count, Billable Time and amount; Del zeroes both and Desfazer gives each its time back, except a line someone changed
 * meanwhile; Instrução… writes one instruction on each; keys typed in the panel's Descrição never act on lines; Esc clears the
 * selection. The bar keeps to one row at 1280, 1366 and 1600 with the panel. A March 2025 hourly Pre-bill with two one-hour entries at
 * R$ 400,00, set up with an administrator's session. Synthetic data only.
 */
test.use({ viewport: { width: 1366, height: 768 } });

async function checkTwo(page: Page) {
  const lines = page.getByTestId("prebill-line");
  await lines.nth(0).locator("[data-column='situation']").click();
  await page.keyboard.press(" ");
  await page.keyboard.press("ArrowDown");
  await page.keyboard.press(" ");
  await expect(page.getByTestId("selection-bar")).toBeVisible();
}

test("the billing administrator checks two lines, zeroes them with Del, undoes it, adds an instruction to both and clears the selection", async ({
  browser,
  page,
}) => {
  test.setTimeout(180_000);
  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  const { prebillId, matterId } = await hourlyPrebill(admin);
  await admin.close();

  // Elisa (Administrador de faturamento), as the detail panel's spec: the panel choice is a User Preference, and these tests open it.
  await signIn(page, "elisa.billingadmin");
  const url = `/prebills/${prebillId}/matters/${matterId}`;
  await page.goto(url);
  const lines = page.getByTestId("prebill-line");
  await expect(lines).toHaveCount(2);
  const [first, second] = [lines.nth(0), lines.nth(1)];
  // Closed at this width unless chosen (the choice is remembered; another test may have left it open).
  if (await page.getByTestId("detail-panel").isVisible()) await page.getByTestId("lines-details").click();
  await expect(page.getByTestId("selection-bar")).toHaveCount(0);

  // Space checks the focused line, ↓ and Space the next: the toolbar becomes the selection bar with what the two lines bill.
  await checkTwo(page);
  const bar = page.getByTestId("selection-bar");
  const summary = page.getByTestId("lines-selected");
  await expect(summary).toContainText("2 sel. · 2,00 h");
  await expect(summary).toContainText("800,00");
  // Short labels, the full act as the name; the key is not part of it.
  await expect(bar.getByRole("button", { name: "Marcar como revisado", exact: true })).toHaveAttribute(
    "aria-keyshortcuts",
    "R",
  );
  await expect(bar.getByRole("button", { name: "Zerar", exact: true })).toHaveAttribute(
    "aria-keyshortcuts",
    "Delete Backspace",
  );
  await expect(page.getByTestId("selection-live")).toHaveText(/2 selecionados · 2,00 h revisadas/);

  // Del: Zerar on both, confirmed with Desfazer; the summary follows the lines.
  await page.keyboard.press("Delete");
  const message = page.getByTestId("lines-message");
  await expect(message).toContainText("Zerar salvo em 2 lançamento(s)");
  await expect(summary).toContainText("0,00 h");
  await expect(first.getByTestId("line-edited")).toBeVisible();

  // Desfazer: each line's time back to its original, so neither is edited any more.
  await page.getByTestId("lines-undo").click();
  await expect(message).toContainText("Desfeito: tempo revisado de volta em 2 lançamentos.");
  await expect(first.getByTestId("line-minutes")).toHaveText("1,00");
  await expect(second.getByTestId("line-minutes")).toHaveText("1,00");
  await expect(page.getByTestId("line-edited")).toHaveCount(0);

  // Zerar again; meanwhile another session sets the first line to 0,5 h. Desfazer leaves that line as it is and puts the other back.
  await page.keyboard.press("Delete");
  await expect(message).toContainText("Zerar salvo em 2 lançamento(s)");
  const other = await browser.newPage();
  await signIn(other, "diego.billing");
  await other.goto(url);
  const otherFirst = other.getByTestId("prebill-line").first();
  await expect(otherFirst.getByTestId("line-minutes")).toHaveText("0,00", { timeout: 30_000 });
  await otherFirst.locator("[data-column='billable']").dblclick();
  await other.getByRole("textbox", { name: /Tempo revisado/ }).fill("0,5");
  await other.keyboard.press("Enter");
  await expect(other.getByTestId("lines-message")).toContainText("salvo");
  await other.close();
  await page.getByTestId("lines-undo").click();
  await expect(message).toContainText(
    "Desfeito em 1 de 2 lançamentos; os que mudaram depois de Zerar ficaram como estão.",
  );
  await expect(first.getByTestId("line-minutes")).toHaveText("0,50");
  await expect(second.getByTestId("line-minutes")).toHaveText("1,00");

  // Mais › Instrução…: one instruction on each checked line; the button names the count.
  if ((await bar.count()) === 0) await checkTwo(page);
  await page.getByTestId("line-more").click();
  await page.getByTestId("selection-instruction").click();
  const dialog = page.getByRole("dialog", { name: "Instrução ao faturamento para 2 lançamentos" });
  await page.getByTestId("selection-instruction-add").click();
  await expect(dialog.getByRole("alert")).toHaveText("Escreva a instrução.");
  await dialog.getByLabel("Instrução", { exact: true }).fill("Conferir com o cliente antes de faturar");
  await expect(page.getByTestId("selection-instruction-add")).toHaveText("Adicionar aos 2 lançamentos");
  await page.getByTestId("selection-instruction-add").click();
  await expect(dialog).toHaveCount(0);
  await expect(message).toContainText("Instrução adicionada a 2 lançamentos.");

  // Keys typed in the panel's Descrição stay text: R and Delete there act on no line.
  const panel = page.getByTestId("detail-panel");
  if (!(await panel.isVisible())) await page.getByTestId("lines-details").click();
  const narrative = page.locator("#detail-narrative-text");
  await narrative.click();
  await page.keyboard.press("End");
  await page.keyboard.type(" R");
  await page.keyboard.press("Delete");
  await page.keyboard.press("Backspace");
  await expect(narrative).toHaveValue(/ $/);
  await expect(second.getByTestId("line-minutes")).toHaveText("1,00");
  await expect(second.getByTestId("line-reviewed")).toHaveCount(0);
  await page.keyboard.press("Escape");
  // Closed again: the choice is remembered for the next test.
  if (await page.getByTestId("detail-panel").isVisible()) await page.getByTestId("lines-details").click();
  await expect(page.getByTestId("detail-panel")).toHaveCount(0);

  // ✕ clears the selection and gives the focus back to the grid; the toolbar of the focused line is back.
  if ((await bar.count()) === 0) await checkTwo(page);
  await page.getByTestId("selection-clear").click();
  await expect(bar).toHaveCount(0);
  await expect(page.getByRole("grid")).toBeFocused();
  await expect(summary).toHaveText("Lançamento em foco");
});

test("the selection bar keeps to one row at 1280, at 1366 and at 1600 with the panel open", async ({
  browser,
  page,
}) => {
  test.setTimeout(150_000);
  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  const { prebillId, matterId } = await hourlyPrebill(admin);
  await admin.close();

  await signIn(page, "elisa.billingadmin");
  for (const [width, withPanel] of [
    [1280, false],
    [1366, false],
    [1600, true],
  ] as const) {
    await page.setViewportSize({ width, height: 800 });
    await page.goto(`/prebills/${prebillId}/matters/${matterId}`);
    await expect(page.getByTestId("prebill-line")).toHaveCount(2);
    const panel = page.getByTestId("detail-panel");
    if ((await panel.isVisible()) !== withPanel) await page.getByTestId("lines-details").click();
    await checkTwo(page);
    const bar = page.getByTestId("selection-bar");
    const height = (await bar.boundingBox())!.height;
    const button = (await bar.getByTestId("line-zero").boundingBox())!.height;
    expect(height, `the bar wraps at ${String(width)} px`).toBeLessThan(button * 2);
  }
  // Closed again: the choice is remembered for the next test.
  await page.getByTestId("lines-details").click();
  await expect(page.getByTestId("detail-panel")).toHaveCount(0);
});
