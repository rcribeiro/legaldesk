import { expect, test } from "@playwright/test";

import { hourlyPrebill } from "./prebill-fixture";
import { signIn } from "./sign-in";

/**
 * The review workspace's detail panel (docs/specs/prebill-review-ux-v2.md §2.4; build step 6), as elisa.billingadmin (Administrador de
 * faturamento, who reviews any Pre-bill). Below 1500 px the panel starts closed; Detalhes (or I) opens it, and the optional columns
 * hide so the grid never scrolls sideways. The Lançamento tab follows the focused line: its fields with "era …" and a ↺ per field,
 * the Narrative saved with Ctrl+Enter, an instruction added, the line's history; the Caso tab shows the section's totals, Payors,
 * flow and instructions. I closes it again (the choice is remembered per User; it ends closed). Synthetic data, set up by ana.admin.
 */
test.describe("at 1366×768", () => {
  test.use({ viewport: { width: 1366, height: 768 } });

  test("Elisa opens the panel, puts a field back, edits the narrative, adds an instruction and reads the history", async ({
    browser,
    page,
  }) => {
    test.setTimeout(180_000);
    const admin = await browser.newPage();
    await signIn(admin, "ana.admin");
    const { prebillId, matterId } = await hourlyPrebill(admin);
    await admin.close();
    await signIn(page, "elisa.billingadmin");
    await page.goto(`/prebills/${prebillId}/matters/${matterId}`);
    const lines = page.getByTestId("prebill-line");
    await expect(lines).toHaveCount(2);
    const grid = page.getByRole("grid");
    const header = (id: string) => grid.locator(`[role=columnheader][data-column='${id}']`);

    // Closed at this width; Detalhes opens it beside the grid, and Cat. and Taxa make room.
    const panel = page.getByTestId("detail-panel");
    if (await panel.isVisible()) await page.getByTestId("lines-details").click(); // a previous run left it open
    await expect(panel).toHaveCount(0);
    await expect(header("cat")).toHaveCount(1);
    await page.getByTestId("lines-details").click();
    await expect(panel).toBeVisible();
    await expect(header("cat")).toHaveCount(0);
    await expect(header("rate")).toHaveCount(0);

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

    // The whole Narrative, saved with Ctrl+Enter: the grid's cell shows it.
    const narrative = panel.getByTestId("detail-narrative");
    await narrative.fill("Pesquisa revisada no painel");
    await narrative.press("Control+Enter");
    await expect(first.getByTestId("line-narrative")).toContainText("Pesquisa revisada no painel");

    // The line's history, newest first, names the Pre-bill it was changed on.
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

    // I (with the grid focused) closes it; the columns come back.
    await first.locator("[data-column='ord']").click();
    await page.keyboard.press("i");
    await expect(panel).toHaveCount(0);
    await expect(header("cat")).toHaveCount(1);
  });
});
