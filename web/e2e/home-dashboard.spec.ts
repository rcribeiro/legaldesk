import { expect, type Page, test } from "@playwright/test";

import { randomCpf, signIn } from "./sign-in";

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

  // The demo Tenant never applies a Workflow Template in e2e, so Início would show its first-use banner above the grid and push one
  // more row of Widgets below the fold; this test measures the batching of a fixed grid, so the Tenant answers as if one was applied.
  await page.route("**/api/workflow-templates", (route) =>
    route.fulfill({ json: { templates: [], applied: { key: "centralized-billing" } } }),
  );
  const first = page.waitForRequest("**/api/dashboard/data");
  await signIn(page, "ana.admin");
  await first;
  await expect(page.getByTestId(`widget-${keys[0]}`).getByTestId("kpi-value")).toBeVisible();
  expect(batches).toHaveLength(1);
  expect(batches[0]!.length).toBeLessThan(24);

  // Scroll to the end: the rest arrive in a few batches, each Widget once. The wheel scrolls what is under the pointer, so
  // the pointer goes over the grid first (after sign-in it may rest on the header or the menu, which don't scroll the page).
  await page.getByTestId(`widget-${keys[0]}`).hover();
  for (let i = 0; i < 20 && batches.flat().length < 24; i++) {
    await page.mouse.wheel(0, 1500);
    await page.waitForTimeout(300);
  }
  await page.getByTestId(`widget-${keys[23]}`).scrollIntoViewIfNeeded();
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
  await ensureProfessional(page, "ana.admin");
  // Another spec may have linked Ana meanwhile (422 duplicate login): either way she is a Professional now.
  expect((await call(page, "GET", "/api/professionals/me")).ok).toBe(true);
}

/**
 * Links a sign-in to a new synthetic Professional, signed in as Ana; a 422 on the Professional means it is linked already.
 * Every call uses its own random CPF and codes, so parallel tests and earlier runs never collide (a CPF made from the clock
 * repeated every ten milliseconds and failed as a duplicate tax ID).
 */
async function ensureProfessional(page: Page, login: "ana.admin" | "bruno.lawyer") {
  const unique = `${login === "ana.admin" ? "D" : "B"}${Math.random().toString(36).slice(2, 11).toUpperCase()}`.slice(
    0,
    10,
  );
  const outcome = await page.evaluate(
    async ({ unique, login, cpf }) => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const post = (path: string, body: unknown) =>
        fetch(path, {
          method: "POST",
          headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
          body: JSON.stringify(body),
        });
      const category = await post("/api/professional-categories", { code: unique, name: `Categoria ${unique}` });
      if (!category.ok) return `category failed: ${category.status} ${await category.text()}`;
      const person = await post("/api/persons", { kind: "Individual", name: `Painel ${login} ${unique}`, taxId: cpf });
      if (!person.ok) return `person failed: ${person.status} ${await person.text()}`;
      const professional = await post("/api/professionals", {
        personId: ((await person.json()) as { id: string }).id,
        initials: unique,
        login,
        period: {
          categoryId: ((await category.json()) as { id: string }).id,
          partner: false,
          dailyHours: 8,
          // Every Professional Period has an Office and a Practice Group: the demo Tenant's (`make seed`).
          officeId: (
            (await (
              await fetch("/api/reference-lists/offices?search=SP-DEMO", {
                headers: { Authorization: `Bearer ${token}` },
              })
            ).json()) as { items: { id: string }[] }
          ).items[0].id,
          practiceGroupId: (
            (await (
              await fetch("/api/reference-lists/practice-groups?search=CONT", {
                headers: { Authorization: `Bearer ${token}` },
              })
            ).json()) as { items: { id: string }[] }
          ).items[0].id,
        },
      });
      return professional.ok || professional.status === 422 ? "ok" : `professional failed: ${professional.status}`;
    },
    { unique, login, cpf: randomCpf() },
  );
  expect(outcome).toBe("ok");
}

