import { expect, test } from "@playwright/test";

import { fixedFeeArrangement, generatedPrebill } from "./prebill-fixture";
import { accessToken, signIn } from "./sign-in";

/**
 * Pre-bill screens (docs/specs/prebill-emission.md §3.13, example 18): the Faturista generates a fixed-fee arrangement's
 * Pre-bill from "Gerar pré-faturas", follows the batch, opens the Pre-bill (summary, tabs, its Matter's own page with the
 * virtualized lines, whose review toolbar explains why an instalment line is not edited) and cancels it with a reason;
 * a lawyer has no menu and no access, a Sócio revisor sees the Pre-bill with "Cancelar" disabled and why. Set up through the
 * API with an administrator's session, on the shared demo Tenant, with unique names. Synthetic data only.
 */
test("the Faturista generates a pre-bill, follows its batch, opens it and cancels it with a reason", async ({
  browser,
  page,
}) => {
  test.setTimeout(150_000);
  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  const setup = await fixedFeeArrangement(admin);
  await admin.close();

  await signIn(page, "diego.billing");
  await page.getByRole("link", { name: "Pré-faturas", exact: true }).click();
  await expect(page.getByRole("heading", { level: 1, name: "Pré-faturas", exact: true })).toBeVisible();

  await page.getByRole("button", { name: "Gerar pré-faturas" }).click();
  const dialog = page.getByRole("dialog", { name: "Gerar pré-faturas" });
  await dialog.getByLabel("Regras dos clientes escolhidos").check();
  await dialog.getByRole("searchbox").fill(setup.clientName);
  await dialog.getByRole("option", { name: new RegExp(setup.clientName) }).click();
  await expect(dialog.getByTestId("prebills-chosen")).toContainText(setup.clientName);
  await dialog.getByLabel("De", { exact: true }).fill("2025-01-01");
  await dialog.getByLabel(/^Até/).fill("2025-02-28");
  await dialog.getByRole("button", { name: "Gerar", exact: true }).click();

  // The batch page opens at once, says the batch started and follows it until it ends (polling every 5 s).
  await expect(page).toHaveURL(/\/prebill-batches\//);
  await expect(page.getByRole("status").filter({ hasText: /Lote \d+ iniciado/ })).toBeVisible();
  await expect(page.getByTestId("batch-state")).toHaveText("Concluído", { timeout: 90_000 });
  await expect(page.getByRole("button", { name: /Gerada\s+1/ })).toBeVisible();
  await expect(page.getByRole("button", { name: "Cancelar lote" })).toBeDisabled();
  const unit = page.getByTestId("batch-unit").filter({ hasText: setup.arrangementCode });
  await expect(unit).toContainText("Gerada");
  await unit.getByRole("link", { name: /Pré-fatura \d+/ }).click();

  // The Pre-bill, summary first (prebill-review §3.15): header, the fixed fee's total, its one Payor, then the tabs.
  await expect(page.getByRole("heading", { level: 1, name: /Pré-fatura \d+/ })).toBeVisible();
  await expect(page.getByRole("heading", { level: 1 }).getByText("Em revisão")).toBeVisible();
  await expect(page.locator("[data-tour='prebill-totals']")).toContainText("1.000,00");
  await expect(page.getByTestId("prebill-concluded")).toHaveText("0 de 1");
  // Todos os casos opens on every entry grouped by Matter (prebill-review-ux-v2 §2.1); Casos shows the Matters and the summary.
  await expect(page.getByTestId("grid-group")).toHaveCount(1);
  await expect(page.getByTestId("grid-totals")).toContainText("1 lançamento em 1 caso");
  await page.getByTestId("all-view-matters").click();
  await expect(page.getByTestId("prebill-top-payors").getByRole("listitem")).toHaveCount(1);
  await page.getByRole("tab", { name: "Histórico" }).click();
  await expect(page.getByTestId("prebill-history")).toContainText("Gerada");
  await page.getByRole("tab", { name: "Pagadores" }).click();
  await expect(page.getByTestId("prebill-payor")).toHaveCount(1);
  await page.getByRole("button", { name: "Ver casos e condições" }).click();
  await expect(page.getByTestId("prebill-payor-matters")).toContainText("1.000,00");
  await page.getByRole("tab", { name: "Revisão" }).click();

  // Its Matter opens in the workspace: instalment 1 in the virtualized lines grid, and back to the Pre-bill.
  await expect(page.getByTestId("prebill-section")).toHaveCount(1);
  // The Matter's name opens it (also *Ações* › Abrir).
  await page.getByTestId("prebill-section").getByRole("link").first().click();
  await expect(page).toHaveURL(/\/prebills\/[^/]+\/matters\//);
  await expect(page.getByTestId("prebill-line")).toHaveCount(1);
  await expect(page.getByTestId("prebill-line")).toContainText("Parcela 1");
  // Review edits (prebill-review §3.4): the toolbar acts on the focused line; an instalment isn't a time entry, so the actions say
  // why they're unavailable; "?" in the grid lists the keyboard shortcuts.
  await expect(page.getByRole("toolbar", { name: "Ações nos lançamentos" })).toBeVisible();
  await expect(page.getByTestId("line-zero")).toBeDisabled();
  await expect(page.getByTestId("line-zero")).toHaveAttribute("title", "Só lançamentos de horas são alterados aqui.");
  await page.getByRole("grid").focus();
  await page.keyboard.press("?");
  await expect(page.getByTestId("lines-shortcuts")).toContainText(
    "Enter, F2 ou duplo clique: alterar a célula em foco",
  );
  await page.getByTestId("nav-all").click();
  await page.getByTestId("all-view-matters").click(); // Casos: the summary, with the link to the batch

  // Cancel with a reason (a DS dialog, never the browser's prompt): confirmed by a banner and the new state.
  await page.getByTestId("prebill-more").click();
  await page.getByRole("menuitem", { name: "Cancelar pré-fatura" }).click();
  const cancel = page.getByRole("dialog", { name: /Cancelar a pré-fatura \d+\?/ });
  await expect(cancel.getByRole("button", { name: "Cancelar pré-fatura" })).toBeDisabled();
  await cancel.getByLabel("Motivo").fill("Gerada para teste de tela");
  await cancel.getByRole("button", { name: "Cancelar pré-fatura" }).click();
  await expect(page.getByRole("status").filter({ hasText: /Pré-fatura \d+ cancelada\./ })).toBeVisible();
  await expect(page.getByText(/Cancelada em .*: Gerada para teste de tela/)).toBeVisible();
  await page.getByTestId("prebill-more").click();
  await expect(page.getByRole("menuitem", { name: /Cancelar pré-fatura/ })).toBeDisabled();
  await page.keyboard.press("Escape");

  // The list shows it under Canceladas, filtered by its batch.
  await page.getByRole("link", { name: "Ver lote" }).click();
  await page.getByRole("link", { name: "Ver pré-faturas do lote" }).click();
  await expect(page.getByTestId("prebill-row")).toHaveCount(1);
  await expect(page.getByTestId("prebill-row")).toContainText("Cancelada");

  // The batch is in Faturamento › Lotes de pré-faturas, under Concluídos.
  await page.getByRole("link", { name: "Lotes de pré-faturas" }).click();
  await page.getByRole("tab", { name: /Concluídos/ }).click();
  await expect(page.getByTestId("batch-row").first()).toContainText("Gerada 1");
});

test("a lawyer has no pre-bills and can't be made a reviewer; a reviewing partner sees one but can't cancel it, and is told why", async ({
  browser,
  page,
}) => {
  test.setTimeout(150_000);
  const lawyer = await browser.newPage();
  await signIn(lawyer, "bruno.lawyer");
  const lawyerHeaders = { Authorization: `Bearer ${await accessToken(lawyer)}` };
  const me = await lawyer.request.get("/api/professionals/me", { headers: lawyerHeaders });
  expect(me.ok(), await me.text()).toBe(true);
  const brunoId = String(((await me.json()) as { id: string }).id);

  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  const setup = await fixedFeeArrangement(admin);
  const prebillId = await generatedPrebill(admin, setup.arrangementId);
  // An Advogado doesn't review Pre-bills (owner decision 2026-12-04): a delegation to Bruno is refused with its reason.
  const headers = { Authorization: `Bearer ${await accessToken(admin)}` };
  const sections = (await (await admin.request.get(`/api/prebills/${prebillId}/matters`, { headers })).json()) as {
    items: { matterId: string }[];
  };
  const refused = await admin.request.post(
    `/api/prebills/${prebillId}/sections/${sections.items[0]!.matterId}/delegate`,
    {
      headers,
      data: { professionalId: brunoId },
    },
  );
  expect(refused.status()).toBe(422);
  expect(JSON.stringify(await refused.json())).toContain("reviewer-not-permitted");
  await admin.close();

  // Without "Revisar pré-faturas dos meus casos" he has no Pré-faturas menu, lists nothing and may not open this Pre-bill.
  await lawyer.goto("/");
  await expect(lawyer.getByRole("navigation").getByRole("link", { name: "Clientes" }).first()).toBeVisible();
  await expect(lawyer.getByRole("navigation").getByRole("link", { name: "Pré-faturas", exact: true })).toHaveCount(0);
  const listed = await lawyer.request.get("/api/prebills?tab=mine-to-review", { headers: lawyerHeaders });
  expect(listed.status()).toBe(200);
  expect(((await listed.json()) as { items: { id: string }[] }).items.map((p) => p.id)).not.toContain(prebillId);
  expect((await lawyer.request.get(`/api/prebills/${prebillId}`, { headers: lawyerHeaders })).status()).toBe(403);
  await lawyer.close();

  await signIn(page, "carla.partner");
  // Carla reviews its section now (the demo's Default Pre-bill Reviewer, ADR-0060), so "Todos os casos" keeps her on the Pre-bill.
  await page.goto(`/prebills/${prebillId}?view=all`);
  await expect(page.getByRole("heading", { level: 1, name: /Pré-fatura \d+/ })).toBeVisible();
  await expect(page.getByTestId("prebill-cancel-reason")).toHaveText("Seu perfil não permite cancelar pré-faturas");
  await page.getByTestId("prebill-more").click();
  await expect(page.getByRole("menuitem", { name: /Cancelar pré-fatura/ })).toBeDisabled();
});

test("the Matter's partner concludes its section, the pre-bill is Reviewed, and the Faturista returns it with an instruction", async ({
  browser,
  page,
}) => {
  test.setTimeout(150_000);
  // Carla (Sócio revisor) is the Matter's Responsible Partner, so the first step of its reviewer flow (prebill-review §3.2).
  const carla = await browser.newPage();
  await signIn(carla, "carla.partner");
  const me = await carla.request.get("/api/professionals/me", {
    headers: { Authorization: `Bearer ${await accessToken(carla)}` },
  });
  expect(me.ok(), await me.text()).toBe(true);
  const carlaId = String(((await me.json()) as { id: string }).id);
  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  const setup = await fixedFeeArrangement(admin, { responsiblePartnerId: carlaId });
  const prebillId = await generatedPrebill(admin, setup.arrangementId);
  await admin.close();

  // carla.partner: her Pre-bill is under Minhas revisões; "Revisar meus casos" opens it straight on her Matter.
  await carla.goto("/prebills?state=Mine");
  await expect(carla.getByRole("tab", { name: /Minhas revisões/ })).toHaveAttribute("aria-selected", "true");
  await carla
    .getByTestId("prebill-row")
    .filter({ hasText: setup.clientName })
    .getByTestId("prebill-review-mine")
    .click();
  await expect(carla).toHaveURL(new RegExp(`/prebills/${prebillId}/matters/`));
  await expect(carla.getByTestId("workspace-your-turn")).toContainText("Você tem 1 caso(s) para revisar");
  await expect(carla.getByTestId("nav-seg-mine")).toHaveAttribute("aria-checked", "true");

  // The section bar: she is its reviewer; she concludes it with a restriction and the Pre-bill rolls up.
  await expect(carla.getByTestId("section-state").first()).toHaveText("Pendente");
  await carla.getByTestId("section-more").click();
  await expect(carla.getByTestId("section-return")).toBeDisabled();
  await carla.getByTestId("section-conclude-restrictions").click();
  const dialog = carla.getByRole("dialog", { name: /com restrições/ });
  await dialog.getByLabel("Restrição").fill("Aguardar aprovação do cliente");
  await dialog.getByTestId("section-dialog-confirm").click();
  await expect(carla.getByTestId("workspace-message")).toContainText("Revisada com restrições");
  await expect(carla.getByTestId("workspace-finished")).toContainText("Você terminou suas revisões nesta pré-fatura");
  await expect(carla.getByRole("heading", { level: 1 }).getByText("Revisada com restrições")).toBeVisible();
  await expect(carla.getByText("Concluída com restrições: Aguardar aprovação do cliente")).toBeVisible();
  await carla.close();

  // diego.billing (Faturista) returns it with an instruction: the section is Devolvida and the Pre-bill back in review.
  await signIn(page, "diego.billing");
  await page.goto(`/prebills/${prebillId}?show=matters`);
  await page.getByTestId("prebill-section").getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: "Devolver ao revisor" }).click();
  const returned = page.getByRole("dialog", { name: /Devolver .* ao revisor/ });
  await returned.getByLabel("Instrução ao revisor").fill("Rever a descrição da parcela");
  await returned.getByTestId("section-dialog-confirm").click();
  await expect(page.getByTestId("sections-banner")).toContainText("Devolver ao revisor");
  await expect(page.getByTestId("prebill-section").getByTestId("section-state")).toHaveText("Devolvida");
  await page.reload();
  await expect(page.getByTestId("prebill-state")).toHaveText("Em revisão");
});

