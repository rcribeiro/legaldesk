import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Reference Lists (docs/specs/pilot-fields.md §1) on the shared demo Tenant: entries with unique names, deactivated at the end.
test("a Tenant Admin adds, edits and deactivates reference list entries in a dialog", async ({ page }) => {
  await signIn(page, "ana.admin");
  const suffix = String(Date.now() % 100_000_000);
  const office = `Unidade E2E ${suffix}`;

  await page.getByRole("link", { name: "Tabelas de apoio", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Tabelas de apoio" })).toBeVisible();
  await expect(page.getByRole("tab", { name: "Unidades do escritório", exact: true })).toHaveAttribute(
    "aria-selected",
    "true",
  );

  await page.getByRole("button", { name: "Novo item" }).first().click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("button", { name: "Salvar" }).click();
  await expect(dialog.getByText("Preenchimento obrigatório.").first()).toBeVisible();
  await dialog.getByRole("textbox", { name: "Sigla" }).fill(`E${suffix}`);
  await dialog.getByRole("textbox", { name: "Nome", exact: true }).fill(office);
  await dialog.getByRole("textbox", { name: "Nome em inglês" }).fill(`E2E office ${suffix}`);
  await dialog.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("status").filter({ hasText: "Item salvo." })).toBeVisible();
  await expect(dialog).toHaveCount(0);

  // The same name again is refused, ignoring case.
  await page.getByRole("button", { name: "Novo item" }).first().click();
  await dialog.getByRole("textbox", { name: "Nome", exact: true }).fill(office.toUpperCase());
  await dialog.getByRole("button", { name: "Salvar" }).click();
  await expect(dialog.getByText("Outro item desta tabela já tem este nome.")).toBeVisible();
  await dialog.getByRole("button", { name: "Cancelar" }).click();

  await page.getByRole("searchbox", { name: "Buscar por nome ou sigla" }).fill(suffix);
  await page.getByRole("searchbox", { name: "Buscar por nome ou sigla" }).press("Enter");
  const row = page.getByRole("row", { name: new RegExp(office) });
  await expect(row).toContainText(`E2E office ${suffix}`);
  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Desativar" }).click();
  await expect(page.getByRole("status").filter({ hasText: "Item desativado." })).toBeVisible();
  await expect(row).toContainText("Inativo");

  // A sub-area belongs to an area chosen in the dialog.
  await page.getByRole("tab", { name: "Áreas jurídicas", exact: true }).click();
  await page.getByRole("button", { name: "Novo item" }).first().click();
  await dialog.getByRole("textbox", { name: "Nome", exact: true }).fill(`Área E2E ${suffix}`);
  await dialog.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("status").filter({ hasText: "Item salvo." })).toBeVisible();
  await page.getByRole("tab", { name: "Subáreas jurídicas", exact: true }).click();
  await page.getByRole("button", { name: "Novo item" }).first().click();
  await dialog.getByRole("combobox", { name: "Área jurídica", exact: true }).fill(`Área E2E ${suffix}`);
  await dialog.getByRole("option", { name: new RegExp(`Área E2E ${suffix}`) }).click();
  await dialog.getByRole("textbox", { name: "Nome", exact: true }).fill(`Subárea E2E ${suffix}`);
  await dialog.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("status").filter({ hasText: "Item salvo." })).toBeVisible();
  await expect(page.getByRole("row", { name: new RegExp(`Subárea E2E ${suffix}`) })).toContainText(
    `Área E2E ${suffix}`,
  );
});

test("a lawyer reads the lists but can't change them", async ({ page }) => {
  await signIn(page, "bruno.lawyer");
  await page.goto("/reference-lists");
  await expect(page.getByRole("heading", { name: "Tabelas de apoio" })).toBeVisible();
  await expect(page.getByRole("button", { name: "Novo item" })).toBeDisabled();
});
