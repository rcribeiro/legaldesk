import { expect, test, type Page } from "@playwright/test";

/**
 * The Keycloak sign-in pages use the LegalDesk theme (ADR-0050): a form panel beside a brand panel (a compact header on
 * a phone), juriTIs DS Core colours in light and dark, Open Sans, 44 px controls and the app's wording.
 * The ids e2e/sign-in.ts relies on (#username, #password, #kc-login) are Keycloak's own and must stay.
 */
async function openSignIn(page: Page) {
  await page.goto("/");
  await page.getByRole("button", { name: "Entrar" }).click();
  await page.waitForURL(/\/realms\/legaldesk\//);
  await page.evaluate(() => document.fonts.ready);
}

const style = (page: Page, selector: string, property: "backgroundColor" | "fontFamily" | "height") =>
  page
    .locator(selector)
    .first()
    .evaluate((el, p) => getComputedStyle(el)[p], property);

test.describe("light", () => {
  test.use({ colorScheme: "light", viewport: { width: 1440, height: 900 } });

  test("the sign-in page has the brand panel, DS colours and font, comfortable fields and the app's wording", async ({
    page,
  }, testInfo) => {
    await openSignIn(page);

    const brand = page.getByRole("complementary", { name: "LegalDesk" });
    await expect(brand).toBeVisible();
    await expect(brand).toContainText("Casos, horas e faturamento do seu escritório em um só lugar.");
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("Acesse sua conta");
    await expect(page.getByText("Entre com seu usuário e senha do LegalDesk.")).toBeVisible();
    await expect(page.getByLabel("Usuário ou e-mail")).toBeVisible();
    await expect(page.getByRole("checkbox", { name: "Lembrar de mim" })).toBeVisible();
    await expect(page.getByRole("combobox", { name: "Idioma" })).toBeVisible();
    await expect(page.locator("#kc-login")).toHaveText("Entrar");
    expect(await style(page, "#kc-login", "backgroundColor")).toBe("rgb(39, 64, 89)"); // DS background/brand-base
    expect(parseFloat(await style(page, "#username", "height"))).toBeGreaterThanOrEqual(40);
    expect(await style(page, "body", "fontFamily")).toContain("Open Sans");
    expect(await page.evaluate(() => document.fonts.check('14px "Open Sans Variable"'))).toBe(true);
    await expect(page).toHaveTitle("Entrar | LegalDesk");
    await testInfo.attach("sign-in-light", {
      body: await page.screenshot({ fullPage: true }),
      contentType: "image/png",
    });

    await page.getByRole("link", { name: "Esqueceu a senha?" }).click();
    await expect(page.getByRole("heading", { level: 1 })).toHaveText("Redefinir senha");
    await expect(page.getByRole("complementary", { name: "LegalDesk" })).toBeVisible();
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
  test.use({ colorScheme: "dark", viewport: { width: 1440, height: 900 } });

  test("the sign-in page follows the system's dark theme", async ({ page }, testInfo) => {
    await openSignIn(page);
    expect(await style(page, ".ld-panel", "backgroundColor")).toBe("rgb(32, 36, 39)"); // the dark card
    expect(await style(page, "#kc-login", "backgroundColor")).toBe("rgb(149, 179, 208)"); // primary/x-contrast
    await testInfo.attach("sign-in-dark", {
      body: await page.screenshot({ fullPage: true }),
      contentType: "image/png",
    });
  });
});

test.describe("phone", () => {
  test.use({ viewport: { width: 390, height: 844 } });

  test("on a phone the brand panel is a compact header and nothing scrolls sideways", async ({ page }, testInfo) => {
    await openSignIn(page);
    const brand = page.getByRole("complementary", { name: "LegalDesk" });
    expect((await brand.boundingBox())!.height).toBeLessThanOrEqual(64);
    await expect(page.getByText("Casos, horas e faturamento do seu escritório em um só lugar.")).toBeHidden();
    await expect(page.locator("#kc-login")).toBeVisible();
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);
    await testInfo.attach("sign-in-phone", {
      body: await page.screenshot({ fullPage: true }),
      contentType: "image/png",
    });
  });
});
