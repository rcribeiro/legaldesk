import { expect, test } from "@playwright/test";

test.describe("with a Spanish-speaking browser", () => {
  test.use({ locale: "es-AR" });

  test("the app follows the browser language and remembers an explicit choice", async ({ page }) => {
    await page.goto("/");
    await expect(page.getByRole("button", { name: "Iniciar sesión", exact: true })).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("lang", "es");

    await page.getByLabel("Idioma").selectOption("en");
    await expect(page.getByRole("button", { name: "Sign in", exact: true })).toBeVisible();
    await expect(page.locator("html")).toHaveAttribute("lang", "en");

    await page.reload();
    await expect(page.getByRole("button", { name: "Sign in", exact: true })).toBeVisible();
    await expect(page.getByRole("button", { name: "Light theme" })).toBeVisible();
  });
});

test.describe("with a browser in an unsupported language", () => {
  test.use({ locale: "de-DE" });

  test("the app falls back to pt-BR", async ({ page }) => {
    await page.goto("/");
    await expect(page.getByRole("button", { name: "Entrar", exact: true })).toBeVisible();
  });
});
