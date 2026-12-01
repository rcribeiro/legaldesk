import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Firm Holidays (ADR-0042) on the shared demo Tenant: a one-time holiday in a far year, so no other spec's business days change.
test("a Tenant Admin adds, edits and deletes a firm holiday", async ({ page }) => {
  await signIn(page, "ana.admin");
  const year = 2090 + (Date.now() % 9);
  const name = `Feriado E2E ${Date.now() % 100_000_000}`;

  await page.getByRole("link", { name: "Feriados do escritório", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Feriados do escritório" })).toBeVisible();

  await page.getByRole("button", { name: "Novo feriado" }).first().click();
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByText("Preenchimento obrigatório.").first()).toBeVisible();

  await page.locator("#holiday-date").fill(`${year}-03-15`);
  await page.getByRole("textbox", { name: "Nome", exact: true }).fill(name);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("status")).toContainText("Feriado salvo.");
  await expect(page.getByRole("heading", { name: `Ano ${year}` })).toBeVisible();
  const row = page.getByRole("row", { name: new RegExp(name) });
  await expect(row).toContainText(`15/03/${year}`);
  await expect(row).toContainText("Só nesta data");
  await expect(row).toContainText("Todo o escritório"); // the default scope (ADR-0054)

  // A state holiday shows its UF and is counted on its tab; tabs filter by scope.
  const stateName = `${name} SP`;
  await page.getByRole("button", { name: "Novo feriado" }).first().click();
  await page.locator("#holiday-date").fill(`${year}-07-09`);
  await page.getByRole("textbox", { name: "Nome", exact: true }).fill(stateName);
  await page.locator("#holiday-scope").selectOption("State");
  await page.getByLabel("Estado (UF)").selectOption("SP");
  await page.getByLabel("Horas sem expediente").fill("4");
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("status")).toContainText("Feriado salvo.");
  const stateRow = page.getByRole("row", { name: new RegExp(stateName) });
  await expect(stateRow).toContainText("SP");
  await expect(stateRow).toContainText("4 h sem expediente");
  await page.getByRole("tab", { name: /Estadual/ }).click();
  await expect(page.getByRole("cell", { name, exact: true })).toHaveCount(0); // the whole-firm one is filtered out
  await expect(stateRow).toBeVisible();
  await page.getByRole("tab", { name: /Todos/ }).click();
  await stateRow.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Excluir" }).click();
  await page.getByTestId("confirm-dialog").getByRole("button", { name: "Excluir" }).click();
  await expect(page.getByRole("status")).toContainText("Feriado excluído.");

  // The same day again is refused.
  await page.getByRole("button", { name: "Novo feriado" }).first().click();
  await page.locator("#holiday-date").fill(`${year}-03-15`);
  await page.getByRole("textbox", { name: "Nome", exact: true }).fill(`${name} bis`);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByText("Já existe um feriado neste dia.")).toBeVisible();
  await page.getByRole("button", { name: "Cancelar" }).click();

  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Editar" }).click();
  await page.getByRole("textbox", { name: "Nome", exact: true }).fill(`${name} alterado`);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("status")).toContainText("Feriado salvo.");

  const edited = page.getByRole("row", { name: new RegExp(`${name} alterado`) });
  await edited.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Excluir" }).click();
  await page.getByTestId("confirm-dialog").getByRole("button", { name: "Excluir" }).click();
  await expect(page.getByRole("status")).toContainText("Feriado excluído.");
  await expect(edited).toHaveCount(0);
});

// Import (ADR-0054 §9): the preview of a far year offers the national holidays by law and the suggested days checked.
test("a Tenant Admin previews a year's holidays to import", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.goto("/firm-holidays?year=2150");
  await expect(page.getByRole("heading", { name: "Ano 2150" })).toBeVisible();
  await page.getByRole("button", { name: "Importar feriados" }).click();
  await page.getByRole("button", { name: "Ver o que será importado" }).click();
  await expect(page.getByRole("checkbox", { name: "Tiradentes" })).toBeChecked();
  await expect(page.getByRole("checkbox", { name: "Carnaval (terça-feira)" })).toBeChecked(); // suggested days start ticked
  await expect(page.getByRole("row", { name: /Tiradentes/ })).toContainText("Lei federal");
  await page.getByRole("button", { name: "Cancelar" }).click();
});