test("a coordinator reviewing a section with only Revisar pré-faturas dos meus casos finds it from the menu under Minhas revisões", async ({
  browser,
  page,
}) => {
  test.setTimeout(150_000);
  // Lucas (Coordenador: prebills.review-own, no other prebills.* Permission) is made the Section Reviewer of a fresh Pre-bill's only section.
  const reviewer = await browser.newPage();
  await signIn(reviewer, "lucas.coordinator");
  const me = await reviewer.request.get("/api/professionals/me", {
    headers: { Authorization: `Bearer ${await accessToken(reviewer)}` },
  });
  expect(me.ok(), await me.text()).toBe(true);
  const lucasId = String(((await me.json()) as { id: string }).id);
  await reviewer.close();

  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  const setup = await fixedFeeArrangement(admin);
  const prebillId = await generatedPrebill(admin, setup.arrangementId);
  const headers = { Authorization: `Bearer ${await accessToken(admin)}` };
  const sections = (await (await admin.request.get(`/api/prebills/${prebillId}/matters`, { headers })).json()) as {
    items: { matterId: string }[];
  };
  const delegated = await admin.request.post(
    `/api/prebills/${prebillId}/sections/${sections.items[0]!.matterId}/delegate`,
    {
      headers,
      data: { professionalId: lucasId, reason: "Teste de tela" },
    },
  );
  expect(delegated.ok(), await delegated.text()).toBe(true);
  await admin.close();

  await signIn(page, "lucas.coordinator");
  await page.getByRole("link", { name: "Pré-faturas", exact: true }).click();
  await expect(page.getByRole("tab", { name: /Minhas revisões/ })).toHaveAttribute("aria-selected", "true");
  await expect(page.getByRole("tab", { name: /Canceladas/ })).toHaveCount(0);
  const row = page.getByTestId("prebill-row").filter({ hasText: setup.clientName });
  await row.getByRole("link").first().click();
  await expect(page.getByRole("heading", { level: 1, name: /Pré-fatura \d+/ })).toBeVisible();
  await expect(page).toHaveURL(new RegExp(`/prebills/${prebillId}/matters/`));
  await expect(page.getByTestId("section-conclude")).toBeEnabled();
  await page.getByTestId("section-more").click();
  await expect(page.getByTestId("section-return")).toBeDisabled();
});

