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

// A form page opens at the section about filling it in, and its required pickers are listed as required.
test("on Lançar horas the help panel opens at the form's section and lists the required pickers", async ({ page }) => {
  await signIn(page, "bruno.lawyer");
  await page.goto("/time-entries/new");
  await expect(page.locator("main [data-field]").first()).toBeVisible();
  await page.getByRole("button", { name: "Ajuda" }).click();

  const panel = page.getByTestId("help-panel");
  await expect(panel.getByRole("heading", { name: "Ajuda: Lançar horas rapidamente" })).toBeVisible();
  const caso = panel.getByTestId("help-fields").locator("dt", { hasText: /^Caso/ });
  await expect(caso).toContainText("obrigatório");
});

// A page with several parts opens at an overview that links each part's section in the whole guide.
test("a pre-bill's help opens at the page overview, whose links open the whole guide", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.goto("/prebills");
  await page.getByRole("button", { name: "Ajuda" }).click();

  const panel = page.getByTestId("help-panel");
  const pageSection = panel.getByTestId("help-page-section");
  await expect(pageSection.getByRole("heading", { name: "A lista de pré-faturas" })).toBeVisible();
  await expect(pageSection).toContainText("Minhas revisões");
  await pageSection.getByRole("link", { name: "gere novas pré-faturas" }).click();
  await expect(
    panel.getByTestId("help-whole-guide").getByRole("heading", { name: "Gerar pré-faturas" }),
  ).toBeInViewport();
});

// A filter's help stays off the row but is one keyboard press away, next to its label.
test("a filter's help opens from the info button next to its label", async ({ page }) => {
  await signIn(page, "diego.billing");
  await page.goto("/time-entries/matter-review");
  const info = page.locator('[data-field="matter-review-from"]').getByRole("button", { name: "Sobre este campo" });
  await info.focus();
  await page.keyboard.press("Enter");
  await expect(page.getByRole("dialog")).toContainText("Primeiro dia do trabalho lançado que entra na revisão.");
  await page.keyboard.press("Escape");
  await expect(info).toBeFocused();
});
