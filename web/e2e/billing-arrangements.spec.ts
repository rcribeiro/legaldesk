import { expect, type Page } from "@playwright/test";

import { closeLater, test } from "./cleanup";
import { randomCnpj, signIn } from "./sign-in";

/** The demo Office SP-DEMO (`make seed`) on a new Matter: its own arrangement takes it as its billing office, so it can bill. */
async function pickOffice(page: Page) {
  await page.getByRole("combobox", { name: "Unidade do escritório", exact: true }).fill("SP-DEMO");
  await page.getByRole("option", { name: /SP-DEMO/ }).click();
}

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
  cleanup,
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
    closeLater(cleanup, page);
  }
  await page.getByRole("link", { name: "Novo caso" }).click();
  await page.getByRole("textbox", { name: "Título" }).fill("Consultoria dividida");
  await pickOffice(page); // its own arrangement bills from the Matter's Office
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria dividida");
  closeLater(cleanup, page);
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
  await page.getByRole("combobox", { name: "Escritório faturador" }).fill("SP-DEMO");
  await page.getByRole("option", { name: /SP-DEMO/ }).click();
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
  cleanup,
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
    closeLater(cleanup, page);
  }
  await page.getByRole("link", { name: "Novo caso" }).click();
  await page.getByRole("textbox", { name: "Título" }).fill("Consultoria com holding");
  await pickOffice(page); // its own arrangement bills from the Matter's Office
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria com holding");
  closeLater(cleanup, page);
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
  // The currency picker: part of the name finds it, the option shows "USD — <name in the app's language>".
  await details.getByRole("combobox", { name: `Moeda: ${holding}` }).fill("dólar");
  await page.getByRole("option", { name: /^USD — / }).click();
  await expect(details).toContainText("Efetivo: USD (deste pagador)");
  await expect(details).toContainText("Efetivo: Português (da regra)");
  await details.getByRole("textbox", { name: /^Desconto \(%\)/ }).fill("20");
  await expect(details).toContainText("Efetivo: 20,00% (deste pagador)");
  // Its billing office: blank is the arrangement's (the Matter's Office here), numbered in that office's series.
  await expect(details.getByTestId("effective-billing-office-1")).toContainText("(da regra)");
  const contacts = page.getByRole("region", { name: `Contatos de faturamento: ${holding}` });
  await contacts.getByRole("searchbox", { name: /Adicionar contato/ }).fill(contact);
  await page.getByRole("option", { name: new RegExp(contact) }).click();
  // Someone not registered yet: a name and an e-mail, no CPF.
  await contacts.getByRole("button", { name: "Novo contato" }).click();
  const form = contacts.getByRole("group", { name: "Novo contato" });
  await form.getByRole("textbox", { name: "Nome" }).fill(`Maria E2E ${stamp}`);
  await form.getByRole("textbox", { name: "E-mail" }).fill(`maria.${stamp}@contabil.example`);
  await form.getByRole("button", { name: "Criar contato" }).click();
  await expect(contacts).toContainText(`Maria E2E ${stamp}`);
  await contacts.getByRole("radio").nth(1).check();
  await page.getByRole("button", { name: "Salvar regra" }).click();
  await expect(page.getByText("Regra de faturamento salva.")).toBeVisible();
  // Saved at the bottom of the editor: the banner at the top is brought into view.
  await expect(page.getByTestId("result-banner")).toBeInViewport();
  await expect(page.getByTestId("payors-own-values")).toContainText("1 pagador(es) têm valores próprios");

  await page.reload();
  await expect(page.getByText(`A/C: ${contact} (3 contato(s))`)).toBeVisible();
});

