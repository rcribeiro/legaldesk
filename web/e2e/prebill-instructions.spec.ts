import { expect, test } from "@playwright/test";

import { fixedFeeArrangement, generatedPrebill } from "./prebill-fixture";
import { signIn } from "./sign-in";

/**
 * Instructions and invoice texts (docs/specs/prebill-review.md §3.7, §3.15): the Faturista leaves a billing instruction on the
 * Pre-bill, writes the Pre-bill's invoice text and copies it to the Matter, edits the Matter's text on its page and deletes the
 * instruction, each confirmed by a banner and recorded in the history; a Sócio revisor sees them, with every input disabled and
 * why. Set up through the API with an administrator's session, on the shared demo Tenant. Synthetic data only.
 */
test("the Faturista writes instructions and invoice texts; a reviewing partner only reads them", async ({
  browser,
  page,
}) => {
  test.setTimeout(150_000);
  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  const setup = await fixedFeeArrangement(admin);
  const prebillId = await generatedPrebill(admin, setup.arrangementId);
  await admin.close();

  await signIn(page, "diego.billing");
  await page.goto(`/prebills/${prebillId}?tab=instructions`);
  const panel = page.getByRole("tabpanel");
  await expect(panel.getByText("Nenhuma instrução nem texto da fatura ainda.")).toBeVisible();
  await expect(panel.getByRole("button", { name: /Replicar para os casos/ })).toBeDisabled();

  await panel.getByTestId("instruction-text").fill("Faturar só depois do aceite do cliente");
  await panel.getByRole("button", { name: "Adicionar" }).click();
  await expect(panel.getByRole("status").filter({ hasText: "Instrução salva." })).toBeVisible();
  await expect(panel.getByTestId("instructions-list")).toContainText("Faturar só depois do aceite do cliente");

  await panel.getByLabel("Tipo", { exact: true }).selectOption("InvoiceText");
  await panel.getByTestId("instruction-text").fill("Honorários fixos do período");
  await panel.getByRole("button", { name: "Adicionar" }).click();
  await expect(panel.getByTestId("instructions-list")).toContainText("Honorários fixos do período");
  // A second invoice text for the pre-bill is refused, and the banner says to edit the one there (409 text-exists).
  await panel.getByTestId("instruction-text").fill("Outro texto da fatura");
  await panel.getByRole("button", { name: "Adicionar" }).click();
  await expect(panel.getByRole("alert").filter({ hasText: "A pré-fatura já tem esse texto." })).toBeVisible();
  await panel.getByRole("button", { name: /Replicar para os casos/ }).click();
  await page.getByRole("alertdialog").getByRole("button", { name: "Replicar para os casos" }).click();
  await expect(panel.getByRole("status").filter({ hasText: /Texto replicado: 1 casos receberam/ })).toBeVisible();

  // The Matter's text, edited in place on the detail panel's Caso tab (ux-v2 §2.4), by the Administrador de faturamento, who also
  // reviews any Pre-bill. At this width the panel opens as a dialog, for this visit only.
  const billingAdmin = await browser.newPage();
  await signIn(billingAdmin, "elisa.billingadmin");
  await billingAdmin.goto(`/prebills/${prebillId}?view=all&show=matters`);
  await billingAdmin.getByTestId("prebill-section").getByRole("link").first().click(); // the Matter's name (also Ações › Abrir)
  const detailPanel = billingAdmin.getByTestId("detail-panel");
  await expect(billingAdmin.getByTestId("lines-details")).toBeVisible();
  if (!(await detailPanel.isVisible())) await billingAdmin.getByTestId("lines-details").click(); // Detalhes (I)
  await detailPanel.getByTestId("detail-tab-case").click();
  const section = detailPanel.locator("[data-tour='instructions']");
  await expect(section.getByTestId("instructions-list")).toContainText("Honorários fixos do período");
  await section.getByRole("button", { name: "Editar: Texto da fatura" }).click();
  await section.getByRole("textbox", { name: "Texto" }).last().fill("Honorários fixos de janeiro e fevereiro");
  await section.getByRole("button", { name: "Salvar" }).click();
  await expect(section.getByTestId("instructions-list")).toContainText("Honorários fixos de janeiro e fevereiro");
  await detailPanel.getByTestId("detail-close").click(); // at this width the panel is a dialog over the workspace
  await expect(detailPanel).toHaveCount(0);
  await billingAdmin.close();

  // Delete the instruction with a DS confirmation; the history keeps each change.
  await page.getByRole("tab", { name: "Instruções" }).click();
  await page.getByRole("button", { name: "Excluir: Instrução ao faturamento" }).click();
  await page.getByRole("alertdialog").getByRole("button", { name: "Excluir" }).click();
  await expect(page.getByRole("status").filter({ hasText: "Instrução excluída." })).toBeVisible();
  await page.getByRole("tab", { name: "Histórico" }).click();
  await expect(page.getByTestId("prebill-history")).toContainText("Instruções e textos da fatura");

  const partner = await browser.newPage();
  await signIn(partner, "carla.partner");
  await partner.goto(`/prebills/${prebillId}?tab=instructions`);
  await expect(partner.getByTestId("instructions-list")).toContainText("Honorários fixos do período");
  await expect(partner.getByRole("button", { name: "Adicionar" })).toBeDisabled();
  await expect(partner.getByText("Seu perfil não permite revisar esta pré-fatura").first()).toBeVisible();
  await partner.close();
});
