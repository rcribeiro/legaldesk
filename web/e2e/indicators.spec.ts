import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Exchange Rates and Correction Indexes (docs/specs/billing-methods-m3b.md §3.5) on the shared demo Tenant: a far-future day and
// month, so no other spec's conversions change. The Banco Central is never called here (the import is off in CI).
test("a billing administrator enters an exchange rate and an index value; a lawyer only reads", async ({ page }) => {
  await signIn(page, "elisa.billingadmin");
  const year = 2190 + (Date.now() % 9);
  const day = `${year}-03-09`;

  await page.getByRole("link", { name: "Cotações e índices", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Cotações e índices" })).toBeVisible();

  // A typed rate: required fields, then saved and listed with its source.
  await page.getByRole("button", { name: "Informar cotação" }).click();
  await page.locator("#rate-value").fill("abc");
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByText("Use um número com vírgula, por exemplo 5,1234.")).toBeVisible();
  await page.locator("#rate-date").fill(day);
  await page.locator("#rate-value").fill("5,1234");
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("status")).toContainText("Cotação salva.");
  const row = page.getByRole("row", { name: new RegExp(`09/03/${year}`) });
  await expect(row).toContainText("5,1234");
  await expect(row).toContainText("Informada");

  // It is deleted, with a confirmation.
  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Excluir" }).click();
  await page.getByTestId("confirm-dialog").getByRole("button", { name: "Excluir" }).click();
  await expect(page.getByRole("status")).toContainText("Cotação excluída.");

  // An index value for a far month: typed, saved, then deleted.
  await page.goto(`/indicators?tab=indexes&year=${year}`);
  await page.locator("#index-pick").selectOption({ label: "IPCA · IPCA (IBGE)" });
  await expect(page.getByRole("heading", { name: `Valores de ${year}` })).toBeVisible();
  await page.locator(`#index-value-${year}-01-01`).fill("0,52");
  await page
    .getByRole("row", { name: new RegExp(`janeiro de ${year}`) })
    .getByRole("button", { name: "Salvar" })
    .click();
  await expect(page.getByRole("status")).toContainText("Valor salvo.");
  await expect(page.getByRole("row", { name: new RegExp(`janeiro de ${year}`) })).toContainText("Informado");
  await page.getByRole("button", { name: `Excluir valor janeiro de ${year}` }).click();
  await page.getByTestId("confirm-dialog").getByRole("button", { name: "Excluir" }).click();
  await expect(page.getByRole("status")).toContainText("Valor excluído.");
});

test("a lawyer reads Cotações e índices from the menu and can't change them", async ({ page }) => {
  await signIn(page, "bruno.lawyer");
  await page.getByRole("link", { name: "Cotações e índices", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Cotações e índices" })).toBeVisible();
  await expect(page.getByRole("button", { name: "Informar cotação" })).toBeDisabled();
  await expect(page.getByRole("button", { name: "Importar agora" })).toBeDisabled();
  await expect(
    page.getByText("Somente consulta: seu perfil não permite alterar cotações, índices ou moedas."),
  ).toBeVisible();
  // "Para" waits for "De": the list filters a pair, or one currency on either side.
  await expect(page.locator("#rates-to")).toBeDisabled();
  await page.locator("#rates-from").selectOption("USD");
  await expect(page.locator("#rates-to")).toBeEnabled();
});
