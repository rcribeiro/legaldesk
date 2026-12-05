import { expect, test } from "@playwright/test";

import { hourlyPrebill } from "./prebill-fixture";
import { signIn } from "./sign-in";

/**
 * Sort and filter of the review workspace's other grids (docs/specs/prebill-review-ux-v2.md §6 "Other grids", step 8a): the
 * navigator's columns sort (click, again reverses, Shift+click adds a column) and its filter narrows the list with chips, both in
 * the address; the Profissionais tab sorts by a header and its filter keeps rows, with the total row then the filter's. A synthetic
 * hourly Pre-bill of two Matters, as the administrator (who sees amounts). Synthetic data only.
 */
test("the navigator and Profissionais sort by column and filter with chips, kept in the address", async ({ page }) => {
  test.setTimeout(180_000);
  await signIn(page, "ana.admin");
  const { prebillId, matterIds, clientName } = await hourlyPrebill(page, { matters: 2 });
  await page.goto(`/prebills/${prebillId}?view=all`);

  const rows = page.getByTestId("nav-row");
  await expect(rows).toHaveCount(2);
  const order = async () => rows.evaluateAll((els) => els.map((e) => e.getAttribute("data-matter")));
  await expect.poll(order).toEqual(matterIds);

  // Sort: Código twice is the Pre-bill's order reversed; Shift+click on Valor adds it as the second key.
  const sortBar = page.getByTestId("nav-sort");
  const code = sortBar.getByRole("button", { name: "Ordenar por Código" });
  await code.click();
  await expect(page).toHaveURL(/nsort=position/);
  await code.click();
  await expect(page).toHaveURL(/nsort=-position/);
  await expect.poll(order).toEqual([...matterIds].reverse());
  await sortBar.getByRole("button", { name: "Ordenar por Valor" }).click({ modifiers: ["Shift"] });
  await expect(page).toHaveURL(/nsort=-position%2Cnet/);
  await expect(sortBar.getByRole("button", { name: /Ordenar por Valor/ })).toContainText("2");

  // Filter: a review status no section has empties the list and says what to do; the chip's ✕ brings them back.
  const nav = page.getByRole("navigation", { name: /casos/i });
  await nav.getByTestId("grid-filter").click();
  const dialog = page.getByRole("dialog", { name: "Filtrar a lista" });
  await dialog.getByRole("combobox", { name: "Condição 1: Campo" }).selectOption({ label: "Situação da revisão" });
  await dialog.getByRole("group", { name: "Condição 1: Valor" }).getByLabel("Concluída", { exact: true }).check();
  await dialog.getByRole("button", { name: "Aplicar filtro" }).click();
  await expect(page).toHaveURL(/nf=state%3Ain%3AConcluded/);
  await expect(rows).toHaveCount(0);
  await expect(page.getByTestId("nav-empty")).toContainText("Nenhum caso atende ao filtro");
  await expect(nav.getByTestId("grid-filter")).toHaveText(/Filtrar \(1\)/);
  await expect(nav.getByTestId("grid-filter")).toBeFocused();
  await nav.getByRole("button", { name: /Remover filtro Situação da revisão/ }).click();
  await expect(rows).toHaveCount(2);

  // The Client: its sections stay; the link keeps the filter through a reload.
  await nav.getByTestId("grid-filter").click();
  await dialog.getByRole("combobox", { name: "Condição 1: Campo" }).selectOption({ label: "Cliente" });
  await dialog.getByRole("group", { name: "Condição 1: Valor" }).getByText(clientName).click();
  await dialog.getByRole("button", { name: "Aplicar filtro" }).click();
  await expect(page).toHaveURL(/nf=client%3Ain%3A/);
  await page.reload();
  await expect(nav.getByText(new RegExp(`Cliente é .*${clientName}`))).toBeVisible();
  await expect(rows).toHaveCount(2);
  await expect.poll(order).toEqual([...matterIds].reverse());

  // Profissionais: a header sorts; a filter that keeps nobody says so, and one that keeps the row totals only it.
  await page.getByRole("tab", { name: "Profissionais" }).click();
  const table = page.getByTestId("prebill-professionals");
  await table.getByRole("button", { name: "Ordenar por Revisado" }).click();
  await expect(page).toHaveURL(/psort=hours/);
  await expect(table.getByRole("columnheader", { name: /Revisado/ }).first()).toHaveAttribute("aria-sort", "ascending");
  const filter = page.locator("[data-tour='prebill-professionals-filter']").getByTestId("grid-filter");
  await filter.click();
  await dialog.getByRole("combobox", { name: "Condição 1: Campo" }).selectOption({ label: "Horas revisadas" });
  await dialog.getByRole("combobox", { name: "Condição 1: Operador" }).selectOption({ label: "é maior que" });
  await dialog.getByLabel("Condição 1: Valor", { exact: true }).fill("100");
  await dialog.getByRole("button", { name: "Aplicar filtro" }).click();
  await expect(page.getByText("Nenhum profissional atende ao filtro.")).toBeVisible();
  await page.getByRole("button", { name: /Remover filtro Horas revisadas/ }).click();
  await filter.click();
  await dialog.getByRole("combobox", { name: "Condição 1: Campo" }).selectOption({ label: "Profissional" });
  await dialog.getByLabel("Condição 1: Valor", { exact: true }).fill("advogada horas");
  await dialog.getByRole("button", { name: "Aplicar filtro" }).click();
  await expect(page).toHaveURL(/pf=professional%3Acontains%3Aadvogada/);
  await expect(page.getByTestId("prebill-professional")).toHaveCount(1);
  await expect(page.getByTestId("prebill-professionals-total")).toContainText("Total do filtro");
  // The navigator's own filter is still in the address beside the tab's.
  await expect(page).toHaveURL(/nf=client/);
});

