import { expect, type Page } from "@playwright/test";

/**
 * The synthetic demo Users of infra/keycloak/realm-dev.json, one per built-in Profile (src/Host.Api/DemoTenant.cs, `make seed`).
 */
export type DemoLogin =
  | "ana.admin"
  | "bruno.lawyer"
  | "carla.partner"
  | "diego.billing"
  | "elisa.billingadmin"
  | "fabio.finance"
  | "gabi.paralegal"
  | "heitor.trainee"
  | "iris.secretary"
  | "joao.readonly"
  | "lucas.coordinator"
  | "marina.manager";

/**
 * Signs in through Keycloak as one of the synthetic demo Users (password from .env.local).
 * Guided Tours don't start by themselves for these Users in tests: global-setup.ts sets their `tours.auto` preference.
 */
export async function signIn(page: Page, user: DemoLogin, signInLabel = "Entrar") {
  const password = process.env.DEMO_USER_PASSWORD;
  expect(password, "DEMO_USER_PASSWORD must be set (see .env.example)").toBeTruthy();
  await page.goto("/");
  await page.getByRole("button", { name: signInLabel, exact: true }).click();
  await page.waitForURL(/\/realms\/legaldesk\//);
  await page.locator("#username").fill(user);
  await page.locator("#password").fill(password!);
  await page.locator("#kc-login").click();
  // The first sign-ins after `make seed` reach a cold API (JIT, first queries of every module): more than the default 5 s on CI.
  await expect(page.getByTestId("tenant")).toHaveText("demo", { timeout: 30_000 });
}

/** A valid CPF that no other run used: 9 random digits plus its check digits. */
export function randomCpf(): string {
  const base = Array.from({ length: 9 }, () => Math.floor(Math.random() * 10));
  if (base.every((d) => d === base[0])) base[0] = (base[0]! + 1) % 10;
  const digit = (digits: number[]) => {
    const sum = digits.reduce((s, d, i) => s + d * (digits.length + 1 - i), 0);
    const rest = (sum * 10) % 11;
    return rest === 10 ? 0 : rest;
  };
  const d1 = digit(base);
  return [...base, d1, digit([...base, d1])].join("");
}

/** A valid CNPJ that no other run used: 12 random alphanumeric characters plus its check digits (IN RFB 2.229/2024). */
export function randomCnpj(): string {
  const chars = "0123456789ABCDEFGHJKLMNPQRSTUVWXYZ";
  let base = "";
  for (let i = 0; i < 12; i++) base += chars[Math.floor(Math.random() * chars.length)];
  const digit = (s: string) => {
    let sum = 0;
    for (let i = s.length - 1, w = 2; i >= 0; i--, w = w === 9 ? 2 : w + 1) sum += (s.charCodeAt(i) - 48) * w;
    const rest = sum % 11;
    return rest < 2 ? 0 : 11 - rest;
  };
  const d1 = digit(base);
  return base + d1 + digit(base + d1);
}

/** The signed-in User's access token, from the OIDC session the app keeps in sessionStorage. */
export async function accessToken(page: Page): Promise<string> {
  const token = await page.evaluate(`(() => {
    for (let i = 0; i < sessionStorage.length; i++) {
      const key = sessionStorage.key(i);
      if (key && key.startsWith("oidc.user:")) return JSON.parse(sessionStorage.getItem(key)).access_token;
    }
    return null;
  })()`);
  expect(token, "signed in").toBeTruthy();
  return token as string;
}
