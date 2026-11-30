import { expect, test, type Page } from "@playwright/test";

/**
 * The Keycloak sign-in pages use the LegalDesk theme (ADR-0047): the app's brand header and wordmark, juriTIs DS Core
 * colours in light and dark, Open Sans, the app's wording, and no horizontal scroll at phone width.
 * The ids e2e/sign-in.ts relies on (#username, #password, #kc-login) are Keycloak's own and must stay.
 */
async function openSignIn(page: Page) {
  await page.goto("/");
  await page.getByRole("button", { name: "Entrar" }).click();
  await page.waitForURL(/\/realms\/legaldesk\//);
  await page.evaluate(() => document.fonts.ready);
}

const background = (page: Page, selector: string) =>
  page.locator(selector).evaluate((el) => getComputedStyle(el).backgroundColor);

test.describe("light", () => {
  test.use({ colorScheme: "light" });

  test("the sign-in page shows the LegalDesk header, DS colours and font, and the app's wording", async ({
    page,
  }, testInfo) => {
    await openSignIn(page);

    await expect(page.locator("#kc-header")).toHaveText("LegalDesk");
    expect(await background(page, "#kc-header")).toBe("rgb(39, 64, 89)"); // DS background/brand-base
    expect(await background(page, "#kc-login")).toBe("rgb(39, 64, 89)");
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("Acesse sua conta");
    await expect(page.getByLabel("Usuário ou e-mail")).toBeVisible();
    await expect(page.locator("#password")).toBeVisible();
    await expect(page.locator("#kc-login")).toHaveText("Entrar");
    expect(await page.locator("body").evaluate((el) => getComputedStyle(el).fontFamily)).toContain("Open Sans");
    expect(await page.evaluate(() => document.fonts.check('14px "Open Sans Variable"'))).toBe(true);
    await expect(page).toHaveTitle("Entrar | LegalDesk");
    await testInfo.attach("sign-in-light", {
      body: await page.screenshot({ fullPage: true }),
      contentType: "image/png",
    });

    await page.getByRole("link", { name: "Esqueceu a senha?" }).click();
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("Redefinir senha");
    await expect(page.locator("#kc-header")).toHaveText("LegalDesk");
  });

  test("a wrong password shows the error in the app's wording", async ({ page }) => {
    await openSignIn(page);
    await page.locator("#username").fill("no.such.user");
    await page.locator("#password").fill("not-the-password");
    await page.locator("#kc-login").click();
    await expect(page.getByText("Usuário ou senha inválidos.")).toBeVisible();
  });
});

test.describe("dark", () => {
  test.use({ colorScheme: "dark" });

  test("the sign-in page follows the system's dark theme", async ({ page }, testInfo) => {
    await openSignIn(page);
    expect(await background(page, "#kc-header")).toBe("rgb(16, 26, 35)"); // primary/shade, as the app's dark header
    expect(await background(page, "body")).toBe("rgb(29, 33, 36)"); // the dark surface
    await testInfo.attach("sign-in-dark", {
      body: await page.screenshot({ fullPage: true }),
      contentType: "image/png",
    });
  });
});

test.describe("phone", () => {
  test.use({ viewport: { width: 375, height: 740 } });

  test("the sign-in page fits a phone without horizontal scrolling", async ({ page }, testInfo) => {
    await openSignIn(page);
    await expect(page.locator("#kc-login")).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(375);
    await testInfo.attach("sign-in-phone", {
      body: await page.screenshot({ fullPage: true }),
      contentType: "image/png",
    });
  });
});