/**
 * Todos os casos › Lançamentos under a navigator filter that keeps one of the two Matters: its totals row is the kept Matter's, never
 * the whole Pre-bill's stored totals (ux-v2 §6 "Other grids"). The Pre-bill has two identical sections, so the filtered billable time
 * is half the unfiltered one.
 */
test("the entries' totals row follows a navigator filter that keeps one of two Matters", async ({ page }) => {
  test.setTimeout(180_000);
  await signIn(page, "ana.admin");
  const { prebillId, matterIds } = await hourlyPrebill(page, { matters: 2 });
  await page.goto(`/prebills/${prebillId}?view=all`);
  await expect(page.getByTestId("nav-row")).toHaveCount(2);
  const lines = page.getByTestId("grid-totals-lines");
  const billable = page.getByTestId("grid-totals-billable");
  await expect(lines).toContainText("2 casos");
  const whole = (await billable.textContent()) ?? "";
  expect(whole).not.toBe("");

  // The first Matter only (a link with the filter; the dialog offers the same through its fields).
  await page.goto(`/prebills/${prebillId}?view=all&nf=${encodeURIComponent("position:eq:1")}`);
  await expect(page.getByTestId("nav-row")).toHaveCount(1);
  await expect(page.getByTestId("nav-row")).toHaveAttribute("data-matter", matterIds[0]!);
  await expect(lines).toContainText("1 caso");
  await expect(billable).not.toHaveText(whole);

  // A link whose sort the server refuses says so with a way out, never an endless skeleton or an empty list.
  await page.goto(`/prebills/${prebillId}?tab=professionals&psort=nonsense`);
  const refused = page.getByTestId("professionals-refused");
  await expect(refused.getByRole("alert")).toContainText("filtro ou uma ordenação que a lista não aceita");
  await refused.getByRole("button", { name: "Limpar filtros" }).click();
  await expect(page).not.toHaveURL(/psort=/);
  await expect(page.getByTestId("prebill-professional").first()).toBeVisible();
});
