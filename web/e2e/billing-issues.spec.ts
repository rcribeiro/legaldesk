import { expect, type Page, test } from "@playwright/test";

import { fixedFeeArrangement } from "./prebill-fixture";
import { accessToken, randomCnpj, randomCpf, signIn } from "./sign-in";

/**
 * Billing Issues (docs/specs/billing-arrangements.md §13, §13a) through the screens: a Matter whose fees are covered only from
 * June 2025 gets time in May 2025, so a "not covered" issue opens; the Matter's Billing card links to it, and the Faturista's list
 * dismisses it with a reason (a DS dialog) and shows it in its history. Set up through the API with the page's own session, on
 * the shared demo Tenant, with unique names so the spec can run again. Synthetic data only.
 */
test("an uncovered matter's billing issue is reached from its Billing card and dismissed with a reason", async ({
  page,
}) => {
  await signIn(page, "ana.admin");
  const stamp = Date.now();
  // A past month, so the current week's totals other specs read stay as they were (time-approval.spec does the same).
  const day = "2025-05-05";
  const coveredFrom = "2025-06-01";
  const title = `Consultoria pendente ${stamp}`;

  const outcome = await page.evaluate(
    async ({ stamp, cnpj, cpf, day, coveredFrom, title }) => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const call = async (method: string, path: string, body?: unknown) => {
        const r = await fetch(path, {
          method,
          headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
          body: body === undefined ? undefined : JSON.stringify(body),
        });
        return {
          ok: r.ok,
          status: r.status,
          data: r.headers.get("content-type")?.includes("json") ? await r.json() : null,
        };
      };
      // Ana records the time: she must be a Professional (another spec may have linked her already).
      let me = await call("GET", "/api/professionals/me");
      if (!me.ok) {
        const unique = `I${stamp}`.slice(0, 10);
        const category = await call("POST", "/api/professional-categories", {
          code: unique,
          name: `Categoria ${unique}`,
        });
        const person = await call("POST", "/api/persons", {
          kind: "Individual",
          name: `Ana Pendências ${unique}`,
          taxId: cpf,
        });
        await call("POST", "/api/professionals", {
          personId: person.data.id,
          initials: unique,
          login: "ana.admin",
          period: {
            categoryId: category.data.id,
            partner: false,
            dailyHours: 8,
            // Every Professional Period has an Office and a Practice Group: the demo Tenant's (`make seed`).
            officeId: (await call("GET", "/api/reference-lists/offices?search=SP-DEMO")).data.items[0].id,
            practiceGroupId: (await call("GET", "/api/reference-lists/practice-groups?search=CONT")).data.items[0].id,
          },
        });
        me = await call("GET", "/api/professionals/me");
        if (!me.ok) return `professional: ${me.status}`;
      }
      const client = await call("POST", "/api/clients", {
        person: {
          kind: "Company",
          name: `Cliente Pendência ${stamp}`,
          taxId: cnpj,
          addresses: [{ street: "Rua Exemplo", municipalityCode: "3550308", main: true }],
        },
      });
      if (!client.ok) return `client: ${client.status}`;
      const office = (await call("GET", "/api/reference-lists/offices?search=SP-DEMO")).data.items[0].id;
      const matter = await call("POST", "/api/matters", {
        clientId: client.data.id,
        title,
        openedOn: "2024-01-02",
        officeId: office,
      });
      if (!matter.ok) return `matter: ${matter.status}`;
      const card = await call("GET", `/api/matters/${matter.data.id}/billing-coverage`);
      const fees = card.data.kinds.find((k: { itemKind: string }) => k.itemKind === "Fees").arrangement.id;
      const own = await call("GET", `/api/billing-arrangements/${fees}`);
      const coverage = await call("PUT", `/api/billing-arrangements/${fees}/coverage`, {
        version: own.data.version,
        coverage: own.data.coverage.map((c: { matterId: string; itemKind: string; fromMonth: string }) => ({
          matterId: c.matterId,
          itemKind: c.itemKind,
          fromMonth: c.itemKind === "Fees" ? coveredFrom : c.fromMonth,
        })),
      });
      if (!coverage.ok) return `coverage: ${coverage.status}`;
      const type = await call("POST", "/api/activity-types", { name: `Pesquisa ${stamp}` });
      const entry = await call("POST", "/api/time-entries", {
        professionalId: me.data.id,
        matterId: matter.data.id,
        activityTypeId: type.data.id,
        workedOn: day,
        minutes: 60,
        narrative: "Pesquisa fictícia",
        billable: true,
      });
      return entry.ok ? `matter:${matter.data.id}` : `entry: ${entry.status}`;
    },
    { stamp, cnpj: randomCnpj(), cpf: randomCpf(), day, coveredFrom, title },
  );
  expect(outcome).toMatch(/^matter:/);
  const matterId = outcome.slice("matter:".length);

  // The Matter's Billing card says the month is not covered and links to its open issues.
  await page.goto(`/matters/${matterId}`);
  await expect(page.getByTestId("uncovered")).toBeVisible();
  await page.getByTestId("uncovered-issues-link").click();
  await expect(page.getByRole("heading", { name: "Pendências de faturamento", level: 1 })).toBeVisible();
  const row = page.getByTestId("billing-issue-row").filter({ hasText: title });
  await expect(row).toHaveCount(1);
  await expect(row).toContainText("Lançamentos sem regra de faturamento");
  await expect(row.getByRole("link", { name: /Trocar regra/ })).toBeVisible();

  // Dismiss needs a reason, asked in the DS dialog (never the browser's prompt).
  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Descartar" }).click();
  const dialog = page.getByRole("dialog", { name: "Descartar a pendência?" });
  await expect(dialog.getByRole("button", { name: "Descartar" })).toBeDisabled();
  await dialog.getByRole("textbox", { name: /Motivo/ }).fill("Cliente pediu para não faturar este mês");
  await dialog.getByRole("button", { name: "Descartar" }).click();
  await expect(page.getByText("Pendência descartada.")).toBeVisible();
  await expect(row).toHaveCount(0);

  await page.getByRole("tab", { name: /Descartadas/ }).click();
  await expect(row).toContainText("Motivo: Cliente pediu para não faturar este mês");
  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Histórico" }).click();
  const history = page.getByTestId("billing-issue-history");
  await expect(history).toContainText("Descartada");
  await expect(history).toContainText("Cliente pediu para não faturar este mês");
});

