import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Invoice Numbering Series (docs/specs/invoices.md §3.3) on the shared demo Tenant: Elisa (Administrador de faturamento) keeps the
// draft series of the first office, reserves a far range and removes it again, so no other spec's numbers change.
test("a billing administrator creates a series, reserves a range and reads its history", async ({ page }) => {
  await signIn(page, "elisa.billingadmin");
  await page.goto("/invoice-series");
  await expect(page.getByRole("heading", { name: "Séries de faturas" })).toBeVisible();

  const drafts = page.getByRole("row").filter({ hasText: "Minutas" });
  if ((await drafts.count()) === 0) {
    await page.getByRole("button", { name: "Nova série" }).first().click();
    // The form starts with first number 1 (and the office, when the firm has one): emptied, Salvar names the missing field.
    await page.locator("#series-first").fill("");
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByText("Preenchimento obrigatório.").first()).toBeVisible();
    await page.locator("#series-office").selectOption({ index: 1 });
    await page.locator("#series-document").selectOption("Draft");
    await expect(page.locator("#series-kind")).toBeDisabled();
    await page.locator("#series-first").fill("731");
    await page.getByRole("button", { name: "Salvar" }).click();
    await expect(page.getByRole("status")).toContainText("Série salva.");
  }

  // A draft series whose next number is above 1 (the demo seed's Rio de Janeiro series starts at "RJ1", which can't go lower): the
  // "Próximo número" cell is the prefix and the number, so a cell of just a prefix and 1 marks a series with nothing to lower.
  // Pinned by its office, since the locator is evaluated again later, after the range below changes other cells.
  const lowerable = drafts.filter({ hasNot: page.getByRole("cell", { name: /^[A-Za-z-]*1$/ }) }).first();
  await expect(lowerable).toBeVisible();
  const office = (await lowerable.getByRole("cell").first().innerText()).trim();
  const row = drafts.filter({ has: page.getByRole("cell", { name: office, exact: true }) }).first();
  await expect(row).toBeVisible();

  // The next number only goes up: lowering it is refused with the minimum.
  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Editar" }).click();
  await page.locator("#series-next").fill("1");
  await page.getByRole("dialog").getByRole("button", { name: "Salvar" }).click();
  await expect(
    page
      .getByRole("dialog")
      .getByText(/só pode aumentar/)
      .first(),
  ).toBeVisible();
  await page.getByRole("dialog").getByRole("button", { name: "Cancelar" }).click();

  // A far range is reserved and, as the series hasn't reached it, removed again.
  const from = 9_000_000_000 + (Date.now() % 100_000) * 10;
  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Faixas reservadas…" }).click();
  await page.locator("#range-from").fill(String(from));
  await page.locator("#range-to").fill(String(from + 9));
  await page.locator("#range-reason").fill("Faturas manuais E2E");
  await page.getByRole("button", { name: "Reservar faixa" }).click();
  await expect(page.getByRole("status")).toContainText("Faixa reservada.");
  const range = page
    .getByRole("dialog")
    .getByRole("listitem")
    .filter({ hasText: String(from) });
  await range.getByRole("button", { name: /Remover faixa/ }).click();
  await expect(page.getByRole("status")).toContainText("Faixa removida.");
  await page.getByRole("dialog").getByRole("button", { name: "Fechar" }).first().click();

  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Histórico" }).click();
  await expect(page.getByRole("dialog").getByText("Faixa removida").first()).toBeVisible();
});
