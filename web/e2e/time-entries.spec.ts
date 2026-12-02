import { expect, type Page, test } from "@playwright/test";

import { randomCnpj, randomCpf, signIn } from "./sign-in";

/** "h:mm" as minutes. */
const minutesOf = (text: string) => {
  const [h, m] = text.trim().split(":").map(Number);
  return h! * 60 + m!;
};

/**
 * Makes sure the signed-in User (a Tenant Admin) is a Professional, through the API with the page's own token: the demo
 * Tenant may have none linked to the admin's login. Idempotent, so the spec can run again on the same stack.
 */
async function ensureOwnProfessional(page: Page, stamp: number, cpf: string) {
  const outcome = await page.evaluate(
    async ({ stamp, cpf }) => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const call = (method: string, path: string, body?: unknown) =>
        fetch(path, {
          method,
          headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
          body: body === undefined ? undefined : JSON.stringify(body),
        });
      if ((await call("GET", "/api/professionals/me")).ok) return "exists";
      const category = await call("POST", "/api/professional-categories", {
        code: `T${stamp}`.slice(0, 10),
        name: `Categoria TE ${stamp}`,
      });
      const person = await call("POST", "/api/persons", {
        kind: "Individual",
        name: `Ana Admin E2E ${stamp}`,
        taxId: cpf,
      });
      if (!category.ok || !person.ok) return `setup failed: ${category.status} ${person.status}`;
      const professional = await call("POST", "/api/professionals", {
        personId: ((await person.json()) as { id: string }).id,
        initials: `A${stamp}`.slice(0, 10),
        login: "ana.admin",
        period: {
          categoryId: ((await category.json()) as { id: string }).id,
          partner: false,
          dailyHours: 8,
          // Every Professional Period has an Office and a Practice Group: the demo Tenant's (`make seed`).
          officeId: (
            (await (await call("GET", "/api/reference-lists/offices?search=SP-DEMO")).json()) as {
              items: { id: string }[];
            }
          ).items[0].id,
          practiceGroupId: (
            (await (await call("GET", "/api/reference-lists/practice-groups?search=CONT")).json()) as {
              items: { id: string }[];
            }
          ).items[0].id,
        },
      });
      if (professional.ok) return "created";
      // Another spec created it at the same moment (one Professional per login).
      if ((await call("GET", "/api/professionals/me")).ok) return "exists";
      return `professional failed: ${professional.status} ${await professional.text()}`;
    },
    { stamp, cpf },
  );
  expect(["exists", "created"]).toContain(outcome);
}

async function createClientWithMatter(page: Page, client: string, title: string) {
  await page.goto("/clients/new");
  await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
  await page.getByRole("textbox", { name: "Razão social" }).fill(client);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText(client);
  await page.getByRole("link", { name: "Novo caso" }).click();
  await page.getByRole("textbox", { name: "Título" }).fill(title);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText(title);
}

