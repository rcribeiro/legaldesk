import { expect, type Page, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Workflow Templates (ADR-0059; docs/specs/workflow-templates.md §5 Examples 2-6). Applying a template changes the built-in Profiles
// every other spec signs in with, so this spec never applies one on the shared demo Tenant: it reads the real templates and preview,
// and answers the apply (and, for the firm-adjustment marks, the preview) from the network, which the API tests cover for real.

test("Example 2: a Tenant Admin compares the templates and previews Escritório enxuto", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.getByRole("link", { name: "Modelo de operação", exact: true }).click();
  await expect(page.getByRole("heading", { name: "Modelo de operação", level: 1 })).toBeVisible();
  await expect(page.getByTestId("workflow-template-state")).toContainText(/Modelo aplicado|Nenhum modelo aplicado/);

  const small = page.getByTestId("template-card-small-firm");
  await expect(small).toContainText("Escritório enxuto");
  await expect(small).toContainText("Quem faz o quê");
  await small.getByRole("button", { name: "Ver detalhes" }).click();
  await expect(small.getByRole("table")).toContainText("Revisar qualquer pré-fatura");

  await small.getByRole("button", { name: /Escolher este modelo|Aplicar de novo/ }).click();
  const dialog = page.getByRole("dialog", { name: "Aplicar Escritório enxuto" });
  await expect(dialog).toBeVisible();
  // On the seeded Profiles, the partner and the lawyer gain the billing steps; every item starts ticked.
  await expect(dialog.getByTestId("preview-profile-partner")).toContainText("+ Revisar qualquer pré-fatura");
  await expect(dialog.getByTestId("preview-profile-lawyer")).toContainText("+ Cadastrar e alterar clientes");
  await expect(dialog.getByTestId("preview-counter")).toHaveText(/Serão aplicadas (\d+) de \1 alterações/);
  await dialog.getByRole("button", { name: "Cancelar" }).click();
  await expect(dialog).toBeHidden();
});

test("Examples 3-5: firm adjustments start unticked, paired items tick together, and a stale apply shows the new preview", async ({
  page,
}) => {
  await signIn(page, "ana.admin");
  await mockPreview(page);
  let applies = 0;
  await page.route("**/api/workflow-templates/small-firm/apply", (route) => {
    applies++;
    return applies === 1
      ? route.fulfill({ status: 409, json: { code: "stale", message: "stale" } })
      : route.fulfill({
          json: {
            applicationId: "0193a000-0000-7000-8000-000000000001",
            permissionsChanged: 2,
            profilesChanged: 1,
            settingsChanged: 0,
            kept: 1,
            configurationVersion: 3,
          },
        });
  });
  await page.goto("/admin/workflow-template");
  await page
    .getByTestId("template-card-small-firm")
    .getByRole("button", { name: /Escolher este modelo|Aplicar de novo/ })
    .click();
  const dialog = page.getByRole("dialog");

  // Example 3: the hand change is marked and unticked.
  const adjustment = dialog.locator("[data-item='grant:partner:draft-invoices.cancel']");
  await expect(adjustment).toContainText("ajuste do escritório em");
  await expect(adjustment).toContainText("ana.admin");
  await expect(adjustment.getByRole("checkbox")).not.toBeChecked();
  await expect(dialog.getByTestId("preview-counter")).toHaveText("Serão aplicadas 2 de 3 alterações");

  // View follows edit: unticking the view unticks the edit that needs it; ticking the edit ticks the view back.
  const view = dialog.locator("[data-item='grant:lawyer:rates.view']").getByRole("checkbox");
  const edit = dialog.locator("[data-item='grant:lawyer:rates.edit']").getByRole("checkbox");
  await view.uncheck();
  await expect(edit).not.toBeChecked();
  await expect(dialog.getByTestId("preview-counter")).toHaveText("Serão aplicadas 0 de 3 alterações");
  await edit.check();
  await expect(view).toBeChecked();

  // Example 5: someone changed a Profile since the preview: nothing applied, the new preview shows.
  await dialog.getByRole("button", { name: "Aplicar" }).click();
  await expect(dialog.getByRole("alert")).toContainText("mudaram desde a prévia");
  await expect(dialog.getByTestId("preview-counter")).toHaveText("Serão aplicadas 2 de 3 alterações");

  // Applying confirms with the counts of the answer.
  await dialog.getByRole("button", { name: "Aplicar" }).click();
  await expect(dialog).toBeHidden();
  await expect(page.getByTestId("result-banner")).toHaveText(
    "Modelo aplicado: 2 permissões alteradas em 1 perfis e 0 configurações. 1 ajustes do escritório mantidos.",
  );
});

