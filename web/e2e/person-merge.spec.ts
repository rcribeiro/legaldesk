import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Unificar cadastros (ADR-0028). The demo Tenant has no duplicates (the API refuses them; only migration creates them), so
// this checks the screen answers end to end; merging itself is covered by the API tests.
test("a Tenant Admin opens Unificar cadastros and is told when there is nothing to merge", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.goto("/persons/merge?taxId=00000000000191");
  await expect(page.getByRole("heading", { name: "Unificar cadastros" })).toBeVisible();
  await expect(page.getByText("Não há outros cadastros com este CPF/CNPJ.")).toBeVisible();
});
