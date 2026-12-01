import { expect, test } from "@playwright/test";

import { randomCpf, signIn } from "./sign-in";

// Professionals Acceptance Examples 1, 2 and 6 (docs/specs/professionals.md), through the screens. Synthetic data only.
test("a Tenant Admin adds a category, then a timekeeper for a new person, and deactivates it with a reason", async ({
  page,
}) => {
  await signIn(page, "ana.admin");
  const run = String(Date.now() % 100_000_000);
  const code = `E${run}`.slice(0, 10);
  const categoryName = `Categoria E2E ${run}`;
  const initials = `P${run}`.slice(0, 10);
  const name = `Profissional E2E ${run}`;

  // Categories: Administração › Categorias.
  await page.getByRole("link", { name: "Categorias", exact: true }).click();
  // .first(): with no Categories yet, the empty state offers the same button.
  await page.getByRole("button", { name: "Nova categoria" }).first().click();
  await page.getByRole("textbox", { name: "Sigla", exact: true }).fill(code);
  await page.getByRole("textbox", { name: "Nome", exact: true }).fill(categoryName);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByText("Categoria salva.")).toBeVisible();
  await expect(page.getByRole("row", { name: new RegExp(categoryName) })).toBeVisible();

  // A new Professional: first the Person (an individual with a CPF), then the Professional's fields.
  await page.getByRole("link", { name: "Profissionais", exact: true }).click();
  await page.getByRole("link", { name: "Novo profissional" }).click();
  await page.getByRole("button", { name: "Cadastrar nova pessoa" }).click();
  await page.getByRole("textbox", { name: "Nome", exact: true }).fill(name);
  await page.getByRole("textbox", { name: "CPF", exact: true }).fill(randomCpf());
  await page.getByRole("button", { name: "Cadastrar pessoa" }).click();
  await expect(page.getByText(name)).toBeVisible();

  await page.getByRole("textbox", { name: "Sigla", exact: true }).fill(initials);
  await page.getByRole("combobox", { name: "Categoria" }).selectOption({ label: `${categoryName} (${code})` });
  // Office and Practice Group are required (the demo Tenant's, `make seed`).
  await page.getByRole("searchbox", { name: "Unidade do escritório" }).fill("SP-DEMO");
  await page.getByRole("option", { name: /SP-DEMO/ }).click();
  await page.getByRole("searchbox", { name: "Grupo jurídico" }).fill("CONT");
  await page.getByRole("option", { name: /CONT/ }).click();
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText(initials);
  await expect(page.getByTestId("professional-status")).toHaveText("Ativo");
  await expect(page.getByRole("heading", { name: "Histórico mensal" })).toBeVisible();

  // Deactivating needs a reason; the status history shows it.
  await page.getByRole("button", { name: "Inativar" }).click();
  await page.getByRole("textbox", { name: "Motivo" }).fill("Deixou o escritório");
  await page.getByRole("button", { name: "Confirmar" }).click();
  await expect(page.getByTestId("professional-status")).toHaveText("Inativo");
  await expect(page.getByText("Deixou o escritório")).toBeVisible();

  // It is found by initials under the "Inativo" tab.
  await page.getByRole("link", { name: "Voltar para profissionais" }).click();
  await page.getByRole("main").getByRole("searchbox").fill(initials);
  await page.getByRole("main").getByRole("searchbox").press("Enter");
  await page.getByRole("tab", { name: /Inativo/ }).click();
  await expect(page.getByRole("link", { name })).toBeVisible();
});