// docs/specs/access-by-permission.md example 1: an Advogado opens a Matter but sees no Billing card and no Regras de
// faturamento menu; the API refuses the arrangements list. Synthetic demo data.
test("an Advogado opens a matter without its billing card or the arrangements menu", async ({ page }) => {
  await signIn(page, "bruno.lawyer");
  await page.goto("/matters");
  await page
    .getByRole("link", { name: /Revisão de contrato de empreitada/ })
    .first()
    .click();
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
  await expect(page.getByRole("region", { name: "Faturamento" })).toHaveCount(0);
  await expect(page.getByRole("link", { name: "Regras de faturamento" })).toHaveCount(0);
  const status = await page.evaluate(async () => {
    const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
    const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
    return (await fetch("/api/billing-arrangements", { headers: { Authorization: `Bearer ${token}` } })).status;
  });
  expect(status).toBe(403);
  // Opening the list by its address says there is no access and which Permission opens it, with nothing to filter or export.
  await page.goto("/billing-arrangements");
  await expect(page.getByRole("heading", { level: 1, name: "Sem acesso" })).toBeVisible();
  await expect(page.getByTestId("page-unavailable")).toContainText("Ver regras de faturamento");
  await expect(page.getByText("HTTP 403")).toHaveCount(0);
  await expect(page.getByRole("button", { name: /Exportar/ })).toHaveCount(0);
  await expect(page.getByRole("button", { name: "Limpar filtros" })).toHaveCount(0);

  // Opening one arrangement by its address says why there is no access (not "not found") and leads back home.
  await page.goto("/billing-arrangements/00000000-0000-0000-0000-000000000001");
  await expect(page.getByRole("heading", { level: 1, name: "Sem acesso" })).toBeVisible();
  await expect(page.getByTestId("page-unavailable")).toContainText("Ver regras de faturamento");
  await expect(page.getByRole("link", { name: "Voltar ao início" })).toBeVisible();
});

test("an arrangement that doesn't exist says so, with the way back to the list", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.goto("/billing-arrangements/00000000-0000-0000-0000-000000000001");
  await expect(page.getByRole("heading", { level: 1, name: "Não encontrado" })).toBeVisible();
  await expect(page.getByTestId("record-unavailable")).toContainText("Regra de faturamento não encontrada.");
  await page.getByRole("link", { name: "Voltar para Regras de faturamento" }).click();
  await expect(page).toHaveURL(/\/billing-arrangements$/);
});

// Flat fee terms and installments (docs/specs/billing-arrangements.md §4.1).
test("a Tenant Admin turns a matter's arrangement into a monthly flat fee and generates its installments", async ({
  page,
  cleanup,
}) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now();
  const client = `Cliente Fixo E2E ${stamp}`;
  await page.goto("/clients/new");
  await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
  await page.getByRole("textbox", { name: "Razão social" }).fill(client);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText(client);
  closeLater(cleanup, page);
  await page.getByRole("link", { name: "Novo caso" }).click();
  await page.getByRole("textbox", { name: "Título" }).fill("Consultoria mensal");
  await pickOffice(page); // its own arrangement bills from the Matter's Office
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria mensal");
  closeLater(cleanup, page);
  await page.getByRole("region", { name: "Faturamento" }).getByRole("link").first().click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria mensal");

  const fixo = page.locator("#arrangement-fee-type option", { hasText: "Fixo – parcelado" }).first();
  await page.getByRole("combobox", { name: "Tipo de honorário" }).selectOption((await fixo.getAttribute("value"))!);
  const terms = page.getByRole("group", { name: "Honorário fixo" });
  // The arrangement's currency: only the firm's active ISO currencies; type, pick, and the keyboard alone works too.
  const currency = page.locator("#arrangement-currency");
  await expect(currency).toHaveValue(/^BRL — /);
  await currency.fill("euro");
  await page.getByRole("option", { name: /^EUR — / }).click();
  await expect(currency).toHaveValue(/^EUR — /);
  await currency.fill("xyz");
  await expect(page.getByText("Nenhuma moeda ativa com esse código ou nome.")).toBeVisible();
  await currency.fill("brl");
  await currency.press("Enter");
  await expect(currency).toHaveValue(/^BRL — /);
  await terms.getByRole("combobox", { name: "Moeda" }).fill("BRL");
  await terms.getByRole("combobox", { name: "Moeda" }).press("Enter");
  await terms.getByRole("textbox", { name: /^Valor base \(cada parcela\)/ }).fill("5.000");
  await expect(terms.getByText(/= R\$\s5\.000,00/)).toBeVisible(); // read in pt-BR, shown back
  await terms.getByRole("spinbutton", { name: "Periodicidade (meses)" }).fill("1");
  const year = new Date().getFullYear() + 1;
  await terms.getByLabel("Referência inicial").fill(`${year}-01-01`);
  await terms.getByLabel("Referência final").fill(`${year}-06-30`);
  await terms.getByLabel("Primeiro vencimento").fill(`${year}-02-05`);
  await terms.getByLabel("Parcelas exigem aprovação").check();
  await page.getByRole("button", { name: "Salvar regra" }).click();
  await expect(page.getByText("Regra de faturamento salva.")).toBeVisible();

  // The preview first (SISJURI's rule: due dates up to the reference end): five, February to June, nothing saved until confirmed.
  await page.getByRole("button", { name: "Gerar parcelas" }).click();
  const preview = page.getByRole("alertdialog", { name: "Gerar estas parcelas?" });
  await expect(preview.getByTestId("instalments-preview")).toContainText("5 parcela(s)");
  await expect(preview.getByRole("row")).toHaveCount(6);
  await preview.getByRole("button", { name: "Cancelar" }).click();
  await expect(page.getByText(/^Nenhuma parcela\./)).toBeVisible(); // canceled: nothing generated
  await page.getByRole("button", { name: "Gerar parcelas" }).click();
  await page.getByRole("alertdialog").getByRole("button", { name: "Gerar parcelas" }).click();
  await expect(page.getByText("5 parcela(s) gerada(s).")).toBeVisible();
  const instalments = page.getByRole("region", { name: "Parcelas" });
  await expect(instalments.getByRole("row")).toHaveCount(6);
  await expect(page.getByRole("button", { name: "Gerar parcelas" })).toBeDisabled();
  await instalments.getByRole("row").nth(1).getByRole("button", { name: "Aprovar" }).click();
  await expect(page.getByText("Parcela aprovada.")).toBeVisible();
  await expect(instalments.getByRole("row").nth(1)).toContainText("Aprovada");
});

