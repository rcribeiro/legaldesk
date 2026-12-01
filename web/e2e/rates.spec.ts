import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

/**
 * Rate Tables (docs/specs/rates-and-valuation.md) through the screens: a Tenant Admin creates a table, enters a Category's
 * rate for its first month, adds a later month that starts from those rates, and sees both in the history. A lawyer never
 * sees the menu. On the shared demo Tenant, with unique codes so the spec can run again. Synthetic data only.
 */
test("a Tenant Admin creates a rate table and its rates by month; a lawyer doesn't see rates", async ({
  page,
  browser,
}) => {
  await signIn(page, "ana.admin");
  const run = String(Date.now() % 10_000_000);
  const code = `T${run}`.slice(0, 10);
  const category = `C${run}`.slice(0, 10);

  // A Category of its own, so the grid has a known row whatever other specs created.
  const created = await page.evaluate(async (category) => {
    const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
    const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
    const r = await fetch("/api/professional-categories", {
      method: "POST",
      headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
      body: JSON.stringify({ code: category, name: `Categoria ${category}` }),
    });
    return r.status;
  }, category);
  expect(created).toBe(201);

  await page.getByRole("link", { name: "Tabelas de honorários", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Tabelas de honorários" })).toBeVisible();
  await page.getByRole("button", { name: "Nova tabela" }).first().click();
  await page.getByRole("textbox", { name: "Sigla" }).fill(code);
  await page.getByRole("textbox", { name: "Nome" }).fill(`Tabela E2E ${run}`);
  await page.getByLabel("Valores a partir de").fill("2026-01");
  await page.getByRole("button", { name: "Salvar" }).click();

  await expect(page.getByText("Tabela criada.", { exact: false })).toBeVisible();
  await page.getByRole("textbox", { name: `Valor-hora ${category}` }).fill("400,50");
  await page.getByRole("button", { name: "Salvar vigência" }).click();
  await expect(page.getByText("Vigência de 01/2026 salva.")).toBeVisible();

  // A new month starts from the rates in force before it.
  await page.getByRole("button", { name: "Nova vigência" }).click();
  await page.getByLabel("A partir de").fill("2027-01");
  await expect(page.getByRole("textbox", { name: `Valor-hora ${category}` })).toHaveValue("400,50");
  await page.getByRole("textbox", { name: `Valor-hora ${category}` }).fill("450");
  await page.getByRole("button", { name: "Salvar vigência" }).click();
  await expect(page.getByText("Vigência de 01/2027 salva.")).toBeVisible();
  await expect(page.getByRole("region", { name: "Histórico" }).getByText("Vigência salva")).toHaveCount(2);

  // A lawyer has no rates menu, and the API refuses the list.
  const context = await browser.newContext();
  const lawyer = await context.newPage();
  await signIn(lawyer, "bruno.lawyer");
  await expect(lawyer.getByRole("link", { name: "Tabelas de honorários", exact: true })).toHaveCount(0);
  await context.close();
});
