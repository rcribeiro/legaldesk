import { expect, type Page, test } from "@playwright/test";

import { randomCnpj, signIn } from "./sign-in";

async function createClient(page: Page, name: string) {
  await page.goto("/clients/new");
  await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
  await page.getByRole("textbox", { name: "Razão social" }).fill(name);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText(name);
}

// Matter Acceptance Examples 6 and 8 (docs/specs/clients-and-matters.md), through the screens. Synthetic data only.
test("a billing user opens a matter split between two payors and blocks its time entries", async ({ page }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now();
  const payor = `Pagadora E2E ${stamp}`;
  const client = `Cliente E2E ${stamp}`;
  await createClient(page, payor);
  await createClient(page, client);

  await page.getByRole("link", { name: "Novo caso" }).click();
  await page.getByRole("textbox", { name: "Título" }).fill("Consultoria contínua");

  // Two payors at 60% + 30% are refused: the shares must add up to 100%.
  for (const name of [client, payor]) {
    await page.getByRole("searchbox", { name: "Adicionar pagador" }).fill(name);
    await page.getByRole("option", { name: new RegExp(name) }).click();
  }
  const shares = page.getByRole("spinbutton", { name: /^Percentual \(%\)/ });
  await shares.nth(0).fill("60");
  await shares.nth(1).fill("30");
  await expect(page.getByTestId("payors-total")).toContainText("Faltam 10");
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByText("A soma dos percentuais dos pagadores deve ser 100%.")).toBeVisible();

  // 60% + 40% is accepted.
  await shares.nth(1).fill("40");
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria contínua");

  // Blocking time entries needs a reason and keeps the matter open.
  await page.getByRole("button", { name: "Bloquear horas" }).click();
  await page.getByRole("textbox", { name: /Motivo/ }).fill("Aguardando contrato");
  await page.getByRole("button", { name: "Confirmar" }).click();
  await expect(page.getByTestId("matter-status")).toContainText("Em andamento");
  await expect(page.getByTestId("matter-status")).toContainText("Lançamento de horas bloqueado");
});
