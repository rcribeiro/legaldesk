import { expect, type Page, test } from "@playwright/test";

import { randomCnpj, randomCpf, signIn } from "./sign-in";

/**
 * A past day, so the approved entry this spec leaves (approved entries can't be deleted) never changes the current week other
 * specs total. The demo Tenant has no Cut-off, so the day stays open.
 */
const DAY = "2025-06-02";

/**
 * Calls the API with the page's own token (the demo Tenant's data is set up this way, so the spec runs again on the same stack).
 * Returns the JSON of each response, or throws with the status.
 */
async function setUp(page: Page, stamp: number, cpf: string, cnpj: string) {
  return page.evaluate(
    async ({ stamp, cpf, cnpj, DAY }) => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const call = async (method: string, path: string, body?: unknown) => {
        const r = await fetch(path, {
          method,
          headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
          body: body === undefined ? undefined : JSON.stringify(body),
        });
        if (!r.ok) throw new Error(`${method} ${path}: ${r.status} ${await r.text()}`);
        return r.status === 204 ? null : ((await r.json()) as Record<string, unknown>);
      };
      // The admin's own Professional (the Administrator approves anyone's time, own included).
      let me = await fetch("/api/professionals/me", { headers: { Authorization: `Bearer ${token}` } });
      if (!me.ok) {
        const category = await call("POST", "/api/professional-categories", {
          code: `R${stamp}`.slice(0, 10),
          name: `Categoria RV ${stamp}`,
        });
        const person = await call("POST", "/api/persons", {
          kind: "Individual",
          name: `Ana Admin RV ${stamp}`,
          taxId: cpf,
        });
        // Another spec may create it at the same moment (one Professional per login): then use theirs.
        await fetch("/api/professionals", {
          method: "POST",
          headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
          body: JSON.stringify({
            personId: person!.id,
            initials: `R${stamp}`.slice(0, 10),
            login: "ana.admin",
            period: { categoryId: category!.id, partner: false, dailyHours: 8 },
          }),
        });
        me = await fetch("/api/professionals/me", { headers: { Authorization: `Bearer ${token}` } });
      }
      const professional = (await me.json()) as { id: string };
      const activity = await call("POST", "/api/activity-types", { name: `Atividade RV ${stamp}` });
      const client = await call("POST", "/api/clients", {
        person: {
          kind: "Company",
          name: `Cliente RV ${stamp}`,
          taxId: cnpj,
          addresses: [{ street: "Rua Exemplo", municipalityCode: "3550308", main: true }],
        },
      });
      const matter = await call("POST", "/api/matters", {
        clientId: client!.id,
        title: `Caso RV ${stamp}`,
        openedOn: "2024-01-02",
      });
      await call("POST", "/api/time-entries", {
        professionalId: professional.id,
        matterId: matter!.id,
        activityTypeId: activity!.id,
        workedOn: DAY,
        minutes: 30,
        narrative: `Revisão E2E ${stamp}`,
      });
    },
    { stamp, cpf, cnpj, DAY },
  );
}

// Time Approval (docs/specs/timesheet-policies.md, "Time Approval"): a Rejection Reason, then reject, undo and approve on
// Tempo › Revisão de horas, and the Timesheet's approval badge. Who approves whom is covered by TimeApprovalApiTests.
test("an Administrator rejects with a reason, undoes and approves time on Revisão de horas", async ({ page }) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now() % 100_000_000;
  await setUp(page, stamp, randomCpf(), randomCnpj());

  // Administração › Motivos de recusa.
  const reason = `Motivo E2E ${stamp}`;
  await page.getByRole("link", { name: "Motivos de recusa" }).click();
  await expect(page.getByRole("heading", { name: "Motivos de recusa", level: 1 })).toBeVisible();
  await page.getByRole("button", { name: "Novo motivo" }).first().click();
  await page.getByRole("textbox", { name: "Motivo" }).fill(reason);
  await page.getByRole("button", { name: "Salvar" }).click();
  await expect(page.getByText("Motivo salvo.")).toBeVisible();

  // Tempo › Revisão de horas: the entry is pending.
  await page.getByRole("link", { name: "Revisão de horas" }).click();
  await expect(page.getByRole("heading", { name: "Revisão de horas", level: 1 })).toBeVisible();
  await page.goto("/time-entries/review?from=2025-06-01&to=2025-06-30");
  const row = page.getByRole("row").filter({ hasText: `Revisão E2E ${stamp}` });
  await expect(row).toBeVisible();

  // Reject it with the reason (the DS dialog, never the browser's prompt).
  await row.getByRole("checkbox").check();
  await page.locator("[data-tour='review-bulk']").getByRole("button", { name: "Recusar" }).click();
  const dialog = page.getByRole("dialog");
  await dialog.getByRole("button", { name: "Recusar" }).click();
  await expect(dialog.getByText("Escolha pelo menos um motivo.")).toBeVisible();
  await dialog.getByRole("checkbox", { name: reason }).check();
  await dialog.getByRole("button", { name: "Recusar" }).click();
  await expect(page.getByText("1 lançamento(s) recusado(s). O profissional foi avisado.")).toBeVisible();

  // Recusados: undo, with the confirmation dialog.
  await page.getByRole("tab", { name: /Recusados/ }).click();
  await expect(row).toContainText(reason);
  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Desfazer" }).click();
  await page.getByRole("alertdialog").getByRole("button", { name: "Desfazer" }).click();
  await expect(page.getByText("Revisão desfeita: o lançamento está pendente.")).toBeVisible();

  // Pendentes: approve.
  await page.getByRole("tab", { name: /Pendentes/ }).click();
  await row.getByRole("checkbox").check();
  await page.locator("[data-tour='review-bulk']").getByRole("button", { name: "Aprovar" }).click();
  await expect(page.getByText("1 lançamento(s) aprovado(s).")).toBeVisible();

  // The Timesheet shows it approved, and editing says why it can't.
  await page.goto(`/time-entries?from=${DAY}`);
  const entry = page.getByRole("row").filter({ hasText: `Revisão E2E ${stamp}` });
  await expect(entry.getByText("Aprovado")).toBeVisible();
  await entry.getByRole("button", { name: "Ações" }).click();
  await expect(page.getByRole("menuitem", { name: /Editar.*aprovado/ })).toBeDisabled();
});
