import { expect, test } from "@playwright/test";

import { hourlyPrebill } from "./prebill-fixture";
import { accessToken, signIn } from "./sign-in";

/**
 * The entries' filter (docs/specs/prebill-review-ux-v2.md §6, §11, step 8b1): the Situação quick choice, a condition from the address
 * and the builder, totals and pager of only the matching entries, a column's view sort, a saved filter, and the Profissionais name
 * opening its entries already filtered; Descrição, Escritório and "Última página" under a filter (step 8b2b). A synthetic hourly Pre-bill of 250 half-hour entries over March 2025 (days 1–28 in turn, so
 * the 1st has 9), as the administrator (who sees amounts). Synthetic data only.
 */
test("the entries filter by situation and condition, sort in a matter, save a filter, and open from a timekeeper", async ({
  page,
}) => {
  test.setTimeout(300_000);
  await signIn(page, "ana.admin");
  const { prebillId, matterId } = await hourlyPrebill(page, { entries: 250 });
  await page.goto(`/prebills/${prebillId}/matters/${matterId}`);
  const totals = page.getByTestId("grid-totals-lines");
  await expect(totals).toHaveText("250 lançamentos");

  // Situação: none is non-billable, so the list says what to do; Todos brings them back.
  await page.getByTestId("lines-state-NonBillable").click();
  await expect(page).toHaveURL(/lf=state%3Ain%3ANonBillable/);
  await expect(page.getByTestId("lines-filter-empty")).toContainText("Nenhum lançamento atende ao filtro");
  await page.getByTestId("lines-state-all").click();
  await expect(totals).toHaveText("250 lançamentos");

  // The builder: worked time above 1 h (each entry has 0.5 h) keeps none; the chip's ✕ removes it.
  const bar = page.locator("[data-tour='lines-filter']");
  await bar.getByTestId("grid-filter").click();
  const dialog = page.getByRole("dialog", { name: "Filtrar a lista" });
  await dialog.getByRole("combobox", { name: "Condição 1: Campo" }).selectOption({ label: "Tempo trabalhado (h)" });
  await dialog.getByRole("combobox", { name: "Condição 1: Operador" }).selectOption({ label: "é maior que" });
  await dialog.getByLabel("Condição 1: Valor", { exact: true }).fill("1");
  await dialog.getByRole("button", { name: "Aplicar filtro" }).click();
  await expect(page).toHaveURL(/lf=workedHours%3Agt%3A1/);
  await expect(page.getByTestId("lines-filter-empty")).toBeVisible();
  await page.getByRole("button", { name: /Remover filtro Tempo trabalhado/ }).click();
  await expect(totals).toHaveText("250 lançamentos");

  // A day from the address: only the 1st's 9 entries, counted by the totals row and the pager.
  await page.goto(`/prebills/${prebillId}/matters/${matterId}?lf=day:eq:2025-03-01`);
  await expect(totals).toHaveText("9 lançamentos");
  await expect(page.getByTestId("prebill-line")).toHaveCount(9);
  await expect(page.getByTestId("pager-page")).toHaveText("Página 1 de 1");
  // The row says it is the filter's total, rounded once (it can differ by cents from the matter's).
  await expect(page.getByTestId("grid-totals-hint")).toContainText("Total do filtro");

  // OU with "Revisado acima do trabalhado" (none is) keeps the same 9; a column header sorts them, in the address.
  await page.goto(`/prebills/${prebillId}/matters/${matterId}?lf=day:eq:2025-03-01&lf=aboveWorked:eq:true&ljoin=or`);
  await expect(totals).toHaveText("9 lançamentos");
  await page.getByRole("columnheader", { name: /Data/ }).getByRole("button").click();
  await expect(page).toHaveURL(/lsort=day/);
  await expect(page.getByTestId("prebill-line")).toHaveCount(9);

  // Saved: the current filter under a name, in the User's preferences; it comes back from the menu.
  const headers = { Authorization: `Bearer ${await accessToken(page)}` };
  try {
    await page.getByTestId("lines-saved-filters").click();
    await page.getByTestId("lines-save-filter").click();
    await page.getByTestId("lines-save-name").fill("Primeiro dia");
    await page.getByRole("button", { name: "Salvar", exact: true }).click();
    await page.getByRole("button", { name: "Limpar filtros" }).click();
    await expect(totals).toHaveText("250 lançamentos");
    await page.getByTestId("lines-saved-filters").click();
    await page.getByTestId("lines-saved-filter").filter({ hasText: "Primeiro dia" }).click();
    await expect(totals).toHaveText("9 lançamentos");
  } finally {
    for (let n = 1; n <= 20; n++)
      await page.request.delete(`/api/me/preferences/prebills.line-filter.${n}`, { headers });
  }

  // Descrição (step 8b2b), inside the matter: "ficticia 25" (no accent, any case) finds the 25th and the 250th entries.
  const base = `/prebills/${prebillId}/matters/${matterId}`;
  await page.goto(`${base}?lf=${encodeURIComponent("narrative:contains:FICTICIA 25")}`);
  await expect(totals).toHaveText("2 lançamentos");
  await expect(page.getByTestId("prebill-line")).toHaveCount(2);
  // Joined by OU with another condition, the bar says why it can't, and what to do.
  await page.goto(`${base}?lf=${encodeURIComponent("narrative:contains:ficticia 25")}&lf=edited:eq:true&ljoin=or`);
  await expect(page.getByTestId("lines-narrative-or")).toContainText("troque OU por E");

  // Escritório: the timekeeper's period puts every entry in SP-DEMO.
  const offices = (await (
    await page.request.get("/api/reference-lists/offices?search=SP-DEMO", { headers })
  ).json()) as { items: { id: string }[] };
  await page.goto(`${base}?lf=office:in:${offices.items[0]!.id}`);
  await expect(totals).toHaveText("250 lançamentos");

  // "Última página" under a filter reads the end at once: page 3 of 3, its 50 entries, the last one in view.
  await page.goto(`${base}?lf=state:in:Billable`);
  await expect(totals).toHaveText("250 lançamentos");
  await page.getByTestId("pager-last").click();
  await expect(page.getByTestId("pager-page")).toHaveText("Página 3 de 3");
  await expect(page.getByTestId("prebill-line").last()).toBeVisible();

  // Profissionais: the name opens Todos os casos › Lançamentos with that timekeeper's entries.
  await page.goto(`/prebills/${prebillId}?view=all`);
  await page.getByRole("tab", { name: "Profissionais" }).click();
  await page.getByTestId("professional-entries").first().click();
  await expect(page).toHaveURL(/lf=billedAs%3Ain%3A/);
  await expect(totals).toContainText("250 lançamentos");
  // Over Todos os casos Descrição isn't offered, and the bar says how to use it.
  await expect(page.getByTestId("lines-narrative-section")).toContainText("escolha o caso");
});