test("Billing issues is in the Billing menu for the Administrador and not for the Advogado", async ({ browser }) => {
  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  await admin.getByRole("link", { name: "Pendências de faturamento", exact: true }).click();
  await expect(admin.getByRole("heading", { name: "Pendências de faturamento", level: 1 })).toBeVisible();
  await expect(admin.getByRole("tab", { name: /Abertas/ })).toBeVisible();

  const lawyer: Page = await browser.newPage();
  await signIn(lawyer, "bruno.lawyer");
  // The Advogado has no billing reads at all (docs/specs/access-by-permission.md §3.3): neither billing entry in the menu.
  await expect(lawyer.getByRole("link", { name: "Clientes", exact: true })).toBeVisible();
  await expect(lawyer.getByRole("link", { name: "Regras de faturamento", exact: true })).toHaveCount(0);
  await expect(lawyer.getByRole("link", { name: "Pendências de faturamento", exact: true })).toHaveCount(0);
});

test("without access the Somente consulta sees only the lock: no export, advanced filter or tabs", async ({ page }) => {
  await signIn(page, "joao.readonly");
  await page.goto("/billing-issues");
  await expect(page.getByRole("heading", { name: "Sem acesso", level: 1 })).toBeVisible();
  await expect(page.getByTestId("page-unavailable")).toContainText("Consultar pendências de faturamento");
  await expect(page.getByRole("button", { name: /Exportar/ })).toHaveCount(0);
  await expect(page.getByRole("button", { name: /Filtro avançado/ })).toHaveCount(0);
  await expect(page.getByRole("tab")).toHaveCount(0);
});

test("the batch filter names the batch by its number, not its id", async ({ page }) => {
  await signIn(page, "ana.admin");
  const setup = await fixedFeeArrangement(page);
  const headers = { Authorization: `Bearer ${await accessToken(page)}` };
  const started = await page.request.post("/api/prebill-batches", {
    headers,
    data: { arrangementIds: [setup.arrangementId], feesFrom: "2025-01-01", feesTo: "2025-02-28", itemKinds: ["Fees"] },
  });
  expect(started.status(), await started.text()).toBe(202);
  const batch = (await started.json()) as { id: string; number: number };
  await page.goto(`/billing-issues?batchId=${batch.id}`);
  await expect(
    page
      .locator("span")
      .filter({ hasText: `Lote: ${batch.number}` })
      .first(),
  ).toBeVisible();
  await expect(page.getByText(batch.id)).toHaveCount(0);
});
