import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Fee Types (docs/specs/billing-arrangements.md §4) on the shared demo Tenant: a unique code per run, so the spec can run
// again on the same stack.
test("a Tenant Admin adds a fee type with its billing method, then deactivates it", async ({ page }) => {
  await signIn(page, "ana.admin");
  const run = String(Date.now() % 10_000_000);
  const code = `E${run}`.slice(0, 10);
  const name = `Mensalidade E2E ${run}`;

  await page.getByRole("link", { name: "Tipos de honorário", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Tipos de honorário" })).toBeVisible();
  // The seeded fee types are there: one per billing method.
  await expect(page.getByRole("cell", { name: "HORA", exact: true })).toBeVisible();

  await page.getByRole("button", { name: "Novo tipo de honorário" }).first().click();
  await page.getByRole("textbox", { name: "Código" }).fill(code);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByText("Preenchimento obrigatório.").first()).toBeVisible();

  await page.getByRole("textbox", { name: "Nome (português)" }).fill(name);
  await page.getByRole("combobox", { name: "Método de cobrança" }).selectOption({ label: "Fixo – parcelado" });
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByText("Tipo de honorário salvo.")).toBeVisible();

  const row = page.getByRole("row", { name: new RegExp(name) });
  await expect(row).toContainText("Fixo – parcelado");
  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Inativar" }).click();
  await expect(page.getByText("Tipo de honorário inativado", { exact: false })).toBeVisible();
  await expect(row).toContainText("Inativo");

  // Editing keeps the billing method locked.
  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Editar" }).click();
  await expect(page.getByRole("combobox", { name: "Método de cobrança" })).toBeDisabled();
});
