import { expect, test } from "@playwright/test";

import { hourlyPrebill } from "./prebill-fixture";
import { signIn } from "./sign-in";

/**
 * The selection bar (docs/specs/prebill-review-ux-v2.md §2.3, build step 7a): with two lines checked the toolbar becomes the bar,
 * with their count, Billable Time and amount; Del zeroes both and Desfazer gives each its time back; Instrução… writes one
 * instruction on each; Esc clears the selection and the toolbar of the focused line comes back. A March 2025 hourly Pre-bill with two
 * one-hour entries at R$ 400,00, set up with an administrator's session. Synthetic data only.
 */
test.use({ viewport: { width: 1366, height: 768 } });

test("the Faturista checks two lines, zeroes them with Del, undoes it, adds an instruction to both and clears the selection", async ({
  browser,
  page,
}) => {
  test.setTimeout(150_000);
  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  const { prebillId, matterId } = await hourlyPrebill(admin);
  await admin.close();

  await signIn(page, "diego.billing");
  await page.goto(`/prebills/${prebillId}/matters/${matterId}`);
  const lines = page.getByTestId("prebill-line");
  await expect(lines).toHaveCount(2);
  const [first, second] = [lines.nth(0), lines.nth(1)];
  await expect(page.getByTestId("selection-bar")).toHaveCount(0);

  // Space checks the focused line, ↓ and Space the next: the toolbar becomes the selection bar with what the two lines bill.
  await first.locator("[data-column='situation']").click();
  await page.keyboard.press(" ");
  await page.keyboard.press("ArrowDown");
  await page.keyboard.press(" ");
  const bar = page.getByTestId("selection-bar");
  await expect(bar).toBeVisible();
  const summary = page.getByTestId("lines-selected");
  await expect(summary).toContainText("2 selecionado(s)");
  await expect(summary).toContainText("2,00 h revisadas");
  await expect(summary).toContainText("800,00 cobráveis");
  await expect(bar.getByTestId("selection-activity")).toBeEnabled();
  await expect(bar.getByTestId("selection-billed-as")).toBeEnabled();

  // Del: Zerar on both, confirmed with Desfazer; the summary follows the lines.
  await page.keyboard.press("Delete");
  const message = page.getByTestId("lines-message");
  await expect(message).toContainText("Zerar salvo em 2 lançamento(s)");
  await expect(summary).toContainText("0,00 h revisadas");
  await expect(first.getByTestId("line-edited")).toBeVisible();

  // Desfazer: each line's time back to its original, so neither is edited any more.
  await page.getByTestId("lines-undo").click();
  await expect(message).toContainText("Desfeito: tempo revisado de volta em 2 lançamento(s).");
  await expect(first.getByTestId("line-minutes")).toHaveText("1,00");
  await expect(second.getByTestId("line-minutes")).toHaveText("1,00");
  await expect(page.getByTestId("line-edited")).toHaveCount(0);
  await expect(summary).toContainText("2,00 h revisadas");

  // Mais ações › Instrução…: one instruction on each checked line.
  await page.getByTestId("line-more").click();
  await page.getByTestId("selection-instruction").click();
  const dialog = page.getByRole("dialog", { name: "Instrução ao faturamento para 2 lançamento(s)" });
  await page.getByTestId("selection-instruction-add").click();
  await expect(dialog.getByRole("alert")).toHaveText("Escreva a instrução.");
  await dialog.getByLabel("Instrução", { exact: true }).fill("Conferir com o cliente antes de faturar");
  await page.getByTestId("selection-instruction-add").click();
  await expect(dialog).toHaveCount(0);
  await expect(message).toContainText("Instrução adicionada a 2 lançamento(s).");

  // Esc on the grid clears the selection: the toolbar of the focused line is back.
  await second.locator("[data-column='situation']").click();
  await page.keyboard.press("Escape");
  await expect(bar).toHaveCount(0);
  await expect(summary).toHaveText("Lançamento em foco");
});