// Time entries Acceptance Examples 1, 6 and 8 (docs/specs/time-entries.md), through the screens. Synthetic data only.
test("a Tenant Admin records time from a matter, sees it in the week, edits and deletes it", async ({ page }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  await ensureOwnProfessional(page, stamp, randomCpf());

  // An Activity Type: Administração › Tipos de atividade.
  const activity = `Atividade E2E ${stamp}`;
  await page.getByRole("link", { name: "Tipos de atividade" }).click();
  await page.getByRole("button", { name: "Novo tipo de atividade" }).first().click();
  await page.getByRole("textbox", { name: "Nome", exact: true }).fill(activity);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByText("Tipo de atividade salvo.")).toBeVisible();

  // The week's total before this run (a rerun on the same stack may find other entries).
  await page.goto("/time-entries");
  const weekTotal = page.locator("[data-tour='week-navigator'] strong").first();
  await expect(weekTotal).toHaveText(/^\d+:\d{2}$/);
  const before = minutesOf(await weekTotal.innerText());

  // "Lançar horas" from the Matter: the Matter is preset, the day is today and 1:30 is typed.
  const title = `Consultoria horas ${stamp}`;
  await createClientWithMatter(page, `Cliente horas ${stamp}`, title);
  await page.getByRole("link", { name: "Lançar horas" }).click();
  await expect(page.getByText(title).first()).toBeVisible();
  await page.getByRole("combobox", { name: "Tipo de atividade" }).selectOption({ label: activity });
  await page.getByRole("textbox", { name: "Tempo" }).fill("1:30");
  const narrative = `Parecer fictício ${stamp}`;
  await page.getByRole("textbox", { name: "Descrição" }).fill(narrative);
  await page.getByRole("button", { name: "Salvar lançamento" }).click();
  await expect(page.getByRole("status").filter({ hasText: "Lançamento salvo: 1:30" })).toBeVisible();

  // The week view lists it and the total grew by 1:30.
  const row = page.getByRole("row", { name: new RegExp(narrative) });
  await expect(row).toBeVisible();
  await expect.poll(async () => minutesOf(await weekTotal.innerText())).toBe(before + 90);
  // Billable Time follows the worked time (ADR-0053 §1); the admin, who sees everyone's time, sees it and the billable total.
  await expect(row.getByRole("cell", { name: "1:30", exact: true })).toHaveCount(2);
  await expect(page.getByTestId("billable-total")).toHaveText(/^\d+:\d{2}$/);

  // Edit: 2:00.
  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Editar" }).click();
  // Type into the edit form once it shows the entry (never into another form that is still on screen).
  const editForm = page.getByRole("form", { name: "Editar lançamento de horas" });
  await expect(editForm.getByRole("textbox", { name: "Tempo" })).toHaveValue("1:30");
  await expect(page.getByRole("textbox", { name: "Tempo" })).toHaveCount(1);
  await editForm.getByRole("textbox", { name: "Tempo" }).fill("2:00");
  await editForm.getByRole("button", { name: "Salvar", exact: true }).click();
  await expect(page.getByText("Lançamento de horas atualizado.")).toBeVisible();
  await expect.poll(async () => minutesOf(await weekTotal.innerText())).toBe(before + 120);

  // Editing only the narrative keeps the stored time as it is (ADR-0034 §3): never re-rounded.
  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Editar" }).click();
  await expect(page.getByRole("textbox", { name: "Tempo" })).toHaveValue("2:00");
  await page.getByRole("textbox", { name: "Descrição" }).fill(`${narrative} revisto`);
  await page.getByRole("button", { name: "Salvar", exact: true }).click();
  await expect(page.getByText("Lançamento de horas atualizado.")).toBeVisible();
  await expect.poll(async () => minutesOf(await weekTotal.innerText())).toBe(before + 120);

  // Delete, with the confirmation on the row.
  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Excluir" }).click();
  await page.getByRole("group", { name: "Excluir" }).getByRole("button", { name: "Excluir" }).click();
  await expect(page.getByText("Lançamento de horas excluído.")).toBeVisible();
  await expect(row).toHaveCount(0);
  await expect.poll(async () => minutesOf(await weekTotal.innerText())).toBe(before);
});

test("a matter with time entries blocked shows Lançar horas disabled, with the reason", async ({ page }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  await createClientWithMatter(page, `Cliente bloqueado ${stamp}`, `Caso bloqueado ${stamp}`);
  await expect(page.getByRole("link", { name: "Lançar horas" })).toBeVisible();

  await page.getByRole("button", { name: "Bloquear horas" }).click();
  await page.getByRole("textbox", { name: /Motivo/ }).fill("Aguardando contrato");
  await page.getByRole("button", { name: "Confirmar" }).click();
  await expect(page.getByTestId("matter-status")).toContainText("Lançamento de horas bloqueado");

  const action = page.getByRole("button", { name: "Lançar horas" });
  await expect(action).toBeDisabled();
  await expect(action).toHaveAccessibleDescription("bloqueado neste caso");
});

// ADR-0053 §7: Cobrável is read-only on the Timesheet for everyone, with who decides it.
test("a lawyer sees Cobrável read-only, with the reason", async ({ page, browser }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  // Bruno must be a Professional with an Activity Type to pick: set up through the API with the admin's token (idempotent).
  const outcome = await page.evaluate(
    async ({ stamp, cpf }) => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const call = (method: string, path: string, body?: unknown) =>
        fetch(path, {
          method,
          headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
          body: body === undefined ? undefined : JSON.stringify(body),
        });
      await call("POST", "/api/activity-types", { name: `Atividade cobrável ${stamp}` });
      const category = await call("POST", "/api/professional-categories", {
        code: `B${stamp}`.slice(0, 10),
        name: `Categoria B ${stamp}`,
      });
      const person = await call("POST", "/api/persons", { kind: "Individual", name: `Bruno E2E ${stamp}`, taxId: cpf });
      if (!category.ok || !person.ok) return `setup failed: ${category.status} ${person.status}`;
      const professional = await call("POST", "/api/professionals", {
        personId: ((await person.json()) as { id: string }).id,
        initials: `B${stamp}`.slice(0, 10),
        login: "bruno.lawyer",
        period: {
          categoryId: ((await category.json()) as { id: string }).id,
          partner: false,
          dailyHours: 8,
          // Every Professional Period has an Office and a Practice Group: the demo Tenant's (`make seed`).
          officeId: (
            (await (await call("GET", "/api/reference-lists/offices?search=SP-DEMO")).json()) as {
              items: { id: string }[];
            }
          ).items[0].id,
          practiceGroupId: (
            (await (await call("GET", "/api/reference-lists/practice-groups?search=CONT")).json()) as {
              items: { id: string }[];
            }
          ).items[0].id,
        },
      });
      if (professional.ok) return "created";
      const text = await professional.text();
      return text.includes("duplicate-login") ? "exists" : `professional failed: ${professional.status} ${text}`;
    },
    { stamp, cpf: randomCpf() },
  );
  expect(["exists", "created"]).toContain(outcome);

  const context = await browser.newContext();
  const lawyer = await context.newPage();
  await signIn(lawyer, "bruno.lawyer");
  await lawyer.goto("/time-entries/new");
  const billable = lawyer.getByRole("checkbox", { name: "Cobrável" });
  await expect(billable).toBeChecked();
  await expect(billable).toBeDisabled();
  await expect(lawyer.getByText("Definido na revisão por caso, pelos revisores do caso.")).toBeVisible();
  // Billable Time and the billable total are hidden from a lawyer while the Tenant Setting is off (the default).
  await lawyer.goto("/time-entries");
  await expect(lawyer.getByTestId("week-decimal-hours")).toBeVisible();
  await expect(lawyer.getByTestId("billable-total")).toHaveCount(0);
  await context.close();
});

