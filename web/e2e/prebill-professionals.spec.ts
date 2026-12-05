import { expect, test } from "@playwright/test";

import { hourlyPrebill } from "./prebill-fixture";
import { signIn } from "./sign-in";

/**
 * The Pre-bill's *Profissionais* view (docs/specs/prebill-review-ux-v2.md §3.1; LegalDesk 12 "Resumo dos Profissionais"): the Faturista
 * sees the Professional's Category, rate, worked and revised time with their values, the share and the Pre-bill's total row, and the
 * export of the same rows. An hourly arrangement (two entries of 1:00 at R$ 400,00) set up through the API with an administrator's
 * session, in March 2025, with unique names. Synthetic data only.
 */
test("the Faturista reads the timekeeper summary with category, rate, worked and revised values and the total", async ({
  browser,
  page,
}) => {
  test.setTimeout(150_000);
  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  const { prebillId } = await hourlyPrebill(admin);
  await admin.close();

  await signIn(page, "diego.billing");
  await page.goto(`/prebills/${prebillId}`);
  await page.getByRole("tab", { name: "Profissionais" }).click();

  const table = page.getByTestId("prebill-professionals");
  for (const header of [
    "Categoria",
    "Valor-hora",
    "Trabalhado",
    "Total trabalhado",
    "Revisado",
    "Total revisado",
    "% do valor",
  ])
    await expect(table.getByRole("columnheader", { name: `Ordenar por ${header}`, exact: true })).toBeVisible();
  const row = page.getByTestId("prebill-professional");
  await expect(row).toHaveCount(1);
  await expect(row).toContainText("Categoria H");
  await expect(row).toContainText("400,00");
  await expect(row).toContainText("800,00");
  await expect(row).toContainText("100,00 %");
  const total = page.getByTestId("prebill-professionals-total");
  await expect(total).toContainText("Total");
  await expect(total).toContainText("800,00");
  await expect(page.getByTestId("professionals-no-amounts")).toBeEmpty();
  await expect(page.locator("[data-tour='prebill-professionals-export']").getByRole("button")).toBeEnabled();
});
