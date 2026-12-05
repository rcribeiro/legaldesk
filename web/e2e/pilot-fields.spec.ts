import { expect, type Page, test } from "@playwright/test";

import { randomCnpj, signIn } from "./sign-in";

async function addEntry(page: Page, tab: string, name: string) {
  await page.goto("/reference-lists");
  await page.getByRole("tab", { name: tab, exact: true }).click();
  await page.getByRole("button", { name: "Novo item" }).first().click();
  await page.getByRole("dialog").getByRole("textbox", { name: "Nome", exact: true }).fill(name);
  await page.getByRole("dialog").getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("status").filter({ hasText: "Item salvo." })).toBeVisible();
}

// Closes the record open on the page (a Client or a Matter): needs a reason, like the screens say.
async function closeOpenRecord(page: Page, url: string) {
  await page.goto(url);
  await page.getByRole("button", { name: "Encerrar", exact: true }).click();
  await page.getByRole("textbox", { name: /Motivo/ }).fill("Limpeza do teste e2e");
  await page.getByRole("button", { name: "Confirmar" }).click();
  await expect(page.getByTestId(/^(client|matter)-status$/)).toContainText("Encerrado");
}

// Deactivates a reference list entry the test created, so it doesn't pile up in the shared demo Tenant.
async function deactivateEntry(page: Page, tab: string, name: string, stamp: string) {
  await page.goto("/reference-lists");
  await page.getByRole("tab", { name: tab, exact: true }).click();
  await page.getByRole("searchbox", { name: "Buscar por nome ou sigla" }).fill(stamp);
  await page.getByRole("searchbox", { name: "Buscar por nome ou sigla" }).press("Enter");
  const row = page.getByRole("row", { name: new RegExp(name) });
  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Desativar" }).click();
  await expect(row).toContainText("Inativo");
}

// Runs every cleanup step even when one fails, then reports the first failure, so one stuck step doesn't leave the rest behind.
async function cleanUp(steps: Array<() => Promise<void>>) {
  const errors: unknown[] = [];
  for (const step of steps) {
    try {
      await step();
    } catch (error) {
      errors.push(error);
    }
  }
  if (errors.length > 0) throw errors[0];
}

async function pick(page: Page, field: string, text: string) {
  await page.getByRole("combobox", { name: field, exact: true }).fill(text);
  await page.getByRole("option", { name: new RegExp(text) }).click();
}

// The pilot fields on Clients and Matters (docs/specs/pilot-fields.md §2), through the screens. Synthetic data only.
test("a Tenant Admin classifies a client and a matter with reference list entries and finds them in the lists", async ({
  page,
}) => {
  await signIn(page, "ana.admin");
  const stamp = String(Date.now() % 100_000_000);
  const group = `Grupo E2E ${stamp}`;
  const office = `Unidade E2E ${stamp}`;
  const area = `Área E2E ${stamp}`;
  // What the test creates is closed or deactivated at the end, also when it fails (the demo Tenant is shared and kept).
  const created: Array<() => Promise<void>> = [];
  let clientUrl = "";
  let matterUrl = "";
  try {
    await addEntry(page, "Grupos econômicos", group);
    created.push(() => deactivateEntry(page, "Grupos econômicos", group, stamp));
    await addEntry(page, "Unidades do escritório", office);
    created.push(() => deactivateEntry(page, "Unidades do escritório", office, stamp));
    await addEntry(page, "Áreas jurídicas", area);
    created.push(() => deactivateEntry(page, "Áreas jurídicas", area, stamp));

    const client = `Cliente Classificado ${stamp}`;
    await page.goto("/clients/new");
    await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
    await page.getByRole("textbox", { name: "Razão social" }).fill(client);
    await expect(page.getByRole("combobox", { name: "Sócio responsável", exact: true })).toBeVisible();
    await pick(page, "Grupo econômico", group);
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByRole("heading", { level: 1 })).toContainText(client);
    clientUrl = page.url();
    await expect(page.getByRole("textbox", { name: "Grupo econômico", exact: true })).toHaveValue(group);

    await page.getByRole("link", { name: "Novo caso" }).click();
    await page.getByRole("textbox", { name: "Título" }).fill("Caso classificado");
    await pick(page, "Unidade do escritório", office);
    await expect(page.getByRole("combobox", { name: "Subárea jurídica", exact: true })).toHaveAttribute("readonly", "");
    await pick(page, "Área jurídica", area);
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByRole("heading", { level: 1 })).toContainText("Caso classificado");
    matterUrl = page.url();

    await page.goto(`/matters?search=${encodeURIComponent("Caso classificado")}`);
    const row = page.getByRole("row", { name: new RegExp(client) });
    await expect(row).toContainText(office);
    await expect(row).toContainText(area);

    await page.goto(`/clients?search=${encodeURIComponent(client)}`);
    await expect(page.getByRole("row", { name: new RegExp(client) })).toContainText(group);
  } finally {
    // The Matter first, then its Client, then the entries they used.
    const steps = [...created];
    if (clientUrl) steps.unshift(() => closeOpenRecord(page, clientUrl));
    if (matterUrl) steps.unshift(() => closeOpenRecord(page, matterUrl));
    await cleanUp(steps);
  }
});