// Discounts, the Matter discount and presentation (docs/specs/billing-arrangements.md §3 and §5, examples 11-13).
test("a Tenant Admin gives an arrangement a standard discount, a matter discount and presents it as one matter", async ({
  page,
  cleanup,
}) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now();
  const client = `Cliente Descontos E2E ${stamp}`;
  await page.goto("/clients/new");
  await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
  await page.getByRole("textbox", { name: "Razão social" }).fill(client);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText(client);
  closeLater(cleanup, page);
  await page.getByRole("link", { name: "Novo caso" }).click();
  await page.getByRole("textbox", { name: "Título" }).fill("Consultoria com desconto");
  await pickOffice(page); // its own arrangement bills from the Matter's Office
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria com desconto");
  closeLater(cleanup, page);
  await page.getByRole("region", { name: "Faturamento" }).getByRole("link").first().click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria com desconto");

  await page.getByRole("button", { name: "Adicionar desconto" }).click();
  const first = page.getByRole("group", { name: "Desconto 1" });
  await first.getByRole("textbox", { name: "Descrição na fatura" }).fill("Desconto contratual");
  await first.getByRole("textbox", { name: /^Percentual \(%\)/ }).fill("10,5");
  await expect(first.getByText("= 10,50%")).toBeVisible(); // read in pt-BR, shown back
  await expect(first).toContainText("Desconto padrão");
  await page.getByRole("radio", { name: "Como um só caso" }).check();
  await page.getByRole("textbox", { name: "Título", exact: true }).fill("Consultoria Geral");
  await page.getByRole("button", { name: "Salvar regra" }).click();
  await expect(page.getByText("Regra de faturamento salva.")).toBeVisible();

  // The matter's fees row gets its own discount, replacing the standard one for it.
  await page.getByRole("textbox", { name: "Desconto do caso (%) 1" }).fill("15");
  await page.getByRole("button", { name: "Salvar abrangência" }).click();
  await expect(page.getByText("Abrangência salva.")).toBeVisible();
  await page.reload();
  await expect(page.getByRole("textbox", { name: "Desconto do caso (%) 1" })).toHaveValue("15");
  await expect(
    page.getByRole("group", { name: "Desconto 1" }).getByRole("textbox", { name: "Descrição na fatura" }),
  ).toHaveValue("Desconto contratual");
  await expect(page.getByRole("radio", { name: "Como um só caso" })).toBeChecked();
});

