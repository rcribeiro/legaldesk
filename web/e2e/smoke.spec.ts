import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Smoke test of the local stack: sign in through Keycloak as a synthetic test User,
// then the home page shows the API as healthy and the User's Tenant.
test("a test User signs in and sees a healthy API", async ({ page }) => {
  await signIn(page, "bruno.lawyer");
  await expect(page.getByTestId("api-health")).toHaveText("healthy");
});
