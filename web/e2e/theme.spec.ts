import { expect, test } from "@playwright/test";

test.use({ colorScheme: "dark" });

test("the theme follows the system and remembers an explicit choice", async ({ page }) => {
  await page.goto("/");
  const html = page.locator("html");

  await expect(html).toHaveClass(/\bdark\b/);
  await expect(page.getByRole("button", { name: "Tema do sistema" })).toHaveAttribute("aria-pressed", "true");

  await page.getByRole("button", { name: "Tema claro" }).click();
  await expect(html).not.toHaveClass(/\bdark\b/);

  await page.reload();
  await expect(html).not.toHaveClass(/\bdark\b/);
  await expect(page.getByRole("button", { name: "Tema claro" })).toHaveAttribute("aria-pressed", "true");

  await page.getByRole("button", { name: "Tema do sistema" }).click();
  await expect(html).toHaveClass(/\bdark\b/);
});
