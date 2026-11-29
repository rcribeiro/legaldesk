import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Tenant Settings (ADR-0035) on the shared demo Tenant: the spec saves the default Billing Increment (10) only, so specs
// running in parallel keep rounding to 10 minutes.
test("a Tenant Admin saves the time entry settings, and a category gets a daily hour limit", async ({ page }) => {
  await signIn(page, "ana.admin");
  const run = String(Date.now() % 100_000_000);

  await page.getByRole("link", { name: "Configurações", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Configurações" })).toBeVisible();
  const increment = page.getByRole("textbox", { name: "Unidade de tempo (minutos)" });
  await expect(increment).not.toBeDisabled();

  await increment.fill("0");
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByText("Informe um número inteiro de 1 a 60.")).toBeVisible();

  await increment.fill("10");
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("status")).toContainText("Configurações salvas");
  await expect(page.getByRole("combobox", { name: "Caso de férias" })).toBeVisible();

  // Categories: a Daily Hour Limit typed as h:mm.
  await page.getByRole("link", { name: "Categorias", exact: true }).click();
  await page.getByRole("button", { name: "Nova categoria" }).click();
  await page.getByRole("textbox", { name: "Sigla", exact: true }).fill(`L${run}`.slice(0, 10));
  await page.getByRole("textbox", { name: "Nome", exact: true }).fill(`Estagiário E2E ${run}`);
  await page.getByRole("textbox", { name: "Limite de horas por dia" }).fill("6");
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByText("Categoria salva.")).toBeVisible();
  await expect(page.getByRole("row", { name: new RegExp(`Estagiário E2E ${run}`) })).toContainText("6:00");
});
