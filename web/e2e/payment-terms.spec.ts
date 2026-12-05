import { expect, test } from "@playwright/test";

import { cleanupStack, closeLater } from "./cleanup";
import { randomCnpj, signIn } from "./sign-in";

// Payment Terms (docs/specs/invoices.md §3.5): Ana (Administrador) sets a new client's default terms, sees the
// example due date, sets its own foreign-currency days, and finds them copied to the arrangement of the client's first matter. Synthetic data only.
test("an administrator sets a client's payment terms and its new arrangement copies them", async ({ page }) => {
  await signIn(page, "ana.admin");
  const name = `Empresa Prazo E2E ${Date.now()}`;
  const cleanup = cleanupStack();
  try {
    await page.goto("/clients/new");
    await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
    await page.getByRole("textbox", { name: "Razão social" }).fill(name);
    await page.getByRole("textbox", { name: "Logradouro" }).fill("Rua de Teste");
    await page.getByRole("combobox", { name: "UF" }).selectOption("SP");
    await page.getByRole("combobox", { name: "Município" }).fill("campinas");
    await page.getByRole("option", { name: "Campinas (SP)" }).click();
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByRole("heading", { level: 1 })).toContainText(name);
    closeLater(cleanup, page);

    const card = page.locator("[data-tour='client-payment-terms']");
    await expect(card).toContainText("Sem condição própria");
    await card.getByRole("button", { name: "Definir condição" }).click();
    await card.getByLabel("Dias após a emissão").fill("10");
    await card.getByLabel("Depois, vence").selectOption("monthDays");
    await card.getByLabel("Dias do mês").fill("15, 30");
    await expect(card.getByText(/Exemplo: uma fatura emitida hoje/)).toBeVisible();
    await card.getByRole("button", { name: "Salvar", exact: true }).click();
    await expect(card.getByRole("status")).toContainText("Condição de vencimento salva.");
    await expect(card).toContainText("10 dias após a emissão; dia 15, 30 do mês");

    // The client's own days for invoices without terms, in reais and in a foreign currency.
    await card.getByLabel("Em moeda estrangeira (dias)").fill("60");
    await card.getByRole("button", { name: "Salvar dias" }).click();
    await expect(card.getByRole("status")).toContainText("Dias para vencer salvos.");
    await expect(card.getByLabel("Em moeda estrangeira (dias)")).toHaveValue("60");

    // A new matter's own arrangement copies the client's terms.
    await page.getByRole("link", { name: "Novo caso" }).click();
    await page.getByRole("textbox", { name: "Título" }).fill("Consultoria de prazo");
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByRole("heading", { level: 1 })).toContainText("Consultoria de prazo");
    closeLater(cleanup, page);
    await page
      .getByRole("region", { name: "Faturamento" })
      .getByRole("link", { name: /Consultoria de prazo/ })
      .first()
      .click();
    const terms = page.locator("[data-tour='arrangement-payment-terms']");
    await expect(terms.getByLabel("Dias após a emissão")).toHaveValue("10");
    await expect(terms.getByLabel("Dias do mês")).toHaveValue("15, 30");
  } finally {
    await cleanup.run();
  }
});
