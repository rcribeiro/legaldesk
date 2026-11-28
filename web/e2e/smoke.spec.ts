import { expect, test } from "@playwright/test";

// Smoke test of the local stack: sign in through Keycloak as a synthetic test User,
// then the home page shows the API as healthy and the User's Tenant.
test("a test User signs in and sees a healthy API", async ({ page }) => {
  const password = process.env.DEMO_USER_PASSWORD;
  expect(password, "DEMO_USER_PASSWORD must be set (see .env.example)").toBeTruthy();

  await page.goto("/");
  await page.getByRole("button", { name: "Entrar" }).click();

  await page.waitForURL(/\/realms\/legaldesk\//);
  await page.locator("#username").fill("bruno.lawyer");
  await page.locator("#password").fill(password!);
  await page.locator("#kc-login").click();

  await expect(page.getByTestId("api-health")).toHaveText("healthy");
  await expect(page.getByTestId("tenant")).toHaveText("demo");
});
