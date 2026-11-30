import { expect, type Page, test } from "@playwright/test";

import { randomCnpj, signIn } from "./sign-in";

/** A valid CPF that no other run used (11 digits with check digits). */
function randomCpf(): string {
  const base = Array.from({ length: 9 }, () => Math.floor(Math.random() * 10));
  if (base.every((d) => d === base[0])) base[0] = (base[0]! + 1) % 10;
  const digit = (digits: number[]) => {
    const sum = digits.reduce((s, d, i) => s + d * (digits.length + 1 - i), 0);
    const rest = (sum * 10) % 11;
    return rest === 10 ? 0 : rest;
  };
  const d1 = digit(base);
  return [...base, d1, digit([...base, d1])].join("");
}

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
        period: { categoryId: ((await category.json()) as { id: string }).id, partner: false, dailyHours: 8 },
      });
      return professional.ok ? "created" : `professional failed: ${professional.status} ${await professional.text()}`;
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

// ADR-0036 §8 amendment: without time-entries.set-billable (the lawyer's default Profile), Cobrável is read-only with the reason.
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
        period: { categoryId: ((await category.json()) as { id: string }).id, partner: false, dailyHours: 8 },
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
  await expect(
    lawyer.getByText("Só perfis com a permissão Definir se as horas são cobráveis alteram este campo."),
  ).toBeVisible();
  await context.close();
});
