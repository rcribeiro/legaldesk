import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Reclassification Windows (ADR-0042 §4) on the shared demo Tenant: with no Cut-off on, a window changes nothing for other specs.
test("a Tenant Admin opens a reclassification window and ends it early", async ({ page }) => {
  await signIn(page, "ana.admin");
  const reason = `Reclassificação E2E ${Date.now() % 100_000_000}`;

  await page.getByRole("link", { name: "Desbloqueios e reclassificações", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Desbloqueios e reclassificações", level: 1 })).toBeVisible();
  const windows = page.locator("[data-tour='reclassification-windows']");

  await windows.getByRole("button", { name: "Nova janela" }).click();
  await windows.locator("#window-from").fill("2026-10-01");
  await windows.locator("#window-to").fill("2026-10-31");
  await windows.locator("#window-until").fill("2099-12-31T18:00");
  await windows.getByRole("button", { name: "Salvar" }).click();
  await expect(windows.getByText("Informe o motivo.")).toBeVisible();

  await windows.locator("#window-reason").fill(reason);
  await windows.getByRole("button", { name: "Salvar" }).click();
  await expect(windows.getByRole("status")).toContainText("Janela de reclassificação criada.");
  const row = windows.getByRole("row", { name: new RegExp(reason) });
  await expect(row).toContainText("Qualquer pessoa");
  await expect(row).toContainText("Em vigor");

  // "Encerrar" sits on the row under the window's row; it asks to confirm on the row itself.
  await row.locator("xpath=following-sibling::tr[1]").getByRole("button", { name: "Encerrar" }).click();
  await windows.getByRole("group", { name: "Encerrar" }).getByRole("button", { name: "Encerrar" }).click();
  await expect(windows.getByRole("status")).toContainText("Exceção encerrada.");
  await windows.getByRole("tab", { name: "Encerrados" }).click();
  await expect(windows.getByRole("row", { name: new RegExp(reason) })).toContainText("Encerrado por ana.admin");
});
