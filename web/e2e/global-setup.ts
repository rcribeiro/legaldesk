import { readFileSync } from "node:fs";
import net from "node:net";

import { chromium } from "@playwright/test";

import { accessToken, type DemoLogin, signIn } from "./sign-in";

/**
 * Inside the dev container the stack runs on the Docker host, but the browser must reach it at
 * localhost:5173 and localhost:8180: those are the origins Keycloak and the OIDC client expect.
 * When LEGALDESK_SERVICES_HOST is set (the dev container sets it), forward those local ports there.
 */
export default async function globalSetup() {
  const host = process.env.LEGALDESK_SERVICES_HOST;
  const servers = host ? await Promise.all([5173, 8180].map((port) => forward(port, host))) : [];
  await turnOffAutomaticTours();
  return async () => {
    await Promise.all(servers.map((server) => new Promise((resolve) => server.close(resolve))));
  };
}

/**
 * Guided Tours would start by themselves and cover the pages the specs use, so every demo User of the realm file gets the User
 * Preference "Não iniciar tours automaticamente" (`tours.auto` = off), as any User can choose in the help panel. tours.spec.ts
 * turns it back on, for its own page only, to test the first-visit start.
 */
async function turnOffAutomaticTours() {
  const browser = await chromium.launch();
  try {
    // One User at a time: ten browsers signing in at once on a cold stack overload a CI runner.
    for (const user of demoUsers()) {
      const page = await browser.newPage({ baseURL: "http://localhost:5173", locale: "pt-BR" });
      try {
        await signIn(page, user);
      } catch (error) {
        // Say who and where: the Keycloak page, an app error or the home page still loading.
        const text = (
          await page
            .locator("body")
            .innerText()
            .catch(() => "")
        ).slice(0, 500);
        throw new Error(`Sign-in of ${user} failed at ${page.url()}: ${text}`, { cause: error });
      }
      const response = await page.request.put("/api/me/preferences/tours.auto", {
        headers: { Authorization: `Bearer ${await accessToken(page)}` },
        data: { value: "off" },
      });
      if (!response.ok()) throw new Error(`Could not turn off automatic tours for ${user}: HTTP ${response.status()}`);
      await page.close();
    }
  } finally {
    await browser.close();
  }
}

/** The demo Tenant's Users, as infra/keycloak/realm-dev.json declares them (src/Host.Api/DemoTenant.cs gives them Profiles). */
function demoUsers(): DemoLogin[] {
  const realm = JSON.parse(readFileSync(new URL("../../infra/keycloak/realm-dev.json", import.meta.url), "utf8")) as {
    users: { username: string; attributes?: { tenant?: string[] } }[];
  };
  return realm.users.filter((u) => u.attributes?.tenant?.includes("demo")).map((u) => u.username as DemoLogin);
}

function forward(port: number, host: string): Promise<net.Server> {
  const server = net.createServer((client) => {
    const upstream = net.connect(port, host);
    client.pipe(upstream).pipe(client);
    client.on("error", () => upstream.destroy());
    upstream.on("error", () => client.destroy());
  });
  return new Promise((resolve, reject) => {
    server.once("error", reject);
    server.listen(port, "127.0.0.1", () => resolve(server));
  });
}
