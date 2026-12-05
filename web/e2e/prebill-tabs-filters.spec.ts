import { expect, test } from "@playwright/test";

import { hourlyPrebill } from "./prebill-fixture";
import { signIn } from "./sign-in";

/**
 * Sort and filter of the Pre-bill's Pagadores, Instruções and Histórico tabs (docs/specs/prebill-review-ux-v2.md §6 "Other grids",
 * step 8c): a header or Ordenar button sorts, Filtrar adds chips, both in the address, and a filter that keeps nothing says what to do.
 * A synthetic hourly Pre-bill, as the administrator (who sees amounts). Synthetic data only.
 */
test("the Pagadores, Instruções and Histórico tabs sort and filter, kept in the address", async ({ page }) => {
  test.setTimeout(180_000);
  await signIn(page, "ana.admin");
  const { prebillId } = await hourlyPrebill(page, { matters: 1 });
  const dialog = page.getByRole("dialog", { name: "Filtrar a lista" });

  // Pagadores: a header sorts; a payor nobody is called empties the table with words; the chip's ✕ brings the rows back.
  await page.goto(`/prebills/${prebillId}?tab=payors`);
  const payors = page.getByTestId("prebill-payors");
  await expect(page.getByTestId("prebill-payor").first()).toBeVisible();
  await payors.getByRole("button", { name: /Ordenar por Participação/ }).click();
  await expect(page).toHaveURL(/gsort=share/);
  const payorFilter = page.locator("[data-tour='prebill-payors-filter']").getByTestId("grid-filter");
  await payorFilter.click();
  await dialog.getByRole("combobox", { name: "Condição 1: Campo" }).selectOption({ label: "Pagador" });
  await dialog.getByLabel("Condição 1: Valor", { exact: true }).fill("ninguém com este nome");
  await dialog.getByRole("button", { name: "Aplicar filtro" }).click();
  await expect(page).toHaveURL(/gf=payor%3Acontains/);
  await expect(page.getByText("Nenhum pagador atende ao filtro.")).toBeVisible();
  await page.getByRole("button", { name: /Remover filtro Pagador/ }).click();
  await expect(page.getByTestId("prebill-payor").first()).toBeVisible();

  // Instruções: two kinds written here, then only the invoice texts; the sort is a button row above the list.
  await page.getByRole("tab", { name: "Instruções" }).click();
  const panel = page.getByRole("tabpanel");
  await panel.getByTestId("instruction-text").fill("Conferir as horas de outubro");
  await panel.getByRole("button", { name: "Adicionar" }).click();
  await expect(panel.getByTestId("instructions-list")).toContainText("Conferir as horas de outubro");
  await panel.getByLabel("Tipo", { exact: true }).selectOption("InvoiceText");
  await panel.getByTestId("instruction-text").fill("Honorários de outubro");
  await panel.getByRole("button", { name: "Adicionar" }).click();
  await expect(panel.getByTestId("instructions-list")).toContainText("Honorários de outubro");
  await panel.locator("[data-tour='instructions-view']").getByTestId("grid-filter").click();
  await dialog.getByRole("combobox", { name: "Condição 1: Campo" }).selectOption({ label: "Tipo" });
  await dialog.getByRole("group", { name: "Condição 1: Valor" }).getByLabel("Texto da fatura", { exact: true }).check();
  await dialog.getByRole("button", { name: "Aplicar filtro" }).click();
  await expect(page).toHaveURL(/if=kind%3Ain%3AInvoiceText/);
  await expect(panel.getByTestId("instructions-list")).toContainText("Honorários de outubro");
  await expect(panel.getByTestId("instructions-list")).not.toContainText("Conferir as horas de outubro");
  await panel.getByTestId("instructions-sort").getByRole("button", { name: "Ordenar por Escrita por" }).click();
  await expect(page).toHaveURL(/isort=by/);

  // Histórico: only the generation, then oldest first; a reload keeps both.
  await page.getByRole("tab", { name: "Histórico" }).click();
  await page.locator("[data-tour='prebill-history-view']").getByTestId("grid-filter").click();
  await dialog.getByRole("combobox", { name: "Condição 1: Campo" }).selectOption({ label: "Evento" });
  await dialog.getByRole("group", { name: "Condição 1: Valor" }).getByLabel("Gerada", { exact: true }).check();
  await dialog.getByRole("button", { name: "Aplicar filtro" }).click();
  await expect(page).toHaveURL(/hf=kind%3Ain%3AGenerated/);
  const history = page.getByTestId("prebill-history").getByRole("listitem");
  await expect(history).toHaveCount(1);
  await expect(history.first()).toContainText("Gerada");
  await page.getByRole("button", { name: /Remover filtro Evento/ }).click();
  await expect(page.getByTestId("prebill-history")).toContainText("Instruções e textos da fatura");
  await page.getByTestId("history-sort").getByRole("button", { name: "Ordenar por Data e hora" }).click();
  await expect(page).toHaveURL(/hsort=at/);
  await page.reload();
  await expect(history.first()).toContainText("Gerada");
});
