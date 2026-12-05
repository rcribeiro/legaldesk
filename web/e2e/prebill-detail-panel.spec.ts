import { expect, test, type Browser, type Page } from "@playwright/test";

import { hourlyPrebill } from "./prebill-fixture";
import { signIn } from "./sign-in";

/**
 * The review workspace's detail panel (docs/specs/prebill-review-ux-v2.md §2.4; build step 6), as elisa.billingadmin (Administrador de
 * faturamento, who reviews any Pre-bill). Where the workspace has room it sits beside the grid: the navigator folds and the grid's
 * columns give way until they fit, so the grid never scrolls sideways (checked at 1366 and 1600 px). The Lançamento tab follows the
 * focused line: fields with "era …" and a ↺ per field, the Narrative (Ctrl+Enter or leaving the box saves), an instruction, the history;
 * the Caso tab shows the section. `i` typed in an editor is text, never the shortcut; Esc closes the panel and focus goes back to
 * Detalhes. Narrower, it is a dialog. Synthetic data, set up by ana.admin.
 */

async function openSection(browser: Browser, page: Page) {
  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  const { prebillId, matterId } = await hourlyPrebill(admin);
  await admin.close();
  await signIn(page, "elisa.billingadmin");
  await page.goto(`/prebills/${prebillId}/matters/${matterId}`);
  await expect(page.getByTestId("prebill-line")).toHaveCount(2);
}

/** How far the grid scrolls sideways (0: every column fits). */
const sideways = (page: Page) => page.getByRole("grid").evaluate((grid) => grid.scrollWidth - grid.clientWidth);

