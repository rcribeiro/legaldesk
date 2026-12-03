import { expect, test, type Page } from "@playwright/test";

import { accessToken, randomCnpj, signIn } from "./sign-in";

// Exports (ADR-0048). CI starts the stack with the inline limit lowered to 5 rows (EXPORTS_INLINE_ROW_LIMIT), so a list of 6
// synthetic Clients goes to the worker; one Client is written within the request.
async function clientsNamed(page: Page, prefix: string, count: number) {
  const headers = { Authorization: `Bearer ${await accessToken(page)}` };
  for (let i = 0; i < count; i++) {
    const response = await page.request.post("/api/clients", {
      headers,
      data: {
        person: {
          kind: "Company",
          name: `${prefix} ${i}`,
          taxId: randomCnpj(),
          addresses: [{ street: "Rua Exemplo", municipalityCode: "3550308", main: true }],
        },
      },
    });
    expect(response.ok(), await response.text()).toBe(true);
  }
}

test("a small export downloads at once and shows in My exports", async ({ page }) => {
  await signIn(page, "ana.admin");
  const prefix = `Exportacao Pequena ${Date.now() % 100_000_000}`;
  await clientsNamed(page, prefix, 1);

  await page.goto(`/clients?search=${encodeURIComponent(prefix)}`);
  await expect(page.getByTestId("result-count")).toHaveText("1 registro");
  const download = page.waitForEvent("download");
  await page.getByRole("button", { name: "Exportar" }).click();
  expect((await download).suggestedFilename()).toMatch(/^clientes-\d{4}-\d{2}-\d{2}-\d{4}\.csv$/);
  await expect(page.getByText("Arquivo exportado.")).toBeVisible();

  await page.getByRole("button", { name: "Minha conta" }).click();
  await page.getByRole("link", { name: "Minhas exportações" }).click();
  await expect(page.getByRole("heading", { name: "Minhas exportações" })).toBeVisible();
  const row = page.getByRole("row", { name: new RegExp(prefix) }).first();
  await expect(row).toBeVisible();
  // Filtros shows the filters as the list showed them, not its query string.
  await expect(row.getByRole("list", { name: "Filtros" })).toHaveText(`Pesquisar: “${prefix}”`);
  await expect(row).not.toContainText("search=");
});

test("a large export runs in the background, shows progress, notifies and downloads from My exports", async ({
  page,
}) => {
  test.setTimeout(300_000); // the worker may still be starting when the suite begins
  await signIn(page, "ana.admin");
  const prefix = `Exportacao Grande ${Date.now() % 100_000_000}`;
  await clientsNamed(page, prefix, 6);

  await page.goto(`/clients?search=${encodeURIComponent(prefix)}`);
  await expect(page.getByTestId("result-count")).toHaveText("6 registros");
  await page.getByRole("button", { name: "Exportar" }).click();
  // Above the server's inline limit the button asks first, with the row count (a DS dialog).
  const dialog = page.getByRole("alertdialog", { name: "Exportar em segundo plano" });
  await expect(dialog).toContainText("Esta lista tem 6 linhas.");
  await dialog.getByRole("button", { name: "Exportar" }).click();
  await expect(page.getByText("Exportação iniciada.")).toBeVisible();
  const toast = page.getByTestId("export-toast").last();
  await expect(toast).toContainText(/Exportando Clientes|está pronta/);

  // The worker writes it; the toast follows it and the bell gets the notification.
  await expect(toast).toContainText("Sua exportação de Clientes está pronta: 6 linhas.", { timeout: 180_000 });
  await expect(page.getByTestId("notification-unread")).toBeVisible({ timeout: 30_000 });
  await page.getByRole("button", { name: /^Notificações/ }).click();
  await page
    .getByRole("dialog", { name: "Notificações" })
    .getByText("Sua exportação de Clientes está pronta: 6 linhas.")
    .first()
    .click();
  await expect(page).toHaveURL(/\/exports\?id=/);

  const row = page.locator("tr.bg-accent");
  await row.getByRole("button", { name: "Ações" }).click();
  const download = page.waitForEvent("download");
  await page.getByRole("menuitem", { name: "Baixar" }).click();
  expect((await download).suggestedFilename()).toMatch(/^clientes-.*\.csv$/);
  await expect(page.getByText("O download começou.")).toBeVisible();
});

test("an administrator sees every export at Administração › Exportações", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.goto("/administration/exports");
  await expect(page.getByRole("heading", { name: "Exportações" })).toBeVisible();
  await expect(page.getByRole("tab", { name: /Todas/ })).toBeVisible();
});
