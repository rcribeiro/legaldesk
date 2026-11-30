import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

/** A valid CPF that no other run used (11 digits with check digits). */
function randomCpf(): string {
  const base = Array.from({ length: 9 }, () => Math.floor(Math.random() * 10));
  if (base.every((d) => d === base[0])) base[0] = (base[0]! + 1) % 10;
  const digit = (digits: number[]) => {
    const sum = digits.reduce((s, d, i) => s + d * (digits.length + 1 - i), 0);
    const rest = (sum * 10) % 11;
    return rest === 10 ? 0 : rest;
  };
  const d1 = digit(base);
  return [...base, d1, digit([...base, d1])].join("");
}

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
