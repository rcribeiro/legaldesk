import { expect, type Page, test } from "@playwright/test";

import { cleanupStack, closeLater } from "./cleanup";
import { randomCnpj, signIn } from "./sign-in";

async function createClient(page: Page, name: string, cleanup: ReturnType<typeof cleanupStack>) {
  await page.goto("/clients/new");
  await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
  await page.getByRole("textbox", { name: "Razão social" }).fill(name);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText(name);
  closeLater(cleanup, page);
}

// Matter Acceptance Example 8 (docs/specs/clients-and-matters.md), and its own Billing Arrangement (ADR-0045). Synthetic data only.
test("a billing user opens a matter, which gets its own billing arrangement, and blocks its time entries", async ({
  page,
}) => {
  await signIn(page, "ana.admin");
  const cleanup = cleanupStack();
  try {
    const stamp = Date.now();
    const client = `Cliente E2E ${stamp}`;
    await createClient(page, client, cleanup);

    await page.getByRole("link", { name: "Novo caso" }).click();
    await page.getByRole("textbox", { name: "Título" }).fill("Consultoria contínua");
    await expect(page.getByText("Ao salvar, o caso recebe a sua própria regra de faturamento")).toBeVisible();
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria contínua");
    closeLater(cleanup, page);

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
  } finally {
    await cleanup.run();
  }
});

// The Matters list's Billing Arrangement column and filter (docs/specs/billing-arrangements.md §7.1). Synthetic data only.
test("the matters list shows the billing arrangement of each matter and filters by it", async ({ page }) => {
  await signIn(page, "ana.admin");
  const cleanup = cleanupStack();
  try {
    const stamp = Date.now();
    const client = `Cliente Regra ${stamp}`;
    await createClient(page, client, cleanup);
    await page.getByRole("link", { name: "Novo caso" }).click();
    const title = `Caso com regra ${stamp}`;
    await page.getByRole("textbox", { name: "Título" }).fill(title);
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByRole("heading", { level: 1 })).toContainText(title);
    closeLater(cleanup, page);

    // The Administrator sees the column: the matter's own arrangement, linked.
    await page.goto(`/matters?search=${encodeURIComponent(title)}`);
    await expect(page.getByRole("columnheader", { name: "Regra de faturamento" })).toBeVisible();
    const row = page.getByRole("row").filter({ hasText: title });
    const arrangement = row.getByRole("link", { name: new RegExp(title) }).last();
    await expect(arrangement).toHaveAttribute("href", /\/billing-arrangements\//);

    // The filter by that arrangement keeps only its matter.
    const href = (await arrangement.getAttribute("href"))!;
    const id = href.split("/").pop()!;
    await page.goto(`/matters?f=${encodeURIComponent(`billingArrangementId:in:${id}`)}`);
    await expect(page.getByRole("row").filter({ hasText: title })).toHaveCount(1);
    await expect(page.getByRole("row")).toHaveCount(2); // the heading row and the matter
  } finally {
    await cleanup.run();
  }
});
