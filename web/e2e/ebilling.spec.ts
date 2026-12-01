import { expect, type Page, test } from "@playwright/test";

import { randomCnpj, randomCpf, signIn } from "./sign-in";

/** Calls the API with the page's own token (setup the screens of this spec don't cover). */
async function apiCall(page: Page, method: string, path: string, body?: unknown) {
  return page.evaluate(
    async ({ method, path, body }) => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const response = await fetch(path, {
        method,
        headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
        body: body === undefined ? undefined : JSON.stringify(body),
      });
      return {
        status: response.status,
        json: (await response.json().catch(() => null)) as Record<string, unknown> | null,
      };
    },
    { method, path, body },
  );
}

/**
 * A Professional of this run (no sign-in) and an Activity Type of this run. The time is recorded for that Professional, never
 * for the admin, so other specs' totals of the admin's week are not touched.
 */
async function setUp(page: Page, stamp: number) {
  const category = await apiCall(page, "POST", "/api/professional-categories", {
    code: `E${stamp}`.slice(0, 10),
    name: `Categoria EB ${stamp}`,
  });
  const person = await apiCall(page, "POST", "/api/persons", {
    kind: "Individual",
    name: `Bruna Fictícia EB ${stamp}`,
    taxId: randomCpf(),
  });
  const initials = `EB${stamp}`.slice(0, 10);
  // Every Professional Period has an Office and a Practice Group: the demo Tenant's (`make seed`).
  const offices = await apiCall(page, "GET", "/api/reference-lists/offices?search=SP-DEMO");
  const groups = await apiCall(page, "GET", "/api/reference-lists/practice-groups?search=CONT");
  const firstId = (r: { json: Record<string, unknown> | null }) => (r.json!.items as { id: string }[])[0].id;
  const professional = await apiCall(page, "POST", "/api/professionals", {
    personId: person.json!.id,
    initials,
    period: {
      categoryId: category.json!.id,
      partner: false,
      dailyHours: 8,
      officeId: firstId(offices),
      practiceGroupId: firstId(groups),
    },
  });
  expect(professional.status).toBe(201);
  const activity = `Pesquisa EB ${stamp}`;
  expect((await apiCall(page, "POST", "/api/activity-types", { name: activity })).status).toBe(201);
  return { activity, initials, professionalId: professional.json!.id as string };
}

// E-billing codes on time entries (docs/specs/ebilling.md, Acceptance Examples 1–2), through the screens. Synthetic data only.
test("an official code set is activated, a client uses e-billing and time on its matter needs codes", async ({
  page,
}) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  const { activity, initials, professionalId } = await setUp(page, stamp);

  // Administração › Códigos de e-billing: activate the UTBMS litigation set (another copy on a rerun).
  await page.getByRole("link", { name: "Códigos de e-billing" }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Códigos de e-billing" })).toBeVisible();
  const litigation = page.getByRole("article").filter({ hasText: "UTBMS Litigation" });
  await expect(litigation).toContainText("This is the intellectual property of the American Bar Association.");
  await litigation.getByRole("button", { name: /^Ativar/ }).click();
  const activated = page.getByRole("status").filter({ hasText: "ativado com 45 códigos" });
  await expect(activated).toBeVisible();
  const key = /Conjunto (\S+) ativado/.exec(await activated.innerText())![1]!;
  await expect(page.getByTestId("code-set-panel")).toContainText("Fact Investigation/Development");

  // The client: E-billing on, with that set and LEDES 1998B; then its matter.
  const client = `Cliente EB ${stamp}`;
  await page.goto("/clients/new");
  await page.getByRole("textbox", { name: "CNPJ/CPF", exact: true }).fill(randomCnpj());
  await page.getByRole("textbox", { name: "Razão social" }).fill(client);
  await page.getByRole("button", { name: "Salvar" }).first().click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText(client);
  await page.getByRole("button", { name: "Alterar e-billing" }).click();
  const section = page.getByRole("form", { name: "E-billing" });
  await section.getByRole("checkbox", { name: "Utiliza e-billing" }).check();
  await section
    .getByRole("combobox", { name: "Conjunto de códigos" })
    .selectOption({ label: `${key} · UTBMS Litigation (ABA 1997) + ABA Activity (1997)` });
  await section.getByRole("combobox", { name: "Formato LEDES" }).selectOption({ label: "LEDES 1998B" });
  await section.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByText("E-billing do cliente salvo.")).toBeVisible();

  const title = `Contencioso EB ${stamp}`;
  await page.getByRole("link", { name: "Novo caso" }).click();
  await page.getByRole("textbox", { name: "Título" }).fill(title);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toContainText(title);

  // Lançar horas: the E-billing section shows; saving without codes is refused.
  await page.getByRole("link", { name: "Lançar horas" }).click();
  const codes = page.getByTestId("ebilling-fields");
  await expect(codes).toContainText(key);
  const form = page.getByRole("form", { name: "Lançar horas" });
  const change = form.getByRole("button", { name: "Trocar o profissional" });
  if (await change.isVisible()) await change.click();
  await form.getByRole("combobox", { name: "Profissional", exact: true }).fill(initials);
  await page.getByRole("option", { name: new RegExp(initials) }).click();
  await page.getByRole("combobox", { name: "Tipo de atividade" }).selectOption({ label: activity });
  await page.getByRole("textbox", { name: "Tempo" }).fill("1:30");
  const narrative = `Pesquisa de jurisprudência ${stamp}`;
  await page.getByRole("textbox", { name: "Descrição" }).fill(narrative);
  await page.getByRole("button", { name: "Salvar lançamento" }).click();
  await expect(page.getByText("O e-billing deste cliente exige este código.").first()).toBeVisible();

  // Pick the task by name with the keyboard; its phase fills in. Then the activity by code.
  const task = codes.getByRole("combobox", { name: "Tarefa (e-billing)" });
  await task.fill("fact invest");
  await expect(page.getByRole("option", { name: /L110/ })).toBeVisible();
  await task.press("Enter");
  await expect(codes.getByRole("textbox", { name: "Tarefa (e-billing)" })).toHaveValue(/L110/);
  await expect(codes.getByRole("textbox", { name: "Fase (e-billing)" })).toHaveValue(/L100/);
  const activityCode = codes.getByRole("combobox", { name: "Atividade (e-billing)" });
  await activityCode.fill("A102");
  await expect(page.getByRole("option", { name: /A102/ })).toBeVisible();
  await activityCode.press("Enter");
  await page.getByRole("button", { name: "Salvar lançamento" }).click();
  await expect(page.getByRole("status").filter({ hasText: "Lançamento salvo: 1:30" })).toBeVisible();

  // The Timesheet shows the codes copied onto the entry.
  await page.goto(`/time-entries?professionalId=${professionalId}`);
  await expect(page.getByRole("row", { name: new RegExp(narrative) })).toContainText("L110 · A102");
});