test("Minhas revisões counts follow a Client filter and come back when it is cleared", async ({ browser, page }) => {
  test.setTimeout(210_000);
  // Carla (Sócio revisor) is the Responsible Partner of two fresh Pre-bills' Matters, for two different Clients.
  await signIn(page, "carla.partner");
  const headers = { Authorization: `Bearer ${await accessToken(page)}` };
  const me = await page.request.get("/api/professionals/me", { headers });
  expect(me.ok(), await me.text()).toBe(true);
  const carlaId = String(((await me.json()) as { id: string }).id);
  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  const first = await fixedFeeArrangement(admin, { responsiblePartnerId: carlaId });
  await generatedPrebill(admin, first.arrangementId);
  const second = await fixedFeeArrangement(admin, { responsiblePartnerId: carlaId });
  await generatedPrebill(admin, second.arrangementId);
  await admin.close();

  // The unfiltered count, as the API says it now (other specs may add Pre-bills for her meanwhile).
  const mineCount = async () =>
    (
      (await (await page.request.get("/api/prebills?tab=mine-to-review&pageSize=1", { headers })).json()) as {
        counts: { mineToReview: number };
      }
    ).counts.mineToReview;
  const tab = page.getByRole("tab", { name: /Minhas revisões/ });
  const shown = async () => Number(((await tab.textContent()) ?? "").replace(/\D/g, ""));

  await page.goto(`/prebills?state=Mine&clientId=${first.clientId}`);
  await expect(tab).toHaveAttribute("aria-selected", "true");
  await expect.poll(shown).toBe(1);

  // Clearing the filter brings back the whole count, not the filtered one (the bug: it stayed at 1).
  await page.getByRole("button", { name: /Remover filtro/ }).click();
  await expect(page).not.toHaveURL(/clientId=/);
  await expect.poll(async () => (await shown()) === (await mineCount()) && (await shown()) >= 2).toBe(true);
});

