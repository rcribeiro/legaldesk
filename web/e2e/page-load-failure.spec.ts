import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// A page's code is loaded with its route (App.tsx). When it can't be loaded (a deploy replaced the file, the network
// dropped), the shell stays and the User is offered a reload; reloading opens the page.
test("a page whose code can't be loaded offers a reload, and the reload opens it", async ({ page }) => {
  await signIn(page, "ana.admin");
  // The page's module: src/features/clients/clients-page.tsx from the dev server, assets/clients-page-<hash>.js from a
  // build (CI serves the build, `make preview`).
  const clientsPage = /\/clients-page[.-][^/]*$/;
  await page.route(clientsPage, (route) => route.abort());

  await page.getByRole("link", { name: "Clientes" }).first().click();
  const failure = page.getByRole("alert").filter({ hasText: "Não foi possível carregar esta página" });
  await expect(failure).toBeVisible();
  await expect(page.getByRole("navigation").getByRole("link", { name: "Clientes" }).first()).toBeVisible(); // the shell is still there

  await page.unroute(clientsPage);
  await failure.getByRole("button", { name: "Recarregar" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Clientes" })).toBeVisible({ timeout: 30_000 });
});