// Examples 11, 12, 16 and 21 through the screen: add, reorder by keyboard, table view, save, reload with one batch, reset.
test("Ana arranges her Home Dashboard with the keyboard and it loads in one batch", async ({ page }) => {
  await signIn(page, "ana.admin");
  await ensureAnaIsAProfessional(page);
  // Start from an empty stored arrangement (Administrador's default has the admin Widgets).
  expect((await call(page, "DELETE", "/api/dashboard")).ok).toBe(true);
  expect((await call(page, "PUT", "/api/dashboard", { version: 0, widgets: [] })).ok).toBe(true);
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
  await page.getByRole("alertdialog").getByRole("button", { name: "Restaurar padrão" }).click();
  // Administrador's default: the migration status and the data issues (spec §5).
  await expect(page.getByTestId("dashboard-banner")).toContainText("Área de trabalho padrão do perfil restaurada");
  await expect(page.getByTestId("widget-time.my-hours-target")).toHaveCount(0);
  await expect(grid.getByRole("heading", { level: 2 })).toHaveText(["Situação da migração", "Pendências de cadastro"]);
  // Each shows its data or says what would appear; the old Data Issues card is gone.
  for (const key of ["admin.migration-status", "admin.data-issues"]) {
    const widget = page.getByTestId(`widget-${key}`);
    await expect(
      widget.getByTestId("widget-list").or(widget.getByTestId("kpi-value")).or(widget.getByTestId("widget-empty")),
    ).toBeVisible();
  }
  await expect(page.getByTestId("home-data-issues")).toHaveCount(0);
});

// "Horas não faturadas" links to the Timesheet over every date with its filters (spec §4): the list shows that view.
test("the unbilled time link opens the Timesheet over every date with the Widget's filters", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.goto(
    "/time-entries?range=all&professionalId=all&f=billable:eq:true&f=billingStatus:in:Unbilled&f=onPreBill:eq:false",
  );
  await expect(page.getByRole("heading", { name: "Todo o período" })).toBeVisible();
  await expect(page.getByRole("group", { name: "Dias da semana" })).toHaveCount(0);
  await expect(page.getByText("Em pré-fatura", { exact: false }).first()).toBeVisible();
  await page.getByRole("button", { name: "Esta semana" }).click();
  await expect(page.getByRole("heading", { name: "Todo o período" })).toHaveCount(0);
});

// Example 12 for a Profile with a default (PO feedback 2026-11-30): add Widgets, save, reset, reload: Advogado's default.
test("Bruno adds Widgets, saves, and restores the Advogado default, which stays after a reload", async ({ page }) => {
  await signIn(page, "ana.admin");
  await ensureProfessional(page, "bruno.lawyer");
  await page.context().clearCookies();
  await page.evaluate(() => sessionStorage.clear());
  await signIn(page, "bruno.lawyer");
  expect((await call(page, "GET", "/api/professionals/me")).ok).toBe(true);
  // Start from a stored arrangement with one Widget.
  expect((await call(page, "DELETE", "/api/dashboard")).ok).toBe(true);
  expect(
    (await call(page, "PUT", "/api/dashboard", { version: 0, widgets: [{ key: "time.my-hours-target", size: "S" }] }))
      .ok,
  ).toBe(true);
  await page.reload();
  const headings = page.getByTestId("dashboard-grid").getByRole("heading", { level: 2 });
  await expect(headings).toHaveText(["Minhas horas x meta"]);

  await page.getByRole("button", { name: "Personalizar" }).click();
  await page.getByTestId("add-widgets").click();
  const catalogue = page.getByTestId("widget-catalogue");
  await catalogue.getByTestId("catalogue-time.my-hours-by-matter").getByRole("button", { name: "Adicionar" }).click();
  await catalogue.getByTestId("catalogue-time.missing-time").getByRole("button", { name: "Adicionar" }).click();
  await page.keyboard.press("Escape");
  await page.getByTestId("dashboard-done").click();
  await expect(page.getByTestId("dashboard-banner")).toHaveText("Área de trabalho salva");
  const saved = ["Minhas horas x meta", "Minhas horas por caso", "Timesheets atrasados"];
  await expect(headings).toHaveText(saved);

  // Esc on the confirmation cancels: still editing, nothing changed.
  await page.getByRole("button", { name: "Personalizar" }).click();
  const reset = page.getByTestId("dashboard-reset");
  await reset.click();
  const confirm = page.getByRole("alertdialog", { name: "Voltar à área de trabalho padrão do perfil Advogado?" });
  await expect(confirm).toContainText("A sua organização atual será descartada.");
  await page.keyboard.press("Escape");
  await expect(confirm).toBeHidden();
  await expect(reset).toBeFocused();
  await expect(page.getByTestId("dashboard-edit-bar")).toBeVisible();
  await expect(headings).toHaveText(saved);

  await reset.click();
  await confirm.getByRole("button", { name: "Restaurar padrão" }).click();
  await expect(page.getByTestId("dashboard-banner")).toHaveText("Área de trabalho padrão do perfil restaurada");
  await expect(page.getByTestId("dashboard-edit-bar")).toBeHidden();
  const advogadoDefault = ["Minhas horas x meta", "Timesheets atrasados", "Minhas horas por caso"];
  await expect(headings).toHaveText(advogadoDefault);

  await page.reload();
  await expect(headings).toHaveText(advogadoDefault);
});