test("the Matter's partner asks a coordinator for a second review: the section stays in review with him and the history says so", async ({
  browser,
  page,
}) => {
  test.setTimeout(150_000);
  // Carla (Sócio revisor) reviews her Matter; Lucas (Coordenador, "Revisar pré-faturas dos meus casos") is the second reviewer (§3.2).
  const lucas = await browser.newPage();
  await signIn(lucas, "lucas.coordinator");
  const lucasMe = await lucas.request.get("/api/professionals/me", {
    headers: { Authorization: `Bearer ${await accessToken(lucas)}` },
  });
  expect(lucasMe.ok(), await lucasMe.text()).toBe(true);
  const lucasId = String(((await lucasMe.json()) as { id: string }).id);
  await lucas.close();

  await signIn(page, "carla.partner");
  const headers = { Authorization: `Bearer ${await accessToken(page)}` };
  const me = await page.request.get("/api/professionals/me", { headers });
  expect(me.ok(), await me.text()).toBe(true);
  const carlaId = String(((await me.json()) as { id: string }).id);
  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  const setup = await fixedFeeArrangement(admin, { responsiblePartnerId: carlaId });
  const prebillId = await generatedPrebill(admin, setup.arrangementId);
  await admin.close();

  await page.goto(`/prebills/${prebillId}`);
  await expect(page).toHaveURL(new RegExp(`/prebills/${prebillId}/matters/`));
  await page.getByTestId("section-more").click();
  await page.getByTestId("section-second-review").click();
  const dialog = page.getByRole("dialog", { name: /Pedir segunda revisão de/ });
  // It says plainly that it concludes nothing, and the picker lists only who may review.
  await expect(dialog).toContainText("Isso não conclui o caso");
  await dialog.getByRole("combobox").fill("Lucas");
  await page.getByRole("option", { name: /Lucas/ }).first().click();
  await dialog.getByLabel("Motivo").fill("Valor alto");
  await dialog.getByTestId("section-dialog-confirm").click();
  await expect(page.getByTestId("workspace-message")).toContainText("Pedir segunda revisão");

  // The section is in review with Lucas, and the Pre-bill's history records the request.
  const sections = (await (await page.request.get(`/api/prebills/${prebillId}/matters`, { headers })).json()) as {
    items: { review: { state: string; reviewerId: string | null } }[];
  };
  expect(sections.items[0]!.review).toMatchObject({ state: "InReview", reviewerId: lucasId });
  await page.goto(`/prebills/${prebillId}?show=matters`);
  await page.getByRole("tab", { name: "Histórico" }).click();
  await expect(page.getByTestId("prebill-history")).toContainText("Segunda revisão pedida");
});
