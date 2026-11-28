import { expect, test } from "@playwright/test";

import { randomCnpj, signIn } from "./sign-in";

// Clients Acceptance Examples 1, 2 and 7 (docs/specs/clients-and-matters.md), through the screens. Synthetic data only.
// Fields are found by accessible name (what screen readers announce), so the required-field asterisk is not part of it.
test("a lawyer adds a client, sees field errors, finds it and closes it with a reason", async ({ page }) => {
  await signIn(page, "bruno.lawyer");
  const name = `Empresa E2E ${Date.now()}`;

  await page.getByRole("link", { name: "Clientes" }).click();
  await page.getByRole("link", { name: "Novo cliente" }).click();

  // A CNPJ with wrong check digits is refused on the CNPJ field.
  await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill("11.222.333/0001-82");
  await page.getByRole("textbox", { name: "Razão social" }).fill(name);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByText("CNPJ inválido.")).toBeVisible();

  // With a valid (alphanumeric) CNPJ it is saved and gets a client number.
  await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
  await page.getByRole("textbox", { name: "Logradouro" }).fill("Rua de Teste");
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText(name);
  await expect(page.getByTestId("client-status")).toHaveText("Em andamento");

  // Closing needs a reason.
  await page.getByRole("button", { name: "Encerrar" }).click();
  await page.getByRole("textbox", { name: "Motivo" }).fill("Contrato encerrado");
  await page.getByRole("button", { name: "Confirmar" }).click();
  await expect(page.getByTestId("client-status")).toHaveText("Encerrado");

  // It can be found by name.
  await page.getByRole("link", { name: "Voltar para clientes" }).click();
  await page.getByRole("searchbox").fill(name);
  await page.getByRole("searchbox").press("Enter");
  await expect(page.getByRole("link", { name })).toBeVisible();
});