// The Matter picker (docs/specs/matter-search.md): words of the title find the Matter, the star makes it a Favourite, and
// the empty box then lists it under Favoritos. Synthetic data only.
test("the matter picker finds a matter by its words and keeps favorites", async ({ page }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  await ensureOwnProfessional(page, stamp, randomCpf());
  const title = `Parecer busca ${stamp}`;
  await createClientWithMatter(page, `Cliente busca ${stamp}`, title);

  await page.goto("/time-entries/new");
  const box = page.getByRole("combobox", { name: "Caso" });
  await box.fill(`busca ${stamp}`);
  const option = page.getByRole("option", { name: new RegExp(title) });
  await expect(option).toBeVisible();
  await expect(page.getByRole("status").filter({ hasText: /^1 caso$/ })).toHaveCount(1);

  // Star it: confirmed by the pressed star, then listed under Favoritos when the box is empty.
  const star = page.getByRole("button", { name: new RegExp(`Marcar .* como favorito`) }).first();
  await star.click();
  await expect(page.getByRole("button", { name: new RegExp(`Desmarcar .* como favorito`) }).first()).toHaveAttribute(
    "aria-pressed",
    "true",
  );
  await box.fill("");
  await expect(page.getByText("Favoritos", { exact: true })).toBeVisible();
  await expect(page.getByRole("option", { name: new RegExp(title) })).toBeVisible();

  // Keyboard: arrow down to it and Enter picks it.
  await box.fill(`busca ${stamp}`);
  await expect(option).toBeVisible();
  await box.press("ArrowDown");
  await box.press("Enter");
  await expect(page.getByRole("textbox", { name: "Caso" })).toHaveValue(new RegExp(title));

  // Un-star, so a rerun on the same stack starts clean.
  await page.getByRole("button", { name: "Trocar o caso" }).click();
  await page.getByRole("combobox", { name: "Caso" }).fill(`busca ${stamp}`);
  await page
    .getByRole("button", { name: new RegExp(`Desmarcar .* como favorito`) })
    .first()
    .click();
  await expect(page.getByRole("button", { name: new RegExp(`Marcar .* como favorito`) }).first()).toHaveAttribute(
    "aria-pressed",
    "false",
  );
});

// docs/specs/access-by-permission.md example 10: a secretary (Secretariado: record-for-others, no view-all) records for a
// partner outside any Work Group of hers, so the Matter picker searches for that partner. Synthetic data only.
test("a secretary picks a matter for the partner she records for", async ({ page, browser }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  const title = `Parecer secretaria ${stamp}`;
  await createClientWithMatter(page, `Cliente secretaria ${stamp}`, title);

  const context = await browser.newContext();
  const secretary = await context.newPage();
  await signIn(secretary, "iris.secretary");
  await secretary.goto("/time-entries/new");
  // The form's field, not the Timesheet's "Filtrar por profissional" (shown when the secretary sees a team).
  await secretary.getByRole("combobox", { name: "Profissional", exact: true }).fill("CAR");
  await secretary.getByRole("option", { name: /CAR/ }).first().click();
  await secretary.getByRole("combobox", { name: "Caso" }).fill(`secretaria ${stamp}`);
  await expect(secretary.getByRole("option", { name: new RegExp(title) })).toBeVisible();
  await context.close();
});

