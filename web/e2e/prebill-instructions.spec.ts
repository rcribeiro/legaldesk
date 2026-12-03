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

  await panel.getByLabel("Tipo").selectOption("InvoiceText");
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

  // The Matter's page shows its own text, edited in place.
  await page.getByRole("tab", { name: "Revisão" }).click();
  await page.getByTestId("all-view-matters").click();
  await page.getByTestId("prebill-section").getByRole("link").first().click(); // the Matter's name (also Ações › Abrir)
  await page.getByTestId("section-details-toggle").click(); // Totais, pagadores e instruções
  const section = page.locator("[data-tour='instructions']");
  await expect(section.getByTestId("instructions-list")).toContainText("Honorários fixos do período");
  await section.getByRole("button", { name: "Editar: Texto da fatura" }).click();
  await section.getByRole("textbox", { name: "Texto" }).last().fill("Honorários fixos de janeiro e fevereiro");
  await section.getByRole("button", { name: "Salvar" }).click();
  await expect(section.getByTestId("instructions-list")).toContainText("Honorários fixos de janeiro e fevereiro");
  await page.getByTestId("nav-all").click();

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
