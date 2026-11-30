import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Home Dashboard (ADR-0040, docs/specs/home-dashboard.md). The Widgets' data is covered by the API tests; this checks the
// screen end to end: the layout, edit mode and the catalogue, and that loading never sends a request per Widget.
test("the Home Dashboard loads its layout once and opens the catalogue in edit mode", async ({ page }) => {
  const layoutRequests: string[] = [];
  const dataRequests: string[] = [];
  page.on("request", (request) => {
    const url = new URL(request.url());
    if (url.pathname === "/api/dashboard" && request.method() === "GET") layoutRequests.push(url.pathname);
    if (url.pathname === "/api/dashboard/data") dataRequests.push(request.postData() ?? "");
  });

  await signIn(page, "ana.admin");
  await expect(page.getByTestId("dashboard-greeting")).toBeVisible();
  await expect(page.getByText("Perfil: Administrador")).toBeVisible();
  await expect(page.getByTestId("dashboard-grid").or(page.getByTestId("dashboard-empty"))).toBeVisible();
  expect(layoutRequests).toHaveLength(1);
  expect(dataRequests.length).toBeLessThanOrEqual(1);

  await page.getByRole("button", { name: "Personalizar" }).click();
  await expect(page.getByTestId("dashboard-edit-bar")).toBeVisible();
  await page.getByTestId("add-widgets").click();
  const catalogue = page.getByTestId("widget-catalogue");
  await expect(catalogue.getByRole("heading", { name: "Catálogo de widgets" })).toBeVisible();
  await expect(catalogue.getByRole("searchbox", { name: "Buscar widgets" })).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(catalogue).toBeHidden();
  await page.getByRole("button", { name: "Cancelar" }).click();
  await expect(page.getByRole("button", { name: "Personalizar" })).toBeVisible();
});

// Example 21 with 24 Widgets: the layout, catalogue and data are served by the test (the real Widgets are fewer than 24),
// so this checks the browser's batching: one batch for the Widgets near the viewport, a few more while scrolling, never
// one request per Widget, and every key exactly once.
test("24 Widgets load in one batch above the fold and a few lazy batches below it", async ({ page }) => {
  const keys = Array.from({ length: 24 }, (_, i) => `test.k${String(i + 1).padStart(2, "0")}`);
  const batches: string[][] = [];
  await page.route("**/api/dashboard", (route) =>
    route.request().method() === "GET"
      ? route.fulfill({
          json: {
            profile: { id: "p", name: "Administrador", builtInKey: "administrator" },
            version: 1,
            isDefault: false,
            widgets: keys.map((key) => ({ key, size: "L" })),
          },
        })
      : route.fallback(),
  );
  await page.route("**/api/dashboard/catalogue", (route) =>
    route.fulfill({
      json: keys.map((key) => ({ key, area: "Time", visual: "kpi", sizes: ["L"], defaultSize: "L", settings: [] })),
    }),
  );
  await page.route("**/api/dashboard/data", (route) => {
    const asked = (JSON.parse(route.request().postData() ?? "{}") as { widgets: { key: string }[] }).widgets.map(
      (w) => w.key,
    );
    batches.push(asked);
    const body = asked
      .map((key) =>
        JSON.stringify({
          key,
          asOf: new Date().toISOString(),
          data: { unit: "count", total: 1, count: 1, categories: [{ key: "a", label: "A", value: 1 }] },
        }),
      )
      .join("\n");
    return route.fulfill({ contentType: "application/x-ndjson", body: `${body}\n` });
  });

  const first = page.waitForRequest("**/api/dashboard/data");
  await signIn(page, "ana.admin");
  await first;
  await expect(page.getByTestId(`widget-${keys[0]}`).getByTestId("kpi-value")).toBeVisible();
  expect(batches).toHaveLength(1);
  expect(batches[0]!.length).toBeLessThan(24);

  // Scroll to the end: the rest arrive in a few batches, each Widget once.
  for (let i = 0; i < 12 && batches.flat().length < 24; i++) {
    await page.mouse.wheel(0, 1500);
    await page.waitForTimeout(300);
  }
  await expect(page.getByTestId(`widget-${keys[23]}`).getByTestId("kpi-value")).toBeVisible();
  expect(batches.flat().sort()).toEqual(keys);
  expect(batches.length).toBeLessThanOrEqual(4);
});

// Example 11: a save from a stale tab gets 409; the screen reloads the stored layout and says so. The API is served by the
// test so the conflict is certain.
test("saving from a stale tab reloads the stored layout and says so", async ({ page }) => {
  const keys = ["test.a", "test.b"];
  let layoutLoads = 0;
  await page.route("**/api/dashboard", (route) => {
    if (route.request().method() === "PUT") return route.fulfill({ status: 409, json: { message: "stale" } });
    layoutLoads++;
    return route.fulfill({
      json: { profile: null, version: 3, isDefault: false, widgets: keys.map((key) => ({ key, size: "L" })) },
    });
  });
  await page.route("**/api/dashboard/catalogue", (route) =>
    route.fulfill({
      json: keys.map((key) => ({ key, area: "Time", visual: "kpi", sizes: ["L"], defaultSize: "L", settings: [] })),
    }),
  );
  await page.route("**/api/dashboard/data", (route) =>
    route.fulfill({ contentType: "application/x-ndjson", body: "" }),
  );

  await signIn(page, "ana.admin");
  await page.getByRole("button", { name: "Personalizar" }).click();
  await page.getByRole("button", { name: "Ações de test.a" }).click();
  await page.getByRole("menuitem", { name: "Remover" }).click();
  await expect(page.getByTestId("widget-test.a")).toHaveCount(0);
  await page.getByTestId("dashboard-done").click();
  await expect(page.getByTestId("dashboard-banner")).toContainText("alterada em outra aba ou dispositivo");
  await expect(page.getByTestId("widget-test.a")).toBeVisible();
  expect(layoutLoads).toBe(2);
});
