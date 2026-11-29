import net from "node:net";

import { chromium } from "@playwright/test";

import { accessToken, signIn } from "./sign-in";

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
 * Guided Tours would start by themselves and cover the pages the specs use, so the demo Users get the User Preference
 * "Não iniciar tours automaticamente" (`tours.auto` = off), as any User can choose in the help panel. tours.spec.ts
 * turns it back on, for its own page only, to test the first-visit start.
 */
async function turnOffAutomaticTours() {
  const browser = await chromium.launch();
  try {
    for (const user of ["ana.admin", "bruno.lawyer"] as const) {
      const page = await browser.newPage({ baseURL: "http://localhost:5173", locale: "pt-BR" });
      await signIn(page, user);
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
