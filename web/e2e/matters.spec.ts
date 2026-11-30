import { expect, type Page, test } from "@playwright/test";

import { randomCnpj, signIn } from "./sign-in";

async function createClient(page: Page, name: string) {
  await page.goto("/clients/new");
  await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
  await page.getByRole("textbox", { name: "Razão social" }).fill(name);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText(name);
}

// Matter Acceptance Example 8 (docs/specs/clients-and-matters.md), and its own Billing Arrangement (ADR-0045). Synthetic data only.
test("a billing user opens a matter, which gets its own billing arrangement, and blocks its time entries", async ({
  page,
}) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now();
  const client = `Cliente E2E ${stamp}`;
  await createClient(page, client);

  await page.getByRole("link", { name: "Novo caso" }).click();
  await page.getByRole("textbox", { name: "Título" }).fill("Consultoria contínua");
  await expect(page.getByText("Ao salvar, o caso recebe a sua própria regra de faturamento")).toBeVisible();
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria contínua");

  // The Billing card: its own arrangement bills every kind of item, and each kind can move to another arrangement.
  const card = page.getByRole("region", { name: "Faturamento" });
  await expect(card.getByRole("link", { name: /Consultoria contínua/ })).toHaveCount(4);
  await expect(card.getByRole("button", { name: /Trocar regra/ }).first()).toBeEnabled();

  // Blocking time entries needs a reason and keeps the matter open.
  await page.getByRole("button", { name: "Bloquear horas" }).click();
  await page.getByRole("textbox", { name: /Motivo/ }).fill("Aguardando contrato");
  await page.getByRole("button", { name: "Confirmar" }).click();
  await expect(page.getByTestId("matter-status")).toContainText("Em andamento");
  await expect(page.getByTestId("matter-status")).toContainText("Lançamento de horas bloqueado");
});