// A contact created without CPF can be a payor, with a warning to complete the record (ADR-0035 §7).
test("a payor without CPF is saved with a warning naming it", async ({ page, cleanup }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now();
  const client = `Cliente Sem CPF E2E ${stamp}`;
  const maria = `Maria Sem CPF ${stamp}`;
  await page.goto("/clients/new");
  await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
  await page.getByRole("textbox", { name: "Razão social" }).fill(client);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText(client);
  closeLater(cleanup, page);
  await page.getByRole("link", { name: "Novo caso" }).click();
  await page.getByRole("textbox", { name: "Título" }).fill("Consultoria sem CPF");
  await pickOffice(page); // its own arrangement bills from the Matter's Office
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria sem CPF");
  closeLater(cleanup, page);
  await page.getByRole("region", { name: "Faturamento" }).getByRole("link").first().click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria sem CPF");

  await page.getByRole("button", { name: `Contatos e valores próprios: ${client}` }).click();
  const contacts = page.getByRole("region", { name: `Contatos de faturamento: ${client}` });
  await contacts.getByRole("button", { name: "Novo contato" }).click();
  const form = contacts.getByRole("group", { name: "Novo contato" });
  await form.getByRole("textbox", { name: "Nome" }).fill(maria);
  await form.getByRole("textbox", { name: "E-mail" }).fill(`maria.${stamp}@contabil.example`);
  await form.getByRole("button", { name: "Criar contato" }).click();
  await expect(contacts).toContainText(maria);

  await page.getByRole("searchbox", { name: /Adicionar pagador/ }).fill(maria);
  await page.getByRole("option", { name: new RegExp(maria) }).click();
  const shares = page.getByRole("spinbutton", { name: /^Percentual/ });
  await shares.nth(0).fill("50");
  await shares.nth(1).fill("50");
  await page.getByRole("button", { name: "Salvar regra" }).click();
  await expect(page.getByText(`${maria} não tem CPF/CNPJ: complete o cadastro antes de faturar.`)).toBeVisible();
});

// A child Matter rides its parent's arrangements (docs/specs/billing-arrangements.md §2 rule 16): making an existing Matter a child
// asks to move its coverage, then saves; its Billing card is read-only. Synthetic data only.
test("making a matter a child moves its billing coverage to the parent's arrangement and saves", async ({
  page,
  cleanup,
}) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now();
  const client = `Cliente Filho E2E ${stamp}`;
  await page.goto("/clients/new");
  await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
  await page.getByRole("textbox", { name: "Razão social" }).fill(client);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText(client);
  closeLater(cleanup, page);
  const clientUrl = page.url();

  for (const title of ["Contrato principal E2E", "Caso que vira filho E2E"]) {
    await page.goto(clientUrl);
    await page.getByRole("link", { name: "Novo caso" }).click();
    await page.getByRole("textbox", { name: "Título" }).fill(title);
    await pickOffice(page); // its own arrangement bills from the Matter's Office
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByRole("heading", { level: 1 })).toContainText(title);
    closeLater(cleanup, page);
  }

  // The second Matter has its own arrangement; choosing the parent is refused until its coverage moves: the editor asks, moves, saves.
  const parentSelect = page.getByRole("combobox", { name: "Caso principal" });
  const parentValue = await parentSelect.locator("option", { hasText: "Contrato principal E2E" }).getAttribute("value");
  await parentSelect.selectOption(parentValue!);
  await page.getByRole("button", { name: "Salvar" }).click();
  const dialog = page.getByRole("alertdialog");
  await expect(dialog).toContainText("Mover a cobertura para a regra do caso principal?");
  await dialog.getByRole("button", { name: "Mover e salvar" }).click();
  await expect(page.getByText("Caso salvo.")).toBeVisible();

  // Its Billing card now names the parent's arrangement for every kind and is read-only.
  await page.reload();
  const card = page.getByRole("region", { name: "Faturamento" });
  await expect(card.getByTestId("child-of-parent")).toContainText(
    "Faturado pela regra de faturamento do caso principal",
  );
  for (const button of await card.getByRole("button", { name: /Trocar regra/ }).all()) {
    await expect(button).toBeDisabled();
  }
});

