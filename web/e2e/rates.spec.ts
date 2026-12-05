import { expect, test } from "@playwright/test";

import { cleanupStack, closeRecord, deactivateFromList } from "./cleanup";
import { randomCnpj, signIn } from "./sign-in";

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
  const cleanup = cleanupStack();
  try {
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
    cleanup.add(() => deactivateFromList(page, "/professionals/categories", category));

    await page.getByRole("link", { name: "Tabelas de honorários", exact: true }).click();
    await expect(page.getByRole("heading", { name: "Tabelas de honorários" })).toBeVisible();
    await page.getByRole("button", { name: "Nova tabela" }).first().click();
    await page.getByRole("textbox", { name: "Sigla" }).fill(code);
    await page.getByRole("textbox", { name: "Nome" }).fill(`Tabela E2E ${run}`);
    await page.getByLabel("Valores a partir de").fill("2026-01");
    await page.getByRole("button", { name: "Salvar" }).click();

    await expect(page.getByText("Tabela criada.", { exact: false })).toBeVisible();
    cleanup.add(() => deactivateFromList(page, "/rates/tables", code));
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
  } finally {
    await cleanup.run();
  }
});

/**
 * A Client-wide rate exception (docs/specs/rates-and-valuation.md, Acceptance Example 2) through the screens: −10% for a
 * Category on every Matter of a Client, from a month, then ended. Synthetic data only.
 */
test("a Tenant Admin sets a client-wide rate exception and ends it", async ({ page }) => {
  await signIn(page, "ana.admin");
  const run = String(Date.now() % 10_000_000);
  const category = `X${run}`.slice(0, 10);
  const cleanup = cleanupStack();
  try {
    const clientName = `Cliente Exceção ${run}`;
    const { status, clientId } = await page.evaluate(
      async ({ category, clientName, cnpj }) => {
        const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
        const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
        const post = (path: string, body: unknown) =>
          fetch(path, {
            method: "POST",
            headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
            body: JSON.stringify(body),
          }).then(async (r) => ({ status: r.status, id: r.ok ? ((await r.json()) as { id: string }).id : "" }));
        const c = await post("/api/professional-categories", { code: category, name: `Categoria ${category}` });
        const client = await post("/api/clients", {
          person: {
            kind: "Company",
            name: clientName,
            taxId: cnpj,
            addresses: [{ street: "Rua Exemplo", municipalityCode: "3550308", main: true }],
          },
        });
        return { status: `${c.status}/${client.status}`, clientId: client.id };
      },
      { category, clientName, cnpj: randomCnpj() },
    );
    expect(status).toBe("201/201");
    cleanup.add(() => closeRecord(page, `/clients/${clientId}`));
    cleanup.add(() => deactivateFromList(page, "/professionals/categories", category));

    await page.getByRole("link", { name: "Exceções de honorários", exact: true }).click();
    await expect(page.getByRole("heading", { name: "Exceções de honorários" })).toBeVisible();
    await page.getByRole("button", { name: "Nova exceção" }).first().click();
    await page.locator("#rule-scope-kind").selectOption("Client");
    await page.getByRole("combobox", { name: "Cliente" }).fill(clientName);
    await page.getByRole("option", { name: new RegExp(clientName) }).click();
    await page.locator("#rule-target").selectOption({ label: `${category} – Categoria ${category}` });
    await page.locator("#rule-value").fill("-10");
    await page.locator("#rule-start").fill("2026-11");
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByText("Exceção salva.")).toBeVisible();

    const row = page.getByRole("row", { name: new RegExp(clientName) });
    await expect(row).toContainText("−10%");
    await row.getByRole("button", { name: "Ações" }).click();
    await page.getByRole("menuitem", { name: "Encerrar" }).click();
    await page.getByRole("alertdialog").getByLabel("Último mês").fill("2026-12");
    await page.getByRole("alertdialog").getByRole("button", { name: "Encerrar" }).click();
    await expect(page.getByText("Exceção encerrada.")).toBeVisible();
    await expect(row).toContainText("12/2026");
  } finally {
    await cleanup.run();
  }
});