test("first use: Início asks a Tenant Admin how the firm bills, and the banner opens Modelo de operação", async ({
  page,
}) => {
  // The demo Tenant never applies a template in e2e (see the top of this file), so the banner shows; "Decidir depois" is a User
  // Preference and is not clicked here, to keep it for the next run.
  await signIn(page, "ana.admin");
  const banner = page.getByTestId("workflow-template-banner");
  await expect(banner).toContainText("Como o escritório fatura?");
  await banner.getByRole("link", { name: "Escolher modelo" }).click();
  await expect(page.getByRole("heading", { name: "Modelo de operação", level: 1 })).toBeVisible();
});

test("the Início banner opens the five questions", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.getByTestId("workflow-template-banner").getByRole("link", { name: "Responder 5 perguntas" }).click();
  await expect(page.getByRole("dialog", { name: "Como o escritório fatura?" })).toContainText(
    "Quem gera as pré-faturas?",
  );
});

test("Example 16: the five questions suggest Escritório enxuto, and the apply sends the answers, never adjustments", async ({
  page,
}) => {
  await signIn(page, "ana.admin");
  // The plan and preview are real; the apply and the history after it are answered from the network (see the top of this file).
  let applied: Record<string, unknown> | null = null;
  await page.route("**/api/workflow-templates/small-firm/apply", (route) => {
    applied = route.request().postDataJSON() as Record<string, unknown>;
    return route.fulfill({
      json: {
        applicationId: "0193a000-0000-7000-8000-000000000016",
        permissionsChanged: 4,
        profilesChanged: 2,
        settingsChanged: 0,
        kept: 0,
        configurationVersion: 3,
      },
    });
  });
  await page.goto("/admin/workflow-template");
  await page.getByRole("button", { name: "Responder 5 perguntas" }).click();
  const dialog = page.getByRole("dialog", { name: "Como o escritório fatura?" });
  const answer = async (text: string) => {
    await dialog.getByRole("radio", { name: text }).check();
    await dialog.getByRole("button", { name: "Avançar" }).click();
  };
  await expect(dialog).toContainText("Pergunta 1 de 5");
  await answer("Os próprios advogados e sócios");
  await answer("O advogado ou sócio responsável pelo caso");
  await answer("Não, quem gera pode dispensar a revisão");
  await answer("Os sócios");
  await answer("Não, há equipe financeira");
  await expect(dialog.getByTestId("interview-summary")).toContainText(/Sugerimos Escritório enxuto com \d+ ajustes/);
  await dialog.getByRole("button", { name: "Ver prévia" }).click();

  const preview = page.getByRole("dialog", { name: "Aplicar Escritório enxuto" });
  await expect(preview.getByTestId("preview-counter")).toBeVisible();
  await preview.getByRole("button", { name: "Aplicar" }).click();
  await expect(page.getByTestId("result-banner")).toBeVisible();
  expect(applied).toMatchObject({ answers: { generates: "lawyers", issues: "partners" } });
});

test("Example 6: without the two Permissions there is no Modelo de operação", async ({ page }) => {
  await signIn(page, "elisa.billingadmin");
  await expect(page.getByRole("link", { name: "Perfis" })).toHaveCount(0);
  await expect(page.getByText("Modelo de operação", { exact: true })).toHaveCount(0);
  await page.goto("/admin/workflow-template");
  await expect(page.getByRole("heading", { name: "Modelo de operação", level: 1 })).toHaveCount(0);
});

/** A preview with one firm adjustment (unticked) and a view-follows-edit pair on the lawyer, as the API answers it. */
async function mockPreview(page: Page) {
  const profile = (builtInKey: string, name: string) => ({
    id: `0193a000-0000-7000-8000-0000000000${builtInKey === "partner" ? "02" : "03"}`,
    builtInKey,
    name,
  });
  const item = (
    id: string,
    permission: string,
    profileOf: ReturnType<typeof profile>,
    selected: boolean,
    requires: string[] = [],
    custom: unknown = null,
  ) => ({
    id,
    kind: "Grant",
    profile: profileOf,
    permission,
    setting: null,
    current: false,
    target: true,
    custom,
    selected,
    disabled: null,
    requires,
  });
  const partner = profile("partner", "Sócio revisor");
  const lawyer = profile("lawyer", "Advogado");
  await page.route("**/api/workflow-templates/small-firm/preview", (route) =>
    route.fulfill({
      json: {
        templateKey: "small-firm",
        templateVersion: 1,
        items: [
          item("grant:partner:draft-invoices.cancel", "draft-invoices.cancel", partner, false, [], {
            reason: "Changed",
            changedAt: "2026-11-12T13:00:00Z",
            changedBy: "ana.admin",
          }),
          item("grant:lawyer:rates.edit", "rates.edit", lawyer, true, ["grant:lawyer:rates.view"]),
          item("grant:lawyer:rates.view", "rates.view", lawyer, true),
        ],
        notices: [],
        versions: { accessGeneration: 1, profileVersions: {}, configurationVersion: 1 },
      },
    }),
  );
}
