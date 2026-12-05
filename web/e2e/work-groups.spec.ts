import { expect, type Page, test } from "@playwright/test";

import {
  cleanupStack,
  deactivateFromList,
  deactivateProfessional,
  deactivateWorkGroup,
  deactivateWorkGroupByName,
} from "./cleanup";
import { randomCpf, signIn } from "./sign-in";

/** Two new Professionals through the API with the page's own token (a Tenant Admin): their initials. */
async function createProfessionals(
  page: Page,
  stamp: number,
  cleanup: ReturnType<typeof cleanupStack>,
): Promise<string[]> {
  const cpfs = [randomCpf(), randomCpf()];
  const result = await page.evaluate(
    async ({ stamp, cpfs }) => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const call = (method: string, path: string, body?: unknown) =>
        fetch(path, {
          method,
          headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
          body: body === undefined ? undefined : JSON.stringify(body),
        });
      const category = await call("POST", "/api/professional-categories", {
        code: `G${stamp}`.slice(0, 10),
        name: `Categoria WG ${stamp}`,
      });
      if (!category.ok) return null;
      const categoryId = ((await category.json()) as { id: string }).id;
      const initials: string[] = [];
      for (const [i, cpf] of cpfs.entries()) {
        const person = await call("POST", "/api/persons", {
          kind: "Individual",
          name: `Pessoa WG ${i} ${stamp}`,
          taxId: cpf,
        });
        if (!person.ok) return null;
        const code = `${i === 0 ? "L" : "M"}${stamp}`.slice(0, 10);
        const professional = await call("POST", "/api/professionals", {
          personId: ((await person.json()) as { id: string }).id,
          initials: code,
          period: {
            categoryId,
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
        if (!professional.ok) return null;
        initials.push(code);
      }
      return initials;
    },
    { stamp, cpfs },
  );
  expect(result).not.toBeNull();
  // The Category first, so it is deactivated after its Professionals.
  cleanup.add(() => deactivateFromList(page, "/professionals/categories", `G${stamp}`.slice(0, 10)));
  for (const [i, initials] of result!.entries()) {
    cleanup.add(() => deactivateProfessional(page, initials, `Pessoa WG ${i} ${stamp}`));
  }
  return result!;
}

// Work Groups (ADR-0043; docs/specs/work-groups.md): create one with a leader and a member, see it on the list and in its
// history, then deactivate it after confirming. Synthetic data only.
test("a Tenant Admin creates a work group, changes its members and deactivates it", async ({ page }) => {
  await signIn(page, "ana.admin");
  const cleanup = cleanupStack();
  try {
    const stamp = Date.now() % 100_000_000;
    const [leader, member] = await createProfessionals(page, stamp, cleanup);
    const name = `Grupo E2E ${stamp}`;

    await page.getByRole("link", { name: "Grupos de trabalho", exact: true }).click();
    await expect(page.getByRole("heading", { name: "Grupos de trabalho" })).toBeVisible();
    await page.getByRole("link", { name: "Novo grupo" }).first().click();

    await page.getByRole("textbox", { name: "Nome", exact: true }).fill(name);
    const picker = page.getByRole("combobox", { name: "Adicionar profissional" });
    await picker.fill(leader!);
    await page.getByRole("option", { name: new RegExp(leader!) }).click();
    await picker.fill(member!);
    await page.getByRole("option", { name: new RegExp(member!) }).click();
    await page.getByRole("combobox", { name: new RegExp(`Função: ${leader}`) }).selectOption("Leader");
    // The member joined on a past day (ADR-0043 amendment: a first day may be in the past, never after today).
    await page.getByLabel(new RegExp(`Desde: ${member}`)).fill("2026-01-05");
    await page.getByRole("button", { name: "Salvar" }).click();
    // More than three months back: the DS confirmation says what the Leaders get.
    await page.getByTestId("confirm-dialog").getByRole("button", { name: "Salvar com essas datas" }).click();
    await expect(page.getByText(`Grupo ${name} salvo.`)).toBeVisible();
    cleanup.add(() => deactivateWorkGroupByName(page, name));

    await page.getByRole("searchbox", { name: "Buscar por nome" }).fill(name);
    await page.getByRole("searchbox", { name: "Buscar por nome" }).press("Enter");
    const row = page.getByRole("row", { name: new RegExp(name) });
    await expect(row).toContainText("Timesheet (horas)");
    await expect(row).toContainText("1");
    await row.getByRole("link", { name }).click();
    await expect(page.getByRole("heading", { name, level: 1 })).toBeVisible();
    await expect(page.getByRole("region", { name: "Histórico" })).toContainText(`+${leader} (Responsável)`);
    await expect(page.getByRole("region", { name: "Histórico" })).toContainText(
      `+${member} (Integrante) desde 05/01/2026`,
    );

    // Removing the member and deactivating each ask first.
    await page.getByRole("button", { name: new RegExp(`Remover ${member}`) }).click();
    await page.getByRole("checkbox", { name: "Ativo" }).uncheck();
    await page.getByRole("button", { name: "Salvar" }).click();
    await page.getByTestId("confirm-dialog").getByRole("button", { name: "Salvar e remover" }).click();
    await page.getByTestId("confirm-dialog").getByRole("button", { name: "Salvar e inativar" }).click();
    await expect(page.getByText(`Grupo ${name} salvo.`)).toBeVisible();
    await page.getByRole("tab", { name: /Inativos/ }).click();
    await page.getByRole("searchbox", { name: "Buscar por nome" }).fill(name);
    await page.getByRole("searchbox", { name: "Buscar por nome" }).press("Enter");
    await expect(page.getByRole("row", { name: new RegExp(name) })).toContainText("Inativo");
    // The ended membership stays listed, with its period.
    await row.getByRole("link", { name }).click();
    await expect(page.getByRole("region", { name: "Participações encerradas" })).toContainText(member!);
  } finally {
    await cleanup.run();
  }
});

// docs/specs/work-groups.md examples 1 and 5 through the Timesheet: Bruno leads a time-entries group, so "Minha equipe" shows.
// Leading is scope, the Profile authority (ADR-0043 amendment 2026-12-01; docs/specs/access-by-permission.md example 11): with
// Advogado he sees his team but neither records for it nor approves, and the group's screen says so. Synthetic data only.
test("an Advogado who leads a work group sees the team's time but doesn't act on it", async ({ page, browser }) => {
  await signIn(page, "ana.admin");
  const cleanup = cleanupStack();
  try {
    const stamp = Date.now() % 100_000_000;
    const [, member] = await createProfessionals(page, stamp, cleanup);
    const outcome = await page.evaluate(
      async ({ stamp, cpf, member }) => {
        const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
        const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
        const call = (method: string, path: string, body?: unknown) =>
          fetch(path, {
            method,
            headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
            body: body === undefined ? undefined : JSON.stringify(body),
          });
        type Page = { items: { id: string; initials: string; login: string | null }[] };
        const find = async (search: string) =>
          ((await (await call("GET", `/api/professionals?search=${search}&pageSize=50`)).json()) as Page).items;
        // Bruno must be a Professional (idempotent, as in time-entries.spec.ts).
        let bruno = (await find("bruno.lawyer")).find((p) => p.login === "bruno.lawyer");
        if (!bruno) {
          const category = await call("POST", "/api/professional-categories", {
            code: `W${stamp}`.slice(0, 10),
            name: `WG ${stamp}`,
          });
          const person = await call("POST", "/api/persons", {
            kind: "Individual",
            name: `Bruno WG ${stamp}`,
            taxId: cpf,
          });
          const created = await call("POST", "/api/professionals", {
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
          if (!created.ok) return `professional failed: ${created.status}`;
          bruno = (await created.json()) as { id: string; initials: string; login: string };
        }
        const memberId = (await find(member)).find((p) => p.initials === member)?.id;
        await call("POST", "/api/activity-types", { name: `Atividade WG E2E ${stamp}` });
        const group = await call("POST", "/api/work-groups", {
          name: `Equipe E2E ${stamp}`,
          purposes: ["TimeEntries"],
          leadersOverMembers: ["Record", "Change"],
          members: [
            { professionalId: bruno.id, role: "Leader" },
            { professionalId: memberId, role: "Member" },
          ],
        });
        return group.ok
          ? `ok:${((await group.json()) as { id: string }).id}`
          : `group failed: ${group.status} ${await group.text()}`;
      },
      { stamp, cpf: randomCpf(), member: member! },
    );
    expect(outcome).toMatch(/^ok:/);
    cleanup.add(() => deactivateWorkGroup(page, `/work-groups/${outcome.slice(3)}`));
    await page.goto(`/work-groups/${outcome.slice(3)}`);
    await expect(page.getByRole("note").filter({ hasText: "não podem aprovar" })).toBeVisible();

    const context = await browser.newContext();
    const lawyer = await context.newPage();
    await signIn(lawyer, "bruno.lawyer");
    await lawyer.goto("/time-entries");
    await lawyer.getByRole("button", { name: "Minha equipe" }).click();
    await expect(lawyer.getByRole("button", { name: "Minha equipe" })).toHaveCount(0);
    await expect(lawyer.getByText("Minha equipe").first()).toBeVisible();

    await lawyer.getByRole("button", { name: "Lançar horas" }).first().click();
    const form = lawyer.locator("#quick-add-panel");
    // Without "Lançar e alterar as horas da equipe" the form records only his own time.
    await expect(form.getByRole("button", { name: "Trocar o profissional" })).toHaveCount(0);
    // Nor is Revisão de horas in his menu (no approve or reject on Advogado).
    await expect(lawyer.getByRole("link", { name: "Revisão de horas" })).toHaveCount(0);
    await context.close();
  } finally {
    await cleanup.run();
  }
});
