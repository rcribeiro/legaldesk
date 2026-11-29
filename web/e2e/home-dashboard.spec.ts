import { expect, type Page, test } from "@playwright/test";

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

<<<<<<< HEAD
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
=======
/** The signed-in User's token, for API set-up calls made with the page's own session. */
async function call(page: Page, method: string, path: string, body?: unknown) {
  return page.evaluate(
    async ({ method, path, body }) => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const response = await fetch(path, {
        method,
        headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
        body: body === undefined ? undefined : JSON.stringify(body),
      });
      return { ok: response.ok, status: response.status };
    },
    { method, path, body },
  );
}

/** Ana must be a Professional for the time Widgets to be offered (idempotent; the time entries spec does the same). */
async function ensureAnaIsAProfessional(page: Page) {
  if ((await call(page, "GET", "/api/professionals/me")).ok) return;
  const stamp = Date.now() % 1_000_000;
  const outcome = await page.evaluate(async (stamp) => {
    const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
    const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
    const post = (path: string, body: unknown) =>
      fetch(path, {
        method: "POST",
        headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
        body: JSON.stringify(body),
      });
    const digits = Array.from({ length: 9 }, (_, i) => (stamp + i * 7) % 10);
    const dv = (d: number[]) => ((d.reduce((s, x, i) => s + x * (d.length + 1 - i), 0) * 10) % 11) % 10;
    const cpf = [...digits, dv(digits), dv([...digits, dv(digits)])].join("");
    const category = await post("/api/professional-categories", {
      code: `D${stamp}`.slice(0, 10),
      name: `Categoria D ${stamp}`,
    });
    const person = await post("/api/persons", { kind: "Individual", name: `Ana Admin Painel ${stamp}`, taxId: cpf });
    if (!category.ok || !person.ok) return "setup failed";
    const professional = await post("/api/professionals", {
      personId: ((await person.json()) as { id: string }).id,
      initials: `D${stamp}`.slice(0, 10),
      login: "ana.admin",
      period: { categoryId: ((await category.json()) as { id: string }).id, partner: false, dailyHours: 8 },
    });
    return professional.ok || professional.status === 422 ? "ok" : `professional failed: ${professional.status}`;
  }, stamp);
  expect(outcome).toBe("ok");
  // Another spec may have linked Ana meanwhile (422 duplicate login): either way she is a Professional now.
  expect((await call(page, "GET", "/api/professionals/me")).ok).toBe(true);
}

// Examples 11, 12, 16 and 21 through the screen: add, reorder by keyboard, table view, save, reload with one batch, reset.
test("Ana arranges her Home Dashboard with the keyboard and it loads in one batch", async ({ page }) => {
  page.on("dialog", (dialog) => void dialog.accept());
  await signIn(page, "ana.admin");
  await ensureAnaIsAProfessional(page);
  expect((await call(page, "DELETE", "/api/dashboard")).ok).toBe(true);
  await page.reload();

  await page.getByRole("button", { name: "Personalizar" }).click();
  await page.getByTestId("add-widgets").click();
  const catalogue = page.getByTestId("widget-catalogue");
  await catalogue.getByRole("searchbox", { name: "Buscar widgets" }).fill("METAS");
  await expect(catalogue.getByText("Nenhuma widget encontrada com esse texto.")).toBeVisible();
  await catalogue.getByRole("searchbox", { name: "Buscar widgets" }).fill("horas");
  await catalogue.getByTestId("catalogue-time.my-hours-target").getByRole("button", { name: "Adicionar" }).click();
  await catalogue.getByTestId("catalogue-time.my-hours-by-matter").getByRole("button", { name: "Adicionar" }).click();
  await expect(catalogue.getByTestId("catalogue-time.my-hours-target")).toContainText("Adicionada");
  await page.keyboard.press("Escape");

  // Keyboard reorder (WCAG 2.5.7): focus the handle, Space, ArrowUp, Space.
  const handle = page.getByRole("button", { name: "Mover Minhas horas por caso" });
  await handle.focus();
  await page.keyboard.press("Space");
  await page.keyboard.press("ArrowUp");
  await expect(page.getByTestId("dashboard-announcer")).toHaveText("Movido para a posição 1 de 2");
  await page.keyboard.press("Space");
  await page.getByTestId("dashboard-done").click();
  await expect(page.getByTestId("dashboard-banner")).toHaveText("Área de trabalho salva");

  // Example 21: a reload sends one layout request and one data batch with both keys.
  const batches: string[][] = [];
  let layouts = 0;
  page.on("request", (request) => {
    const path = new URL(request.url()).pathname;
    if (path === "/api/dashboard" && request.method() === "GET") layouts++;
    if (path === "/api/dashboard/data")
      batches.push(
        (JSON.parse(request.postData() ?? "{}") as { widgets: { key: string }[] }).widgets.map((w) => w.key),
      );
  });
  await page.reload();
  const grid = page.getByTestId("dashboard-grid");
  await expect(grid.getByRole("heading", { level: 2 })).toHaveText(["Minhas horas por caso", "Minhas horas x meta"]);
  await expect(page.getByTestId("widget-time.my-hours-target").getByTestId("progress-status")).toBeVisible();
  await expect(page.getByTestId("widget-time.my-hours-target").getByTestId("widget-as-of")).toContainText(
    "Atualizado às",
  );
  expect(layouts).toBe(1);
  expect(batches).toHaveLength(1);
  expect(batches[0]!.sort()).toEqual(["time.my-hours-by-matter", "time.my-hours-target"]);

  // Each Widget is a region with a heading; the progress has a table view.
  await expect(page.getByRole("region", { name: "Minhas horas x meta" })).toBeVisible();
  await page.getByRole("button", { name: "Ações de Minhas horas x meta" }).click();
  await page.getByRole("menuitem", { name: "Ver como tabela" }).click();
  await expect(
    page.getByRole("region", { name: "Minhas horas x meta" }).getByRole("rowheader", { name: "Meta até hoje" }),
  ).toBeVisible();

  // Example 12: back to the Profile's default.
  await page.getByRole("button", { name: "Personalizar" }).click();
  await page.getByRole("button", { name: "Restaurar padrão do perfil" }).click();
  await expect(page.getByTestId("dashboard-banner")).toHaveText("Área de trabalho padrão do perfil restaurada");
  await expect(page.getByTestId("widget-time.my-hours-target")).toHaveCount(0);
>>>>>>> c77f4a1 (Time Widgets: Hours Target, Missing Time, hours by Matter over the time Datasets)
});
