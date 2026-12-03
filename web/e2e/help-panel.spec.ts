import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// The help panel opens a Feature's guide at the section about the page, titled with that section (tour.json "sections",
// enforced by scripts/check-feature-guides.mjs), and renders the guides' tables as tables, never as raw Markdown.
test("on Revisão por caso the help panel opens at its section, titled with it", async ({ page }) => {
  await signIn(page, "diego.billing");
  await page.goto("/time-entries/matter-review");
  await expect(page.getByRole("heading", { level: 1, name: "Revisão por caso" })).toBeVisible();
  await page.getByRole("button", { name: "Ajuda" }).click();

  const panel = page.getByTestId("help-panel");
  await expect(panel.getByRole("heading", { name: "Ajuda: Revisão por caso" })).toBeVisible();
  await expect(panel.getByTestId("help-feature")).toHaveText("Lançamento de horas (Timesheet)");
  const pageSection = panel.getByTestId("help-page-section");
  await expect(pageSection.getByRole("heading", { name: "Revisão por caso" })).toBeVisible();
  await expect(pageSection.getByRole("heading", { name: "Corte de timesheet" })).toHaveCount(0);

  // The whole guide is one click away, and its cut-off table is a table, not pipes.
  await panel.getByText("Ver o guia completo").click();
  const wholeGuide = panel.getByTestId("help-whole-guide");
  await expect(wholeGuide.getByRole("columnheader", { name: "Corte" })).toBeVisible();
  await expect(wholeGuide.getByRole("table").first()).toBeVisible();
  await expect(panel).not.toContainText("|---");
  await expect(panel).not.toContainText("| Corte");
});

test("a guide table renders as a table with header cells in the page's section", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.goto("/profiles");
  await page.getByRole("button", { name: "Ajuda" }).click();

  const pageSection = page.getByTestId("help-panel").getByTestId("help-page-section");
  await expect(pageSection.getByRole("heading", { name: "Perfis que já vêm prontos" })).toBeVisible();
  const table = pageSection.getByRole("table");
  await expect(table).toBeVisible();
  await expect(table.getByRole("columnheader", { name: "Perfil" })).toBeVisible();
  await expect(table.getByRole("row")).not.toHaveCount(0);
  await expect(pageSection).not.toContainText("|");
  // The table scrolls inside the panel: the page itself never scrolls sideways.
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
    await page.evaluate(() => document.documentElement.clientWidth),
  );
});
