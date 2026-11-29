import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Sorting by column, combined advanced filters kept in the URL, and export (docs/ux/list-parity.md). Synthetic 'demo' data.
test("a list sorts by its columns, combines advanced filters in a shareable URL and exports", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.goto("/clients");

  // The default order shows on its header, and the number of records is announced.
  await expect(page.getByRole("columnheader", { name: /Razão social/ })).toHaveAttribute("aria-sort", "ascending");
  await expect(page.getByTestId("result-count")).toHaveText(/registro/);

  // A header click sorts ascending, a second one descending; screen readers hear it through aria-sort.
  const code = page.getByRole("columnheader", { name: /Código/ });
  await page.getByRole("button", { name: "Ordenar por Código" }).click();
  await expect(page).toHaveURL(/sort=code/);
  await expect(code).toHaveAttribute("aria-sort", "ascending");
  await page.getByRole("button", { name: "Ordenar por Código" }).press("Enter");
  await expect(page).toHaveURL(/sort=-code/);
  await expect(code).toHaveAttribute("aria-sort", "descending");

  // Two conditions together: opened from 2000 on, and Etapa is Efetivo (Active).
  await page.getByRole("button", { name: "Filtro avançado" }).click();
  await page.getByRole("combobox", { name: "Condição 1: Campo" }).selectOption({ label: "Data de abertura" });
  await page.getByRole("combobox", { name: "Condição 1: Operador" }).selectOption({ label: "é a partir de" });
  await page.getByLabel("Condição 1: Valor", { exact: true }).fill("2000-01-01");
  await page.getByRole("button", { name: "Adicionar condição" }).click();
  await page.getByRole("combobox", { name: "Condição 2: Campo" }).selectOption({ label: "Etapa" });
  await page.getByRole("group", { name: "Condição 2: Valor" }).getByLabel("Efetivo").check();
  await page.getByRole("button", { name: "Aplicar filtro" }).click();

  await expect(page).toHaveURL(/f=openedOn%3Agte%3A2000-01-01/);
  await expect(page).toHaveURL(/f=stage%3Ain%3AActive/);
  await expect(page.getByText(/Data de abertura é a partir de 01\/01\/2000/)).toBeVisible();
  await expect(page.getByRole("button", { name: "Filtro avançado (2)" })).toBeFocused();

  // The URL is the list: reloading (or sharing it) keeps the sort and the conditions.
  await page.reload();
  await expect(page.getByText(/Etapa é Efetivo/)).toBeVisible();
  await expect(code).toHaveAttribute("aria-sort", "descending");

  // Export downloads what the list shows.
  const download = page.waitForEvent("download");
  await page.getByRole("button", { name: "Exportar" }).click();
  expect((await download).suggestedFilename()).toMatch(/^clientes-\d{4}-\d{2}-\d{2}\.csv$/);
  await expect(page.getByText("Arquivo exportado.")).toBeVisible();

  // A chip removes its condition; "Limpar filtros" removes the rest.
  await page.getByRole("button", { name: /Remover filtro Etapa é Efetivo/ }).click();
  await expect(page).not.toHaveURL(/stage%3Ain/);
  await page.getByRole("button", { name: "Limpar filtros" }).click();
  await expect(page).not.toHaveURL(/f=/);

  // A link with a filter the list doesn't know says so, and offers to clear it.
  await page.goto("/clients?f=nope:contains:x");
  await expect(page.getByText(/filtro ou uma ordenação que a lista não aceita/)).toBeVisible();
  await page.getByRole("alert").getByRole("button", { name: "Limpar filtros" }).click();
  await expect(page).toHaveURL(/\/clients$/);
  await expect(page.getByTestId("result-count")).toHaveText(/registro/);
});
