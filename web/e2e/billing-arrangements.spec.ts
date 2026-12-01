import { expect, test } from "@playwright/test";

import { randomCnpj, signIn } from "./sign-in";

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

// Billing Arrangements, Acceptance Examples 2 and 6 (docs/specs/billing-arrangements.md), through the screens. Synthetic data only.
test("a Tenant Admin splits a matter's arrangement between two payors and bills its expenses on another arrangement", async ({
  page,
}) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now();
  const payor = `Pagadora E2E ${stamp}`;
  const client = `Cliente Regra E2E ${stamp}`;
  for (const name of [payor, client]) {
    await page.goto("/clients/new");
    await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
    await page.getByRole("textbox", { name: "Razão social" }).fill(name);
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByRole("heading", { level: 1 })).toContainText(name);
  }
  await page.getByRole("link", { name: "Novo caso" }).click();
  await page.getByRole("textbox", { name: "Título" }).fill("Consultoria dividida");
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria dividida");
  const matterUrl = page.url();

  // Its own arrangement, from the Billing card.
  await page.getByRole("region", { name: "Faturamento" }).getByRole("link").first().click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria dividida");
  await expect(page.getByTestId("arrangement-status")).toContainText("Pronta para faturar");

  // 60% + 30% is refused; 60% + 40% is accepted.
  await page.getByRole("searchbox", { name: /Adicionar pagador/ }).fill(payor);
  await page.getByRole("option", { name: new RegExp(payor) }).click();
  const shares = page.getByRole("spinbutton", { name: /^Percentual/ });
  await shares.nth(0).fill("60");
  await shares.nth(1).fill("30");
  await expect(page.getByTestId("payors-total")).toContainText("faltam 10");
  await page.getByRole("button", { name: "Salvar regra" }).click();
  await expect(page.getByText("A soma dos percentuais dos pagadores deve ser 100%.")).toBeVisible();
  await shares.nth(1).fill("40");
  await page.getByRole("button", { name: "Salvar regra" }).click();
  await expect(page.getByText("Regra de faturamento salva.")).toBeVisible();
  await expect(page.getByTestId("arrangement-status")).toContainText("Pronta para faturar");

  // A second arrangement for the client's expenses, then the matter's expenses move to it from next month.
  await page.goto("/billing-arrangements");
  await page.getByRole("link", { name: "Nova regra de faturamento" }).click();
  // The list has a "Cliente" filter too: wait for the editor, or the fill lands on the list just before it unmounts.
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Nova regra de faturamento");
  await page.getByRole("searchbox", { name: "Cliente" }).fill(client);
  await page.getByRole("option", { name: new RegExp(client) }).click();
  await page.getByRole("textbox", { name: "Nome" }).fill(`Despesas ${stamp}`);
  await page.getByRole("combobox", { name: "Tipo de honorário" }).selectOption({ index: 1 });
  await page.getByRole("button", { name: "Salvar regra" }).click();
  await expect(page.getByTestId("arrangement-status")).toContainText("Incompleta");
  await expect(page.getByText("nenhum caso coberto neste mês")).toBeVisible();

  await page.goto(matterUrl);
  const card = page.getByRole("region", { name: "Faturamento" });
  await card.getByRole("button", { name: "Trocar regra… Despesas" }).click();
  const target = page.locator("#move-arrangement option", { hasText: `Despesas ${stamp}` });
  await expect(target).toHaveCount(1);
  await page.getByRole("combobox", { name: /Nova regra/ }).selectOption((await target.getAttribute("value"))!);
  await page.getByRole("textbox", { name: "Motivo" }).fill("Despesas faturadas à parte");
  await page.getByRole("button", { name: "Confirmar" }).click();
  await expect(page.getByText("Regra trocada.")).toBeVisible();
  await expect(card.getByRole("link", { name: new RegExp(`Despesas ${stamp}`) })).toBeVisible();
});

// Invoice Contacts and per-Payor overrides (docs/specs/billing-arrangements.md §1.2, examples 7 and 8).
test("a Tenant Admin sends a payor's invoice to another person and bills that payor in its own currency", async ({
  page,
}) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now();
  const holding = `Holding E2E ${stamp}`;
  const contact = `Contabilidade E2E ${stamp}`;
  const client = `Cliente Contatos E2E ${stamp}`;
  for (const name of [holding, contact, client]) {
    await page.goto("/clients/new");
    await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
    await page.getByRole("textbox", { name: "Razão social" }).fill(name);
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByRole("heading", { level: 1 })).toContainText(name);
  }
  await page.getByRole("link", { name: "Novo caso" }).click();
  await page.getByRole("textbox", { name: "Título" }).fill("Consultoria com holding");
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria com holding");
  await page.getByRole("region", { name: "Faturamento" }).getByRole("link").first().click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria com holding");

  await page.getByRole("searchbox", { name: /Adicionar pagador/ }).fill(holding);
  await page.getByRole("option", { name: new RegExp(holding) }).click();
  const shares = page.getByRole("spinbutton", { name: /^Percentual/ });
  await shares.nth(0).fill("60");
  await shares.nth(1).fill("40");

  // The holding's own values and its billing contact.
  await page.getByRole("button", { name: `Contatos e valores próprios: ${holding}` }).click();
  const details = page.getByRole("region", { name: `Valores próprios deste pagador: ${holding}` });
  await expect(details).toContainText("Efetivo: BRL (da regra)");
  await details.getByRole("textbox", { name: "Moeda" }).fill("USD");
  await expect(details).toContainText("Efetivo: USD (deste pagador)");
  await expect(details).toContainText("Efetivo: Português (da regra)");
  const contacts = page.getByRole("region", { name: `Contatos de faturamento: ${holding}` });
  await contacts.getByRole("searchbox", { name: /Adicionar contato/ }).fill(contact);
  await page.getByRole("option", { name: new RegExp(contact) }).click();
  await contacts.getByRole("radio").nth(1).check();
  await page.getByRole("button", { name: "Salvar regra" }).click();
  await expect(page.getByText("Regra de faturamento salva.")).toBeVisible();
  await expect(page.getByTestId("payors-own-values")).toContainText("1 pagador(es) têm valores próprios");

  await page.reload();
  await expect(page.getByText(`A/C: ${contact} (2 contato(s))`)).toBeVisible();
});
