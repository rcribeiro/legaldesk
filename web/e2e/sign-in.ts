import { expect, type Page } from "@playwright/test";

/** Signs in through Keycloak as one of the synthetic demo Users (password from .env.local). */
export async function signIn(page: Page, user: "ana.admin" | "bruno.lawyer", signInLabel = "Entrar") {
  const password = process.env.DEMO_USER_PASSWORD;
  expect(password, "DEMO_USER_PASSWORD must be set (see .env.example)").toBeTruthy();
  await page.goto("/");
  await page.getByRole("button", { name: signInLabel }).click();
  await page.waitForURL(/\/realms\/legaldesk\//);
  await page.locator("#username").fill(user);
  await page.locator("#password").fill(password!);
  await page.locator("#kc-login").click();
  await expect(page.getByTestId("tenant")).toHaveText("demo");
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
