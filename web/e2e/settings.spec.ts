import { expect, test } from "@playwright/test";

import { cleanupStack, deactivateFromList } from "./cleanup";
import { accessToken, signIn } from "./sign-in";

// Each save carries the configuration version it read and a stale one is refused (ADR-0044), so the specs that save
// Tenant Settings run one after another in this file instead of in parallel workers.
test.describe.configure({ mode: "default" });

// Tenant Settings (ADR-0044) on the shared demo Tenant: the spec saves the default Billing Increment (10) only, so specs
// running in parallel keep rounding to 10 minutes.
test("a Tenant Admin saves the time entry settings, and a category gets a daily hour limit", async ({ page }) => {
  await signIn(page, "ana.admin");
  const run = String(Date.now() % 100_000_000);
  const cleanup = cleanupStack();
  try {
    await page.getByRole("link", { name: "Configurações", exact: true }).click();
    await expect(page.getByRole("heading", { name: "Configurações" })).toBeVisible();
    const increment = page.getByRole("textbox", { name: "Unidade de tempo (minutos)" });
    await expect(increment).not.toBeDisabled();

    await increment.fill("0");
    await page.getByRole("button", { name: "Salvar", exact: true }).click();
    await expect(page.getByText("Informe um número inteiro de 1 a 60.")).toBeVisible();

    await increment.fill("10");
    await page.getByRole("button", { name: "Salvar", exact: true }).click();
    await expect(page.getByRole("status")).toContainText("Configurações salvas");
    await expect(page.getByLabel("Caso de férias")).toBeVisible();

    // Categories: a Daily Hour Limit typed as h:mm.
    await page.getByRole("link", { name: "Categorias", exact: true }).click();
    await page.getByRole("button", { name: "Nova categoria" }).click();
    await page.getByRole("textbox", { name: "Sigla", exact: true }).fill(`L${run}`.slice(0, 10));
    await page.getByRole("textbox", { name: "Nome", exact: true }).fill(`Estagiário E2E ${run}`);
    await page.getByRole("textbox", { name: "Limite de horas por dia" }).fill("6");
    await page.getByRole("button", { name: "Salvar", exact: true }).click();
    await expect(page.getByText("Categoria salva.")).toBeVisible();
    cleanup.add(() => deactivateFromList(page, "/professionals/categories", `L${run}`.slice(0, 10)));
    await expect(page.getByRole("row", { name: new RegExp(`Estagiário E2E ${run}`) })).toContainText("6:00");
  } finally {
    await cleanup.run();
  }
});

// The timesheet Cut-off (ADR-0042) on the shared demo Tenant: a rolling close of 60 business days (closing only days other
// specs never record), shown on the Timesheet, then turned off again.
test("a Tenant Admin sets the timesheet cut-off and the Timesheet shows it", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.getByRole("link", { name: "Configurações", exact: true }).click();
  const section = page.locator("[data-tour='settings-cutoff']");
  await expect(section.getByRole("heading", { name: "Corte de timesheet" })).toBeVisible();

  const rolling = section.getByRole("textbox", { name: "Corte por dias úteis" });
  await rolling.fill("0");
  await section.getByRole("button", { name: "Salvar corte" }).click();
  await expect(section.getByText("Informe um número inteiro de 1 a 60, ou deixe em branco.")).toBeVisible();

  await rolling.fill("60");
  await section.getByRole("button", { name: "Salvar corte" }).click();
  await expect(section.getByRole("status")).toContainText("Corte de timesheet salvo");

  // The Administrator is exempt: the Timesheet says what is closed and that the role may still record there.
  await page.getByRole("link", { name: "Timesheet", exact: true }).click();
  const banner = page.locator("[data-tour='cutoff-banner']");
  await expect(banner).toContainText("estão fechados");
  await expect(banner).toContainText("Seu perfil pode lançar e alterar em períodos fechados.");

  await page.getByRole("link", { name: "Configurações", exact: true }).click();
  await section.getByRole("textbox", { name: "Corte por dias úteis" }).fill("");
  await section.getByRole("button", { name: "Salvar corte" }).click();
  await expect(section.getByRole("status")).toContainText("Corte de timesheet salvo");
});

// Matter numbering (ADR-0049): the format shows a live example and refuses a format that can't identify the Client. Nothing
// is saved, so the shared demo Tenant's codes never change under other specs.
test("a Tenant Admin sees the matter code format's example and why a format is refused", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.getByRole("link", { name: "Configurações", exact: true }).click();
  const section = page.getByRole("form", { name: "Numeração" });
  const format = section.getByRole("textbox", { name: "Formato do código do caso" });
  await format.fill("{client}-{number:3}");
  await expect(section.getByTestId("format-example")).toHaveText("Exemplo: 1023-007");

  await section.getByRole("combobox", { name: "Numeração dos casos" }).selectOption("client");
  await format.fill("{number}");
  await section.getByRole("button", { name: "Salvar numeração" }).click();
  await expect(
    section.getByText("O formato precisa identificar o cliente quando a numeração é por cliente.").first(),
  ).toBeVisible();
});

