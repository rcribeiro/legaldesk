import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Pendências de cadastro (ADR-0028). The demo Tenant has no migrated data, so this checks who sees the screen and that it
// works end to end with the real API; the list contents are covered by the API tests.
test("a Tenant Admin opens Pendências de cadastro from the sidebar and lists them", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.getByRole("link", { name: "Pendências de cadastro" }).click();
  await expect(page.getByRole("heading", { name: "Pendências de cadastro" })).toBeVisible();
  await expect(page.getByRole("tab", { name: /Em aberto/ })).toBeVisible();
  await expect(page.getByText("Nenhuma pendência de cadastro").or(page.getByRole("table"))).toBeVisible();

  // The Client list offers the "Com pendências" filter, as a removable chip.
  await page.getByRole("link", { name: "Clientes" }).click();
  // Pages load with their route: until the Clients page has rendered, the previous page (with its own filters) stays.
  await expect(page.getByRole("heading", { level: 1, name: "Clientes" })).toBeVisible();
  await page.getByRole("button", { name: "Mais filtros" }).click();
  await page.getByRole("menuitem", { name: /Com pendências/ }).click();
  await expect(page.getByText("Pendências: Com pendências")).toBeVisible();
});

test("other Users don't see Pendências de cadastro", async ({ page }) => {
  await signIn(page, "bruno.lawyer");
  await expect(page.getByRole("link", { name: "Clientes" })).toBeVisible();
  await expect(page.getByRole("link", { name: "Pendências de cadastro" })).toHaveCount(0);
});