// A Client's own flat-fee installment lead time (docs/specs/prebill-emission.md §3.4 step 5): blank uses the firm's; saved on the
// Client's page. Synthetic data only.
test("a client gets its own installment lead time, and blank goes back to the firm's", async ({ page, cleanup }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  const client = `Cliente Antecedência ${stamp}`;
  await page.goto("/clients/new");
  await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
  await page.getByRole("textbox", { name: "Razão social" }).fill(client);
  await page.getByRole("button", { name: "Salvar" }).first().click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText(client);
  closeLater(cleanup, page);

  const card = page.getByRole("region", { name: "Antecedência das parcelas do fixo" });
  await expect(card).toContainText("Do escritório:");
  await card.getByRole("button", { name: "Editar" }).click();
  await card.getByRole("textbox", { name: "Em reais (dias)" }).fill("400");
  await card.getByRole("button", { name: "Salvar" }).click();
  await expect(card.getByRole("alert")).toContainText("de 0 a 365");
  await card.getByRole("textbox", { name: "Em reais (dias)" }).fill("7");
  await card.getByRole("button", { name: "Salvar" }).click();
  await expect(card.getByRole("status")).toHaveText("Antecedência do cliente salva.");
  await expect(card.getByRole("definition").first()).toHaveText("7");
});

// ADR-0060 R3 (billing-arrangements.md §1.4): the arrangement's Pre-bill Reviewers are saved on their own, between saves of the rule,
// without a 409 and without losing the rule's unsaved edits; the order is kept.
test("a Tenant Admin orders an arrangement's pre-bill reviewers between saves of the rule", async ({
  page,
  cleanup,
}) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now();
  const client = `Cliente Revisores E2E ${stamp}`;
  await page.goto("/clients/new");
  await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
  await page.getByRole("textbox", { name: "Razão social" }).fill(client);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText(client);
  closeLater(cleanup, page);
  await page.getByRole("link", { name: "Novo caso" }).click();
  await page.getByRole("textbox", { name: "Título" }).fill("Consultoria com revisores");
  await pickOffice(page);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria com revisores");
  closeLater(cleanup, page);
  await page.getByRole("region", { name: "Faturamento" }).getByRole("link").first().click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria com revisores");

  // 1. The rule is saved first: its version goes up.
  await page.getByRole("radio", { name: "Como um só caso" }).check();
  await page.getByRole("textbox", { name: "Título", exact: true }).fill("Consultoria Geral");
  await page.getByRole("button", { name: "Salvar regra" }).click();
  await expect(page.getByText("Regra de faturamento salva.")).toBeVisible();

  // 2. Then the reviewers, against that new version: Carla, then Marina moved before her.
  const reviewers = page.locator("[data-tour='arrangement-prebill-reviewers']");
  await expect(reviewers.getByTestId("prebill-reviewers-empty")).toBeVisible();
  for (const initials of ["CAR", "MAR"]) {
    await reviewers.getByRole("combobox", { name: "Adicionar revisor" }).fill(initials);
    await page
      .getByRole("option", { name: new RegExp(`^${initials}\\b`) })
      .first()
      .click();
  }
  const order = reviewers.getByRole("list", { name: "Revisores da pré-fatura, na ordem" }).getByRole("listitem");
  await reviewers.getByRole("button", { name: "Subir MAR na ordem" }).click();
  await expect(order).toHaveText([/MAR/, /CAR/]);
  await reviewers.getByRole("button", { name: "Salvar revisores" }).click();
  await expect(page.getByText("Revisores da pré-fatura salvos.")).toBeVisible();

  // 3. An unsaved edit of the rule survives another reviewers save (Carla back first), and the rule then saves without a conflict.
  await page.getByRole("textbox", { name: "Título", exact: true }).fill("Consultoria Revisada");
  await reviewers.getByRole("button", { name: "Subir CAR na ordem" }).click();
  await expect(order).toHaveText([/CAR/, /MAR/]);
  await reviewers.getByRole("button", { name: "Salvar revisores" }).click();
  await expect(reviewers.getByRole("button", { name: "Salvar revisores" })).toBeEnabled();
  await expect(page.getByText("Revisores da pré-fatura salvos.")).toBeVisible();
  await expect(page.getByRole("textbox", { name: "Título", exact: true })).toHaveValue("Consultoria Revisada");
  await page.getByRole("button", { name: "Salvar regra" }).click();
  await expect(page.getByText("Regra de faturamento salva.")).toBeVisible();

  await page.reload();
  await expect(order).toHaveText([/CAR/, /MAR/]);
  await expect(page.getByRole("textbox", { name: "Título", exact: true })).toHaveValue("Consultoria Revisada");
});