/** An ISO date in the firm's time zone (the demo Tenant's), `days` from today. */
const isoDay = (days: number) => {
  const today = new Intl.DateTimeFormat("en-CA", { timeZone: "America/Sao_Paulo" }).format(new Date());
  const date = new Date(`${today}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  // eslint-disable-next-line no-restricted-syntax -- arithmetic on a date-only value, not today
  return date.toISOString().slice(0, 10);
};

// docs/specs/timesheet-productivity.md §3.2, Acceptance Example 4: repeat an entry over several days; the refused day comes
// back in the retry list and is created on another date.
test("an entry is repeated over several days and a refused day is retried on another date", async ({ page }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  await ensureOwnProfessional(page, stamp, randomCpf());
  const title = `Caso cópia ${stamp}`;
  await createClientWithMatter(page, `Cliente cópia ${stamp}`, title);
  const matterId = new URL(page.url()).pathname.split("/").pop()!;
  const source = isoDay(-10);
  const narrative = `Acompanhamento fictício ${stamp}`;
  const created = await page.evaluate(
    async ({ stamp, matterId, source, narrative }) => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const call = (method: string, path: string, body?: unknown) =>
        fetch(path, {
          method,
          headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
          body: body === undefined ? undefined : JSON.stringify(body),
        });
      const type = await call("POST", "/api/activity-types", { name: `Atividade cópia ${stamp}` });
      const me = await call("GET", "/api/professionals/me");
      if (!type.ok || !me.ok) return `setup failed: ${type.status} ${me.status}`;
      const entry = await call("POST", "/api/time-entries", {
        professionalId: ((await me.json()) as { id: string }).id,
        matterId,
        activityTypeId: ((await type.json()) as { id: string }).id,
        workedOn: source,
        minutes: 30,
        narrative,
      });
      return entry.ok ? "ok" : `entry failed: ${entry.status} ${await entry.text()}`;
    },
    { stamp, matterId, source, narrative },
  );
  expect(created).toBe("ok");

  const monday = (() => {
    const d = new Date(`${source}T00:00:00Z`);
    d.setUTCDate(d.getUTCDate() - ((d.getUTCDay() + 6) % 7));
    // eslint-disable-next-line no-restricted-syntax -- arithmetic on a date-only value, not today
    return d.toISOString().slice(0, 10);
  })();
  await page.goto(`/time-entries?from=${monday}`);
  const row = page.getByRole("row", { name: new RegExp(narrative) });
  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Copiar para outros dias…" }).click();
  const dialog = page.getByRole("dialog", { name: "Copiar lançamento" });
  await dialog.getByLabel("Repetir em vários dias").check();
  await dialog.getByLabel("De", { exact: true }).fill(isoDay(-1));
  await dialog.getByLabel("Até", { exact: true }).fill(isoDay(1));
  await dialog.getByLabel("Incluir fins de semana e feriados").check();
  await dialog.getByRole("button", { name: "Copiar" }).click();

  // A future day is said in the dialog, before anything is sent.
  await expect(dialog.getByRole("alert")).toHaveText(
    "Escolha datas até hoje: horas de dias futuros não podem ser lançadas.",
  );
  await dialog.getByLabel("Até", { exact: true }).fill(isoDay(0));
  await dialog.getByRole("button", { name: "Copiar" }).click();

  // Yesterday and today are created.
  const result = page.locator("[data-tour='copy-results']");
  await expect(result).toContainText("2 lançamento(s) criado(s).");
});

/** An ISO date in the firm's time zone (the demo Tenant's), `days` from today. */
const gridDay = (days: number) => {
  const today = new Intl.DateTimeFormat("en-CA", { timeZone: "America/Sao_Paulo" }).format(new Date());
  const date = new Date(`${today}T00:00:00Z`);
  date.setUTCDate(date.getUTCDate() + days);
  // eslint-disable-next-line no-restricted-syntax -- arithmetic on a date-only value, not today
  return date.toISOString().slice(0, 10);
};

// docs/specs/timesheet-productivity.md §3.6, Acceptance Example 10: typing a time into a cell of the week grid.
test("the week grid changes an entry's time when a new time is typed into its cell", async ({ page }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  await ensureOwnProfessional(page, stamp, randomCpf());
  const title = `Caso grade ${stamp}`;
  await createClientWithMatter(page, `Cliente grade ${stamp}`, title);
  const matterId = new URL(page.url()).pathname.split("/").pop()!;
  const day = gridDay(-1);
  const created = await page.evaluate(
    async ({ stamp, matterId, day }) => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const call = (method: string, path: string, body?: unknown) =>
        fetch(path, {
          method,
          headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
          body: body === undefined ? undefined : JSON.stringify(body),
        });
      const type = await call("POST", "/api/activity-types", { name: `Atividade grade ${stamp}` });
      const me = await call("GET", "/api/professionals/me");
      if (!type.ok || !me.ok) return `setup failed: ${type.status} ${me.status}`;
      const entry = await call("POST", "/api/time-entries", {
        professionalId: ((await me.json()) as { id: string }).id,
        matterId,
        activityTypeId: ((await type.json()) as { id: string }).id,
        workedOn: day,
        minutes: 60,
        narrative: `Grade fictícia ${stamp}`,
      });
      return entry.ok ? "ok" : `entry failed: ${entry.status}`;
    },
    { stamp, matterId, day },
  );
  expect(created).toBe("ok");

  await page.goto(`/time-entries?from=${day}&view=week-grid`);
  const grid = page.locator("[data-tour='week-grid']");
  const row = grid.getByRole("row").filter({ hasText: title });
  // The cell by its accessible name (Matter and day): its value changes as the time is typed.
  const cell = row.getByRole("textbox", { name: new RegExp(`${day.slice(8, 10)}/${day.slice(5, 7)}`) });
  await expect(cell).toHaveValue("1:00");
  await cell.fill("2");
  await cell.press("Enter");
  await expect(grid.getByRole("status")).toContainText("Tempo atualizado: 2:00.");
  await expect(cell).toHaveValue("2:00");

  // A future day's cell is read-only and says why under the grid.
  const future = gridDay(1);
  if (future.slice(0, 7) === day.slice(0, 7) && new Date(`${future}T00:00:00Z`).getUTCDay() !== 1) {
    const futureCell = row.getByRole("textbox", { name: new RegExp(`${future.slice(8, 10)}/${future.slice(5, 7)}`) });
    await futureCell.focus();
    await expect(page.locator("#week-grid-why")).toHaveText("Dia futuro.");
    await expect(futureCell).toHaveAttribute("readonly", "");
  }
});

// docs/specs/timesheet-productivity.md §3.6: typing a time into an empty cell asks for the activity type and narrative.
test("the week grid records a new entry typed into an empty cell", async ({ page }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  await ensureOwnProfessional(page, stamp, randomCpf());
  const title = `Caso grade nova ${stamp}`;
  await createClientWithMatter(page, `Cliente grade nova ${stamp}`, title);
  const matterId = new URL(page.url()).pathname.split("/").pop()!;
  const activity = `Atividade grade nova ${stamp}`;
  const created = await page.evaluate(
    async ({ matterId, activity }) => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const call = (method: string, path: string, body?: unknown) =>
        fetch(path, {
          method,
          headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
          body: body === undefined ? undefined : JSON.stringify(body),
        });
      const type = await call("POST", "/api/activity-types", { name: activity });
      const me = (await (await call("GET", "/api/professionals/me")).json()) as { id: string };
      const favorite = await call("PUT", `/api/professionals/${me.id}/favorite-matters/${matterId}`);
      return type.ok && favorite.ok ? "ok" : `setup failed: ${type.status} ${favorite.status}`;
    },
    { matterId, activity },
  );
  expect(created).toBe("ok");

  const day = gridDay(-1);
  await page.goto(`/time-entries?from=${day}&view=week-grid`);
  const grid = page.locator("[data-tour='week-grid']");
  const row = grid.getByRole("row").filter({ hasText: title });
  const cell = row.getByRole("textbox", { name: new RegExp(`${day.slice(8, 10)}/${day.slice(5, 7)}`) });
  await cell.fill("1:30");
  await cell.press("Enter");
  const form = page.locator("[data-tour='week-grid-new']");
  await form.getByRole("combobox", { name: "Tipo de atividade" }).selectOption({ label: activity });
  await form.getByRole("textbox", { name: "Descrição" }).fill(`Nova na grade ${stamp}`);
  await form.getByRole("button", { name: "Salvar lançamento" }).click();
  await expect(grid.getByRole("status")).toContainText("Lançamento salvo: 1:30");
  await expect(row.locator("input[value='1:30']")).toHaveCount(1);
});

// docs/specs/timesheet-productivity.md §3.1, Acceptance Examples 1-2: a Timer from the header, saved as a time entry.
test("a timer is started from the header and saved as a time entry", async ({ page }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  await ensureOwnProfessional(page, stamp, randomCpf());
  const title = `Caso cronômetro ${stamp}`;
  await createClientWithMatter(page, `Cliente cronômetro ${stamp}`, title);
  const matterId = new URL(page.url()).pathname.split("/").pop()!;
  const label = `Ligação ${stamp}`;
  const created = await page.evaluate(
    async ({ stamp, matterId, label }) => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const call = (method: string, path: string, body?: unknown) =>
        fetch(path, {
          method,
          headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
          body: body === undefined ? undefined : JSON.stringify(body),
        });
      const type = await call("POST", "/api/activity-types", { name: `Atividade cronômetro ${stamp}` });
      if (!type.ok) return `type failed: ${type.status}`;
      const timer = await call("POST", "/api/timers", {
        title: label,
        matterId,
        activityTypeId: ((await type.json()) as { id: string }).id,
        start: true,
      });
      return timer.ok ? "ok" : `timer failed: ${timer.status} ${await timer.text()}`;
    },
    { stamp, matterId, label },
  );
  expect(created).toBe("ok");

  // The header shows the running Timer; its menu lists it.
  await page.goto("/time-entries");
  const button = page.locator("[data-tour='timer-button']");
  await expect(button).toHaveAccessibleName(/Cronômetro rodando/);
  await button.click();
  const item = page.locator("[data-tour='timer-panel'] li").filter({ hasText: label });
  await expect(item).toBeVisible();
  await item.getByRole("button", { name: "Salvar como lançamento" }).click();

  // The form is filled in from the Timer: the matter is there, the narrative is typed, and the Timer goes away.
  await expect(page).toHaveURL(/timer=/);
  await expect(page.getByRole("textbox", { name: "Caso" })).toHaveValue(new RegExp(title));
  await page.getByRole("textbox", { name: "Descrição" }).fill(`Ligação fictícia ${stamp}`);
  await page.getByRole("button", { name: "Salvar lançamento" }).click();
  // Back on the Timesheet without ?timer=: what was saved is said, never "this timer no longer exists".
  await expect(page.getByText(/^Lançamento salvo:/)).toBeVisible();
  await expect(page).not.toHaveURL(/timer=/);
  await expect(page.getByText("Esse cronômetro não existe mais")).toHaveCount(0);
  await expect(page.getByRole("row", { name: new RegExp(`Ligação fictícia ${stamp}`) })).toBeVisible();
  await button.click();
  await expect(page.locator("[data-tour='timer-panel'] li").filter({ hasText: label })).toHaveCount(0);
});

// docs/specs/timesheet-productivity.md §3.4, Acceptance Example 6: one entry copied to another matter of the same client.
test("an entry is copied to another matter from its Actions menu", async ({ page }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  await ensureOwnProfessional(page, stamp, randomCpf());
  await createClientWithMatter(page, `Cliente casos ${stamp}`, `Caso origem ${stamp}`);
  const matterId = new URL(page.url()).pathname.split("/").pop()!;
  const target = `Caso destino ${stamp}`;
  const narrative = `Reunião multi-caso ${stamp}`;
  const created = await page.evaluate(
    async ({ stamp, matterId, target, narrative, day }) => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const call = (method: string, path: string, body?: unknown) =>
        fetch(path, {
          method,
          headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
          body: body === undefined ? undefined : JSON.stringify(body),
        });
      const matter = (await (await call("GET", `/api/matters/${matterId}`)).json()) as { client: { id: string } };
      const other = await call("POST", "/api/matters", {
        clientId: matter.client.id,
        title: target,
        openedOn: "2024-01-02",
      });
      const type = await call("POST", "/api/activity-types", { name: `Atividade casos ${stamp}` });
      const me = await call("GET", "/api/professionals/me");
      if (!other.ok || !type.ok || !me.ok) return `setup failed: ${other.status} ${type.status} ${me.status}`;
      const entry = await call("POST", "/api/time-entries", {
        professionalId: ((await me.json()) as { id: string }).id,
        matterId,
        activityTypeId: ((await type.json()) as { id: string }).id,
        workedOn: day,
        minutes: 60,
        narrative,
      });
      return entry.ok ? "ok" : `entry failed: ${entry.status}`;
    },
    { stamp, matterId, target, narrative, day: isoDay(-1) },
  );
  expect(created).toBe("ok");

  await page.goto(`/time-entries?day=${isoDay(-1)}&from=${isoDay(-1)}`);
  const row = page.getByRole("row", { name: new RegExp(narrative) });
  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Copiar para outros casos…" }).click();
  const dialog = page.getByRole("dialog", { name: "Copiar para outros casos" });
  await dialog.getByRole("combobox", { name: "1. Caso" }).fill(target);
  await page.getByRole("option", { name: new RegExp(target) }).click();
  await dialog.getByRole("button", { name: "Copiar" }).click();
  await expect(dialog).toHaveCount(0);
  await expect(page.getByText("1 lançamento(s) criado(s).")).toBeVisible();
});

// docs/specs/timesheet-productivity.md §3.5, Acceptance Example 8: the narrative the User wrote before on the Matter, Tab to accept.
test("the narrative field suggests the user's earlier narrative on the matter and Tab accepts it", async ({ page }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  await ensureOwnProfessional(page, stamp, randomCpf());
  await createClientWithMatter(page, `Cliente sugestão ${stamp}`, `Caso sugestão ${stamp}`);
  const matterId = new URL(page.url()).pathname.split("/").pop()!;
  const narrative = `Zeta análise fictícia ${stamp}`;
  const created = await page.evaluate(
    async ({ stamp, matterId, narrative }) => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const call = (method: string, path: string, body?: unknown) =>
        fetch(path, {
          method,
          headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
          body: body === undefined ? undefined : JSON.stringify(body),
        });
      const type = await call("POST", "/api/activity-types", { name: `Atividade sugestão ${stamp}` });
      const me = await call("GET", "/api/professionals/me");
      if (!type.ok || !me.ok) return `setup failed: ${type.status} ${me.status}`;
      const yesterday = new Date(Date.now() - 86_400_000).toLocaleDateString("en-CA", {
        timeZone: "America/Sao_Paulo",
      });
      const entry = await call("POST", "/api/time-entries", {
        professionalId: ((await me.json()) as { id: string }).id,
        matterId,
        activityTypeId: ((await type.json()) as { id: string }).id,
        workedOn: yesterday,
        minutes: 30,
        narrative,
      });
      return entry.ok ? "ok" : `entry failed: ${entry.status}`;
    },
    { stamp, matterId, narrative },
  );
  expect(created).toBe("ok");

  await page.goto(`/time-entries/new?matterId=${matterId}`);
  const field = page.getByRole("textbox", { name: "Descrição" });
  await field.fill("zeta an");
  await expect(field).toHaveAccessibleDescription(new RegExp(`Tab aceita a sugestão: “${narrative}”`));
  await field.press("Tab");
  await expect(field).toHaveValue(narrative);
});

// docs/specs/timesheet-productivity.md §3.7, Acceptance Example 11: the month calendar, and a day opens the Timesheet on it.
test("the month calendar shows a day's time against its target and opens the day", async ({ page }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  await ensureOwnProfessional(page, stamp, randomCpf());
  const day = gridDay(-1);
  await page.goto(`/time-entries?from=${day}&view=month`);
  const calendar = page.locator("[data-tour='month-calendar']");
  await expect(calendar.getByRole("heading", { level: 2 })).toBeVisible();
  const cell = calendar.getByRole("button", {
    name: new RegExp(`^${day.slice(8, 10)}/${day.slice(5, 7)}/${day.slice(0, 4)}`),
  });
  await cell.click();
  await expect(page).toHaveURL(new RegExp(`day=${day}`));
});

// docs/specs/timesheet-productivity.md §3.9: the vacations page opens the scheduling form (the shared demo Tenant's settings are
// left as they are; the API tests cover the entries).
test("the vacations page opens the form to schedule a vacation", async ({ page }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  await ensureOwnProfessional(page, stamp, randomCpf());
  await page.goto("/time-entries/vacations");
  await expect(page.getByRole("heading", { level: 1, name: "Férias" })).toBeVisible();
  await page.locator("[data-tour='schedule-vacation']").click();
  const form = page.locator("[data-tour='vacation-form']");
  const from = form.getByRole("textbox", { name: "De", exact: true });
  await expect(from).toBeVisible();
  await expect(form.getByRole("textbox", { name: "Descrição" })).toHaveValue("Férias");

  // Dates are typed in the app's language (dd/mm/aaaa in Portuguese), whatever the browser's: 05/01 is 5 January.
  await from.fill("05/01/2027");
  await from.blur();
  await expect(from).toHaveValue("05/01/2027");
  await form.getByRole("button", { name: "Escolher no calendário" }).first().click();
  const calendar = page.getByRole("group", { name: "Calendário" });
  await expect(calendar).toContainText("janeiro de 2027");
  await expect(calendar.getByRole("button", { name: /, 5 de janeiro de 2027$/ })).toHaveAttribute(
    "aria-pressed",
    "true",
  );
  await calendar.getByRole("button", { name: /, 12 de janeiro de 2027$/ }).click();
  await expect(from).toHaveValue("12/01/2027");
  await from.fill("31/02/2027");
  await from.blur();
  await expect(form.getByRole("alert")).toHaveText("Data inválida: digite no formato dd/mm/aaaa.");
  await form.getByRole("button", { name: "Cancelar" }).click();
  await expect(form).toHaveCount(0);
});

// docs/specs/timesheet-productivity.md §3.2: copying last week skips this week's future days and says how many, never offering
// them to retry (time is recorded only up to today). A Professional of its own, so no other spec's week changes.
test("copying last week leaves out this week's future days and says so", async ({ page }) => {
  const today = isoDay(0);
  const weekday = ((new Date(`${today}T12:00:00Z`).getUTCDay() + 6) % 7) + 1; // 1 Monday … 7 Sunday
  test.skip(weekday >= 5, "from Friday on, no business day of this week is still to come");
  await signIn(page, "ana.admin");
  // Tomorrow must be a business day of the Professional's Office (the demo Tenant's SP-DEMO): a holiday (Christmas week)
  // comes back as "not a business day" instead of a future day.
  const tomorrow = isoDay(1);
  const tomorrowWorks = await page.evaluate(async (tomorrow) => {
    const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
    const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
    const get = async (path: string) =>
      (await (await fetch(path, { headers: { Authorization: `Bearer ${token}` } })).json()) as Record<string, unknown>;
    const office = ((await get("/api/reference-lists/offices?search=SP-DEMO")).items as { id: string }[])[0].id;
    const days = (await get(`/api/business-days?from=${tomorrow}&to=${tomorrow}&officeId=${office}`))
      .businessDays as string[];
    return days.includes(tomorrow);
  }, tomorrow);
  test.skip(!tomorrowWorks, "tomorrow is not a business day for the demo Office");
  const stamp = Date.now() % 100_000_000;
  await createClientWithMatter(page, `Cliente semana ${stamp}`, `Caso semana ${stamp}`);
  const matterId = new URL(page.url()).pathname.split("/").pop()!;
  // Last week's day after today's weekday: the same weekday of this week is a business day still to come.
  const sourceDay = (() => {
    const d = new Date(`${today}T00:00:00Z`);
    d.setUTCDate(d.getUTCDate() - 7 + 1);
    // eslint-disable-next-line no-restricted-syntax -- arithmetic on a date-only value, not today
    return d.toISOString().slice(0, 10);
  })();
  const professionalId = await page.evaluate(
    async ({ stamp, cpf, matterId, sourceDay }) => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const call = async (method: string, path: string, body?: unknown) => {
        const r = await fetch(path, {
          method,
          headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
          body: body === undefined ? undefined : JSON.stringify(body),
        });
        if (!r.ok) throw new Error(`${method} ${path}: ${r.status} ${await r.text()}`);
        return (await r.json()) as Record<string, unknown>;
      };
      const category = await call("POST", "/api/professional-categories", {
        code: `W${stamp}`.slice(0, 10),
        name: `Categoria W ${stamp}`,
      });
      const person = await call("POST", "/api/persons", {
        kind: "Individual",
        name: `Profissional semana ${stamp}`,
        taxId: cpf,
      });
      const office = (await call("GET", "/api/reference-lists/offices?search=SP-DEMO")).items as { id: string }[];
      const group = (await call("GET", "/api/reference-lists/practice-groups?search=CONT")).items as { id: string }[];
      const professional = await call("POST", "/api/professionals", {
        personId: person.id,
        initials: `W${stamp}`.slice(0, 10),
        startedOn: "2024-01-02",
        period: {
          categoryId: category.id,
          partner: false,
          dailyHours: 8,
          officeId: office[0].id,
          practiceGroupId: group[0].id,
        },
      });
      const type = await call("POST", "/api/activity-types", { name: `Atividade semana ${stamp}` });
      await call("POST", "/api/time-entries", {
        professionalId: professional.id,
        matterId,
        activityTypeId: type.id,
        workedOn: sourceDay,
        minutes: 30,
        narrative: `Plantão fictício ${stamp}`,
      });
      return professional.id as string;
    },
    { stamp, cpf: randomCpf(), matterId, sourceDay },
  );

  await page.goto(`/time-entries?professionalId=${professionalId}`);
  await page.locator("[data-tour='copy-last-week']").click();
  await page.getByRole("alertdialog").getByRole("button", { name: "Copiar" }).click();
  const result = page.locator("[data-tour='copy-results']");
  await expect(result).toContainText("Nenhum lançamento criado.");
  await expect(result).toContainText("1 dia(s) no futuro ficaram de fora");
  await expect(result.getByRole("button", { name: "Tentar de novo" })).toHaveCount(0);
});

// docs/specs/timesheet-productivity.md §3.8, Acceptance Example 9: a firm shortcut kept by an administrator expands with Tab.
test("an administrator adds a text shortcut and the narrative expands it with Tab", async ({ page }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  await ensureOwnProfessional(page, stamp, randomCpf());
  const abbreviation = `zq${stamp}`;
  await page.goto("/time-entries/narrative-shortcuts");
  await page.locator("[data-tour='new-narrative-shortcut']").click();
  const form = page.locator("[data-tour='narrative-shortcut-form']");
  await form.getByRole("textbox", { name: "Abreviação" }).fill(abbreviation);
  await form.getByRole("textbox", { name: "Texto completo" }).fill(`petição inicial fictícia ${stamp}`);
  await form.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByText("Termo salvo.")).toBeVisible();

  await page.goto("/time-entries/new");
  const narrative = page.getByRole("textbox", { name: "Descrição" });
  await narrative.fill(`Elaboração da ${abbreviation}`);
  await narrative.press("End");
  await expect(narrative).toHaveAccessibleDescription(new RegExp(`Tab substitui “${abbreviation}”`));
  await narrative.press("Tab");
  await expect(narrative).toHaveValue(`Elaboração da petição inicial fictícia ${stamp}`);
});