test("beside the grid: columns fit, fields, Narrative, instruction, history, Caso tab and the keyboard", async ({
  browser,
  page,
}) => {
  test.setTimeout(180_000);
  await page.setViewportSize({ width: 1366, height: 768 });
  await openSection(browser, page);
  const lines = page.getByTestId("prebill-line");
  const grid = page.getByRole("grid");
  const header = (id: string) => grid.locator(`[role=columnheader][data-column='${id}']`);
  const panel = page.getByTestId("detail-panel");
  const toggle = page.getByTestId("lines-details");

  // Closed at this width unless chosen (the choice is remembered; a previous run may have left it open).
  if (await panel.isVisible()) await toggle.click();
  await expect(panel).toHaveCount(0);
  await expect(header("cat")).toHaveCount(1);
  await toggle.click();
  await expect(panel).toBeVisible();
  await expect(panel).not.toHaveAttribute("data-modal", "");
  // Beside the grid: the navigator folds and the columns give way until none is cut.
  await expect(page.getByTestId("nav-row")).toHaveCount(0);
  await expect(header("cat")).toHaveCount(0);
  await expect(header("rate")).toHaveCount(0);
  await expect(header("billable")).toBeVisible();
  await expect(header("value")).toBeVisible();
  expect(await sideways(page)).toBeLessThanOrEqual(0);

  // The first line is focused: its fields, unchanged.
  const first = lines.first();
  await first.locator("[data-column='ord']").click();
  await expect(panel.getByTestId("detail-line")).toBeVisible();
  await expect(panel.getByTestId("detail-field-billable")).toContainText("1,00");
  await expect(panel.getByTestId("detail-was")).toHaveCount(0);

  // A time cut in the grid shows "era 1,00" in the panel; its ↺ puts only that field back.
  await first.locator("[data-column='billable']").click();
  await page.keyboard.press("Escape");
  await page.keyboard.type("0:30");
  await page.keyboard.press("Enter");
  await expect(page.getByTestId("lines-message")).toContainText("salvo");
  await first.locator("[data-column='ord']").click();
  await expect(panel.getByTestId("detail-field-billable")).toContainText("0,50");
  await expect(panel.getByTestId("detail-field-billable").getByTestId("detail-was")).toContainText("era 1,00");
  await panel.getByTestId("detail-field-billable").getByTestId("detail-restore-field").click();
  await expect(page.getByTestId("lines-message")).toContainText("Voltar ao original salvo em 1 lançamento(s)");
  await expect(panel.getByTestId("detail-field-billable")).toContainText("1,00");
  await expect(first).not.toHaveAttribute("data-edited", "");

  // `i` typed in the grid's Narrative editor is text, not the shortcut: the panel stays open.
  await first.locator("[data-column='narrative']").dblclick();
  await page.keyboard.press("End");
  await page.keyboard.type(" i");
  await expect(panel).toBeVisible();
  await page.keyboard.press("Escape");

  // The whole Narrative in the panel: `i` typed there is text too; Ctrl+Enter saves, and the grid's cell shows it.
  const narrative = panel.getByTestId("detail-narrative");
  await narrative.fill("Pesquisa revisada no painel");
  await narrative.press("End");
  await narrative.pressSequentially(" i");
  await expect(panel).toBeVisible();
  await narrative.press("Control+Enter");
  await expect(first.getByTestId("line-narrative")).toContainText("Pesquisa revisada no painel i");

  // Leaving the box saves too: typed, then the second line clicked, the first line's cell shows the text.
  await narrative.fill("Pesquisa salva ao sair");
  await lines.nth(1).locator("[data-column='ord']").click();
  await expect(first.getByTestId("line-narrative")).toContainText("Pesquisa salva ao sair");
  await first.locator("[data-column='ord']").click();

  // The line's history, newest first, names the Pre-bill it was changed on and who changed it.
  const history = page.getByTestId("detail-history");
  await expect(history.getByTestId("detail-history-row").first()).toContainText("Descrição alterada");
  await expect(history.getByTestId("detail-history-row").first()).toContainText("na pré-fatura");
  await expect(history).toContainText("Tempo revisado alterado");

  // An instruction to billing on this line.
  await panel.getByTestId("detail-instruction-text").fill("Descrever como reunião com o cliente");
  await panel.getByTestId("detail-instruction-add").click();
  await expect(panel.getByTestId("detail-instructions")).toContainText("Descrever como reunião com o cliente");

  // The Caso tab: totals, lines, flow and the Matter's instructions.
  await panel.getByTestId("detail-tab-case").click();
  await expect(panel.getByTestId("section-details")).toBeVisible();
  await expect(panel.getByTestId("case-lines")).toHaveText("2");
  await expect(panel.getByTestId("case-gross")).toContainText("R$");
  await expect(panel.locator("[data-tour='instructions']")).toBeVisible();

  // At 1600 px (the panel opens by default from 1500): still nothing cut, and more columns come back.
  await page.setViewportSize({ width: 1600, height: 900 });
  await expect(header("worked")).toBeVisible();
  expect(await sideways(page)).toBeLessThanOrEqual(0);
  await page.setViewportSize({ width: 1366, height: 768 });

  // Esc on the panel closes it and focus goes back to Detalhes; the columns and the navigator come back.
  await panel.getByTestId("detail-tab-case").focus();
  await page.keyboard.press("Escape");
  await expect(panel).toHaveCount(0);
  await expect(toggle).toBeFocused();
  await expect(header("cat")).toHaveCount(1);
  await expect(page.getByTestId("nav-row").first()).toBeVisible();

  // I with the grid focused opens it again; I closes it (it ends closed, as it starts at this width).
  await first.locator("[data-column='ord']").click();
  await page.keyboard.press("i");
  await expect(panel).toBeVisible();
  await first.locator("[data-column='ord']").click();
  await page.keyboard.press("i");
  await expect(panel).toHaveCount(0);
});

test("on a narrow workspace the panel is a dialog: focus inside, Esc closes it, focus back on Detalhes", async ({
  browser,
  page,
}) => {
  test.setTimeout(150_000);
  await page.setViewportSize({ width: 1180, height: 768 });
  await openSection(browser, page);
  const toggle = page.getByTestId("lines-details");
  await toggle.click();
  const dialog = page.getByRole("dialog", { name: "Painel de detalhes" });
  await expect(dialog).toBeVisible();
  await expect(dialog.getByTestId("detail-tab-line")).toBeFocused();
  // Tab stays inside the dialog.
  for (let n = 0; n < 6; n++) await page.keyboard.press("Tab");
  expect(await dialog.evaluate((d) => d.contains(document.activeElement))).toBe(true);
  await page.keyboard.press("Escape");
  await expect(dialog).toHaveCount(0);
  await expect(toggle).toBeFocused();
});
