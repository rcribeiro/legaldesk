import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Reclassification Windows (ADR-0042 §4) on the shared demo Tenant, where the cut-off is off: the screen explains that only
// closed days can be chosen. Creating and ending windows and unlocks is covered by the API tests (CutoffApiTests), which
// control the clock and the cut-off without touching other specs.
test("a Tenant Admin opens Desbloqueios e reclassificações and is told why a window needs closed days", async ({
  page,
}) => {
  await signIn(page, "ana.admin");

  await page.getByRole("link", { name: "Desbloqueios e reclassificações", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Desbloqueios e reclassificações", level: 1 })).toBeVisible();
  await expect(
    page.locator("[data-tour='cutoff-unlocks']").getByRole("heading", { name: "Desbloqueios de período" }),
  ).toBeVisible();
  const windows = page.locator("[data-tour='reclassification-windows']");

  await windows.getByRole("button", { name: "Nova janela" }).click();
  await windows.locator("#window-from").fill("2020-01-01");
  await windows.locator("#window-to").fill("2020-01-31");
  await windows.locator("#window-until").fill("2099-12-31T18:00");
  await windows.getByRole("button", { name: "Salvar" }).click();
  await expect(windows.getByText("Informe o motivo.")).toBeVisible();

  await windows.locator("#window-reason").fill("Reclassificação E2E");
  await windows.getByRole("button", { name: "Salvar" }).click();
  await expect(windows.getByText(/Nenhum dia está fechado|Escolha só dias fechados/)).toBeVisible();
  await windows.getByRole("button", { name: "Cancelar" }).click();
  await windows.getByRole("tab", { name: "Encerrados" }).click();
  await expect(windows.getByRole("tab", { name: "Encerrados" })).toHaveAttribute("aria-selected", "true");
});
