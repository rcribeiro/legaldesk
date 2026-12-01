import { expect, type Page, test } from "@playwright/test";

import { firmToday } from "../src/features/billing-arrangements/firm-month";
import { type DemoLogin, signIn } from "./sign-in";

/**
 * One smoke per demo User (docs/specs/access-by-permission.md §7: owner, 2026-12-01): they sign in to their Tenant's home page
 * with their built-in Profile active, one thing their Profile allows answers, and one it doesn't is refused (403). The server
 * decides; the screens only follow. Synthetic Users of src/Host.Api/DemoTenant.cs.
 */
type Call = { method: "GET" | "POST"; path: string; body?: unknown };

/** The Administrator may do everything: its "forbidden" is null. */

const today = firmToday();
const roles: { user: DemoLogin; profile: string; allowed: Call; forbidden: Call | null }[] = [
  {
    user: "ana.admin",
    profile: "administrator",
    allowed: { method: "GET", path: "/api/access/profiles" },
    forbidden: null,
  },
  {
    user: "bruno.lawyer",
    profile: "lawyer",
    allowed: { method: "GET", path: "/api/time-entries" },
    forbidden: { method: "POST", path: "/api/clients", body: {} },
  },
  {
    user: "carla.partner",
    profile: "partner",
    allowed: { method: "GET", path: `/api/time-entries/review?from=${today}&to=${today}` },
    forbidden: { method: "POST", path: "/api/clients", body: {} },
  },
  {
    user: "diego.billing",
    profile: "billing-clerk",
    allowed: { method: "GET", path: "/api/clients" },
    forbidden: { method: "GET", path: "/api/access/profiles" },
  },
  {
    user: "elisa.billingadmin",
    profile: "billing-admin",
    allowed: { method: "GET", path: "/api/fee-types" },
    forbidden: { method: "GET", path: "/api/access/profiles" },
  },
  {
    user: "fabio.finance",
    profile: "finance-admin",
    allowed: { method: "GET", path: "/api/clients" },
    forbidden: { method: "POST", path: "/api/matters", body: {} },
  },
  {
    user: "gabi.paralegal",
    profile: "paralegal",
    allowed: { method: "GET", path: "/api/professionals/me" },
    forbidden: { method: "POST", path: "/api/clients", body: {} },
  },
  {
    user: "heitor.trainee",
    profile: "trainee",
    allowed: { method: "GET", path: "/api/professionals/me" },
    forbidden: { method: "POST", path: "/api/matters", body: {} },
  },
  {
    user: "iris.secretary",
    profile: "secretary",
    allowed: { method: "GET", path: "/api/time-entries" },
    forbidden: { method: "POST", path: "/api/matters", body: {} },
  },
  {
    user: "joao.readonly",
    profile: "read-only",
    allowed: { method: "GET", path: "/api/matters" },
    forbidden: { method: "POST", path: "/api/time-entries", body: {} },
  },
  {
    user: "lucas.coordinator",
    profile: "coordinator",
    allowed: { method: "GET", path: `/api/time-entries/review?from=${today}&to=${today}` },
    forbidden: { method: "POST", path: "/api/clients", body: {} },
  },
  {
    user: "marina.manager",
    profile: "practice-group-leader",
    allowed: { method: "GET", path: `/api/time-entries/review?from=${today}&to=${today}` },
    forbidden: { method: "POST", path: "/api/clients", body: {} },
  },
];

/** Calls the API with the page's own token and returns the HTTP status. */
async function status(page: Page, call: Call): Promise<number> {
  return page.evaluate(async ({ method, path, body }) => {
    const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
    const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
    const r = await fetch(path, {
      method,
      headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
      body: body === undefined ? undefined : JSON.stringify(body),
    });
    return r.status;
  }, call);
}

for (const role of roles) {
  test(`${role.user} signs in with ${role.profile} and the server allows and refuses by Profile`, async ({ page }) => {
    await signIn(page, role.user);
    await expect(page.getByTestId("api-health")).toHaveText("healthy");
    const access = await page.evaluate(async () => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const r = await fetch("/api/me/access", { headers: { Authorization: `Bearer ${token}` } });
      return (await r.json()) as { activeProfile: { builtInKey: string | null } | null };
    });
    expect(access.activeProfile?.builtInKey).toBe(role.profile);
    expect(await status(page, role.allowed)).toBeLessThan(400);
    if (role.forbidden) expect(await status(page, role.forbidden)).toBe(403);
  });
}
