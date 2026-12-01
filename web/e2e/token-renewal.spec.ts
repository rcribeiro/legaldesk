import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// A silent token renewal must not refetch what the open screen already loaded (efficiency audit §5.1): requests read the
// token when they are sent, so no data hook depends on it. The page clock runs ahead to the renewal (oidc-client-ts renews
// a minute before the access token expires; Keycloak's demo realm issues 5-minute tokens).
test("a silent token renewal refetches nothing on the open screen", async ({ page }) => {
  await page.clock.install();
  await signIn(page, "ana.admin");
  await page.getByRole("link", { name: "Clientes" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
  await page.waitForLoadState("networkidle");

  const tokenBefore = await storedToken();
  const refetched: string[] = [];
  const authorizations = new Set<string>();
  page.on("request", (request) => {
    const url = new URL(request.url());
    if (!url.pathname.startsWith("/api/")) return;
    authorizations.add(request.headers()["authorization"] ?? "");
    // The bell's and the header Timer's 60-second polls are timers, not refetches (the clock runs 4.5 minutes ahead here); everything
    // else this screen loaded must not run again.
    if (request.method() === "GET" && !url.pathname.startsWith("/api/notifications") && url.pathname !== "/api/timers")
      refetched.push(url.pathname + url.search);
  });

  const renewal = page.waitForResponse((r) => r.url().includes("/protocol/openid-connect/token") && r.ok());
  await page.clock.fastForward("04:30");
  await renewal;
  await expect.poll(storedToken).not.toBe(tokenBefore);
  await page.waitForTimeout(1_500); // time for any effect a renewed token would have re-run

  expect(refetched, "requests sent again after the token was renewed").toEqual([]);

  // The next request the User makes carries the renewed token.
  const tokenAfter = await storedToken();
  authorizations.clear(); // the bell may have polled with the old token before the renewal: only what follows counts
  await page.getByRole("link", { name: "Profissionais" }).first().click();
  await expect.poll(() => authorizations.has(`Bearer ${tokenAfter}`)).toBe(true);
  expect(authorizations.has(`Bearer ${tokenBefore}`)).toBe(false);

  async function storedToken() {
    return page.evaluate(() => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      return key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
    });
  }
});