// Productive Time (docs/specs/prebill-review.md §3.11): the Tenant Admin shows it, and a reviewing partner sets it on Revisão por
// caso for an entry of her own Matter: rounded up, never above the worked time. The setting is turned off again at the end.
test("a reviewing partner sets an entry's productive time on Revisão por caso", async ({ page, browser }) => {
  await signIn(page, "ana.admin");
  await page.getByRole("link", { name: "Configurações", exact: true }).click();
  const show = page.getByRole("checkbox", { name: "Exibir o tempo produtivo" });
  await expect(show).not.toBeDisabled();
  await show.check();
  await page.getByRole("button", { name: "Salvar", exact: true }).click();
  await expect(page.getByRole("status")).toContainText("Configurações salvas");

  const context = await browser.newContext();
  const carla = await context.newPage();
  try {
    await signIn(carla, "carla.partner");
    const stamp = Date.now() % 100_000_000;
    const narrative = `Produtivo E2E ${stamp}`;
    const day = "2026-10-05";
    const token = await accessToken(carla);
    const { matterId } = await carla.evaluate(
      async ({ token, narrative, day }) => {
        const call = async (method: string, path: string, body?: unknown) => {
          const r = await fetch(path, {
            method,
            headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
            body: body === undefined ? undefined : JSON.stringify(body),
          });
          if (!r.ok) throw new Error(`${method} ${path}: ${r.status} ${await r.text()}`);
          return (await r.json()) as Record<string, unknown>;
        };
        // Carla is the Responsible Partner of the demo's advisory Matter (`make seed`): her own time there is hers to review.
        const me = await call("GET", "/api/professionals/me");
        const matters = await call(
          "GET",
          `/api/matters?search=${encodeURIComponent("Consultoria trabalhista contínua")}`,
        );
        const matter = (matters.items as { id: string }[])[0]!;
        const types = (await call("GET", "/api/activity-types?active=true")) as unknown as { id: string }[];
        await call("POST", "/api/time-entries", {
          professionalId: me.id,
          matterId: matter.id,
          activityTypeId: types[0]!.id,
          workedOn: day,
          minutes: 60,
          narrative,
        });
        return { matterId: matter.id };
      },
      { token, narrative, day },
    );

    await carla.goto(`/time-entries/matter-review/${matterId}?from=${day}&to=${day}&status=all`);
    const row = carla.getByRole("row").filter({ hasText: narrative });
    await expect(row).toBeVisible();
    await row.getByRole("button", { name: /Tempo produtivo de/ }).click();
    const field = carla.getByRole("textbox", { name: "Tempo produtivo" });
    // Above the time worked: said at once, and Salvar stays disabled.
    await field.fill("2:00");
    await expect(carla.getByText("o tempo produtivo não passa do tempo trabalhado")).toBeVisible();
    await expect(carla.getByRole("button", { name: "Salvar", exact: true })).toBeDisabled();
    await field.fill("0:25");
    await carla.getByRole("button", { name: "Salvar", exact: true }).click();
    await expect(carla.getByRole("status").filter({ hasText: "atualizados" })).toBeVisible();
    // Rounded up to the demo's Billing Increment (10 minutes); the worked time stays 1:00.
    await expect(row.getByRole("button", { name: /Tempo produtivo de/ })).toHaveText("0:30");
    await expect(row).toContainText("1:00");
  } finally {
    await context.close();
  }

  await page.reload();
  await expect(show).not.toBeDisabled();
  await show.uncheck();
  await page.getByRole("button", { name: "Salvar", exact: true }).click();
  await expect(page.getByRole("status")).toContainText("Configurações salvas");
});

// A page the Active Profile can't open says so, names the Permission and what to do, and offers no tour of what isn't there.
test("a User without configuration.manage sees why Configurações is closed, and its tour is disabled", async ({
  page,
}) => {
  await signIn(page, "bruno.lawyer");
  await page.goto("/settings");
  await expect(page.getByRole("heading", { level: 1, name: "Sem acesso" })).toBeVisible();
  const state = page.getByTestId("page-unavailable");
  await expect(state).toContainText("Configurar campos e telas");
  await expect(state).toContainText("troque de perfil no canto superior direito");
  await expect(page.getByText(/HTTP 40/)).toHaveCount(0);
  await page.getByRole("button", { name: "Ajuda" }).click();
  const play = page.getByTestId("help-panel").getByRole("button", { name: "Ver o tour" });
  await expect(play).toBeDisabled();
  await expect(play).toHaveAccessibleDescription(/seu perfil ativo não abre esta página/);
  await expect(page.getByTestId("guided-tour")).toHaveCount(0);
});