// The Office and Practice Group of a Professional (docs/specs/pilot-fields.md §3): list columns and filters.
test("the timekeepers list shows and filters by office and practice group", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.goto("/professionals");
  await expect(page.getByRole("columnheader", { name: /Unidade do escritório/ })).toBeVisible();
  await expect(page.getByRole("columnheader", { name: /Grupo jurídico/ })).toBeVisible();
  await page.goto("/professionals?f=officeId:empty&sort=practiceGroupId");
  await expect(page.getByTestId("result-count")).toBeVisible(); // the API accepts the filter and the sort
  await expect(page.getByRole("alert")).toHaveCount(0);
});

// A Matter's Other Reviewers (docs/specs/time-review-by-matter.md §3.1): added on the Matter, reordered, kept on save in order.
test("a Tenant Admin adds an additional reviewer to a matter", async ({ page }) => {
  await signIn(page, "ana.admin");
  const stamp = String(Date.now() % 100_000_000);
  let clientUrl = "";
  let matterUrl = "";
  try {
    const client = `Cliente Revisores ${stamp}`;
    await page.goto("/clients/new");
    await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
    await page.getByRole("textbox", { name: "Razão social" }).fill(client);
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByRole("heading", { level: 1 })).toContainText(client);
    clientUrl = page.url();

    await page.getByRole("link", { name: "Novo caso" }).click();
    await page.getByRole("textbox", { name: "Título" }).fill("Caso com revisores");
    await pick(page, "Outros revisores", "LUC");
    await pick(page, "Outros revisores", "GAB");
    const reviewers = page.getByRole("list", { name: "Outros revisores, na ordem da revisão" });
    await expect(reviewers.getByRole("listitem")).toHaveText([/1\.\s*LUC/, /2\.\s*GAB/]);
    // The order counts on Pre-bills (prebill-review.md §3.2): GAB moves up, and the saved Matter keeps it.
    await page.getByRole("button", { name: "Subir GAB na ordem" }).click();
    await expect(reviewers.getByRole("listitem")).toHaveText([/1\.\s*GAB/, /2\.\s*LUC/]);
    // From the keyboard (WCAG 2.2 SC 2.1.1, 2.4.3): focus stays on the moved row, on its other arrow once it reaches an end, and its
    // new place is announced.
    await expect(page.getByRole("button", { name: "Descer GAB na ordem" })).toBeFocused();
    await page.keyboard.press("Enter");
    await expect(reviewers.getByRole("listitem")).toHaveText([/1\.\s*LUC/, /2\.\s*GAB/]);
    await expect(page.getByRole("button", { name: "Subir GAB na ordem" })).toBeFocused();
    await expect(page.getByTestId("other-reviewers-moved")).toHaveText("GAB: 2º de 2");
    await page.keyboard.press("Enter");
    await expect(reviewers.getByRole("listitem")).toHaveText([/1\.\s*GAB/, /2\.\s*LUC/]);
    await expect(page.getByRole("button", { name: "Descer GAB na ordem" })).toBeFocused();
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByRole("heading", { level: 1 })).toContainText("Caso com revisores");
    matterUrl = page.url();
    await page.reload();
    await expect(reviewers.getByRole("listitem")).toHaveText([/1\.\s*GAB/, /2\.\s*LUC/]);

    await page.getByRole("button", { name: "Tirar GAB dos outros revisores" }).click();
    await page.getByRole("button", { name: "Tirar LUC dos outros revisores" }).click();
    await expect(reviewers).toHaveCount(0);
  } finally {
    // Closed at the end, also when the test fails: the demo Tenant is shared and kept. The Matter first, then its Client.
    const steps: Array<() => Promise<void>> = [];
    if (matterUrl) steps.push(() => closeOpenRecord(page, matterUrl));
    if (clientUrl) steps.push(() => closeOpenRecord(page, clientUrl));
    await cleanUp(steps);
  }
});
