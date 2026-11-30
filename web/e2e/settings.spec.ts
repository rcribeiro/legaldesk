import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Each save carries the configuration version it read and a stale one is refused (ADR-0044), so the specs that save
// Tenant Settings run one after another in this file instead of in parallel workers.
test.describe.configure({ mode: "default" });

// Tenant Settings (ADR-0044) on the shared demo Tenant: the spec saves the default Billing Increment (10) only, so specs
// running in parallel keep rounding to 10 minutes.
test("a Tenant Admin saves the time entry settings, and a category gets a daily hour limit", async ({ page }) => {
  await signIn(page, "ana.admin");
  const run = String(Date.now() % 100_000_000);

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
  await expect(page.getByRole("row", { name: new RegExp(`Estagiário E2E ${run}`) })).toContainText("6:00");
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
