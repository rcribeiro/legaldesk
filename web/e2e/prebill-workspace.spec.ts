import { expect, test, type Browser, type Page } from "@playwright/test";

import { fixedFeeArrangement, generatedPrebill, hourlyPrebill } from "./prebill-fixture";
import { accessToken, signIn } from "./sign-in";

/**
 * The Pre-bill review workspace (docs/specs/prebill-review-ux-v2.md §2, §5; build step 2): one page that fills the window, the
 * navigator of Matters, the pinned section bar with the reviewer's acts, the "É a sua vez" banner, the reason line when the User
 * can't act, Concluir with Ctrl+Enter, "você terminou" and Desfazer, and the phone's drawer. Each step names the demo User doing it.
 * A fixed-fee arrangement generated through the API with an administrator's session; synthetic data only.
 */

/** A fresh Pre-bill whose only section lucas.coordinator reviews (delegated to him by ana.admin). */
async function prebillReviewedByLucas(browser: Browser) {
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
  const matterId = sections.items[0]!.matterId;
  const delegated = await admin.request.post(`/api/prebills/${prebillId}/sections/${matterId}/delegate`, {
    headers,
    data: { professionalId: lucasId, reason: "Teste de tela" },
  });
  expect(delegated.ok(), await delegated.text()).toBe(true);
  await admin.close();
  return { prebillId, matterId, clientName: setup.clientName };
}

/** A fresh Pre-bill of two Matters, both delegated to lucas.coordinator, in position order. */
async function twoMattersReviewedByLucas(browser: Browser) {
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
  const { prebillId } = await hourlyPrebill(admin, { matters: 2 });
  const headers = { Authorization: `Bearer ${await accessToken(admin)}` };
  const sections = (await (await admin.request.get(`/api/prebills/${prebillId}/matters`, { headers })).json()) as {
    items: { matterId: string }[];
  };
  expect(sections.items).toHaveLength(2);
  for (const { matterId } of sections.items) {
    const delegated = await admin.request.post(`/api/prebills/${prebillId}/sections/${matterId}/delegate`, {
      headers,
      data: { professionalId: lucasId, reason: "Teste de tela" },
    });
    expect(delegated.ok(), await delegated.text()).toBe(true);
  }
  await admin.close();
  return { prebillId, first: sections.items[0]!.matterId, second: sections.items[1]!.matterId };
}

/** One scroll level: the shell's <main> never scrolls, and nothing scrolls the page sideways. */
async function noPageScroll(page: Page) {
  const overflow = await page.evaluate(() => {
    const main = document.getElementById("main")!;
    return {
      down: main.scrollHeight - main.clientHeight,
      sideways: document.documentElement.scrollWidth - document.documentElement.clientWidth,
    };
  });
  expect(overflow.down).toBeLessThanOrEqual(1);
  expect(overflow.sideways).toBeLessThanOrEqual(1);
}

test.describe("at 1366×768", () => {
  test.use({ viewport: { width: 1366, height: 768 } });

  test("Lucas goes from Minhas revisões straight to his Matter, concludes it with Ctrl+Enter and undoes it; Carla sees it read-only; Diego lands on A revisar", async ({
    browser,
    page,
  }) => {
    test.setTimeout(180_000);
    const { prebillId, matterId, clientName } = await prebillReviewedByLucas(browser);

    // lucas.coordinator: Minhas revisões › Revisar meus casos opens the workspace on his Matter, with the navigator on Meus.
    await signIn(page, "lucas.coordinator");
    await page.goto("/prebills");
    await page.getByTestId("prebill-row").filter({ hasText: clientName }).getByTestId("prebill-review-mine").click();
    await expect(page).toHaveURL(new RegExp(`/prebills/${prebillId}/matters/${matterId}`));
    await expect(page.getByRole("heading", { level: 1, name: /Pré-fatura \d+/ })).toBeVisible();
    await expect(page.getByTestId("nav-seg-mine")).toHaveAttribute("aria-checked", "true");
    await expect(page.getByTestId("nav-row")).toHaveCount(1);
    await expect(page.getByTestId("nav-row")).toContainText("você");
    await expect(page.getByTestId("nav-progress")).toContainText("0 de 1 feitas");
    await expect(page.getByTestId("workspace-your-turn")).toContainText("É a sua vez neste caso");
    await expect(page.getByTestId("section-read-only")).toHaveCount(0);
    // The section bar and the pager are on screen; the page itself never scrolls.
    await expect(page.getByTestId("section-conclude")).toBeInViewport();
    await expect(page.getByTestId("section-next")).toBeDisabled(); // no next reviewer in his flow
    await expect(page.getByTestId("pager-position")).toBeInViewport();
    await noPageScroll(page);

    // lucas.coordinator: Ctrl+Enter asks to conclude; it is his only Matter, so he is told he finished, with Desfazer.
    await page.getByTestId("prebill-line").first().waitFor({ state: "attached" });
    await page.locator("body").press("Control+Enter");
    const dialog = page.getByRole("dialog", { name: /Concluir/ });
    await dialog.getByTestId("section-dialog-confirm").click();
    await expect(page.getByTestId("workspace-message")).toContainText("Revisada");
    await expect(page.getByTestId("workspace-finished")).toContainText("Você terminou suas revisões nesta pré-fatura");
    await expect(page.getByTestId("section-concluded")).toBeVisible();
    await expect(page.getByTestId("nav-progress")).toContainText("1 de 1 feitas");
    await page.getByTestId("workspace-undo").click();
    await expect(page.getByTestId("workspace-message")).toContainText("Conclusão desfeita");
    await expect(page.getByTestId("section-conclude")).toBeEnabled();

    // carla.partner (prebills.view, not its reviewer): the same Matter is read-only and the bar says why.
    const carla = await browser.newPage({ viewport: { width: 1366, height: 768 } });
    await signIn(carla, "carla.partner");
    await carla.goto(`/prebills/${prebillId}/matters/${matterId}`);
    await expect(carla.getByTestId("section-read-only")).toContainText("Somente leitura: o revisor atual é");
    await expect(carla.getByTestId("section-conclude")).toBeDisabled();
    await expect(carla.getByTestId("workspace-your-turn")).toHaveCount(0);
    await carla.close();

    // diego.billing (Faturista, prebills.review-edit): the Pre-bill opens on Todos os casos with the navigator on A revisar;
    // Alt+↓ opens the first Matter of the list, where he may act.
    const diego = await browser.newPage({ viewport: { width: 1366, height: 768 } });
    await signIn(diego, "diego.billing");
    await diego.goto(`/prebills/${prebillId}`);
    await expect(diego.getByTestId("nav-seg-open")).toHaveAttribute("aria-checked", "true");
    await expect(diego.getByTestId("nav-all")).toHaveAttribute("aria-current", "page");
    // Todos os casos: the listed Matters' entries, a title row per Matter.
    await expect(diego.getByTestId("grid-group")).toHaveCount(1);
    // A fixed-fee Matter: its one installment, in the singular.
    await expect(diego.getByTestId("grid-group")).toContainText("· 1 lançamento ·");
    await diego.locator("body").press("Alt+ArrowDown");
    await expect(diego).toHaveURL(new RegExp(`/prebills/${prebillId}/matters/${matterId}`));
    await expect(diego.getByTestId("section-conclude")).toBeEnabled();
    await noPageScroll(diego);
    await diego.close();
  });
});

test.describe("auto-advance and one-key shortcuts, at 1366×768", () => {
  test.use({ viewport: { width: 1366, height: 768 } });

  test("Lucas concludes with auto-advance off and stays; with it on his second Matter opens by itself; [ works only in the workspace and not when one-key shortcuts are off", async ({
    browser,
    page,
  }) => {
    test.setTimeout(240_000);
    const { prebillId, first, second } = await twoMattersReviewedByLucas(browser);

    // lucas.coordinator: the Pre-bill opens on his first Matter, with focus in its lines and 0 of 2 done.
    await signIn(page, "lucas.coordinator");
    const headers = { Authorization: `Bearer ${await accessToken(page)}` };
    await page.goto(`/prebills/${prebillId}`);
    await expect(page).toHaveURL(new RegExp(`/matters/${first}`));
    await expect(page.getByTestId("nav-progress")).toContainText("0 de 2 feitas");
    await expect(page.getByTestId("workspace-your-turn")).toContainText("2 caso(s)");
    const grid = page.locator('#prebill-tab-panel [data-tour="lines-grid"]');
    await expect(grid).toBeFocused();

    // [ hides and shows the navigator while focus is in the workspace; typed in the search it is just text.
    await grid.press("[");
    await expect(page.getByTestId("workspace-nav")).toBeHidden();
    await grid.press("[");
    await expect(page.getByTestId("workspace-nav")).toBeVisible();
    await page.locator("#nav-search").press("[");
    await expect(page.getByTestId("workspace-nav")).toBeVisible();
    await page.locator("#nav-search").fill("");

    // Auto-advance off (Mais › Abrir o próximo caso ao concluir): concluding keeps him on the same Matter.
    await page.getByTestId("section-more").click();
    await page.getByTestId("section-auto-advance").click();
    await grid.focus();
    await grid.press("Control+Enter");
    await page
      .getByRole("dialog", { name: /Concluir/ })
      .getByTestId("section-dialog-confirm")
      .click();
    await expect(page.getByTestId("section-concluded")).toBeVisible();
    await expect(page).toHaveURL(new RegExp(`/matters/${first}`));
    await expect(page.getByTestId("nav-progress")).toContainText("1 de 2 feitas");

    // Desfazer reopens it; with auto-advance back on, concluding opens his second Matter by itself.
    await page.getByTestId("workspace-undo").click();
    await expect(page.getByTestId("section-conclude")).toBeEnabled();
    await page.getByTestId("section-more").click();
    await page.getByTestId("section-auto-advance").click();
    await page.getByTestId("section-conclude").click();
    await page
      .getByRole("dialog", { name: /Concluir/ })
      .getByTestId("section-dialog-confirm")
      .click();
    await expect(page).toHaveURL(new RegExp(`/matters/${second}`));
    await expect(page.getByTestId("workspace-message")).toContainText("Abrindo");
    await expect(page.getByTestId("nav-progress")).toContainText("1 de 2 feitas");
    await expect(page.getByTestId("section-conclude")).toBeEnabled();

    // One-key shortcuts off (the Help panel's preference): [ does nothing; the button still hides the list.
    const off = await page.request.put("/api/me/preferences/shortcuts.single-key", { headers, data: { value: "off" } });
    expect(off.ok(), await off.text()).toBe(true);
    try {
      await page.reload();
      await expect(page.getByTestId("workspace-nav")).toBeVisible();
      await grid.focus();
      await grid.press("[");
      await expect(page.getByTestId("workspace-nav")).toBeVisible();
      await page.getByTestId("nav-toggle").click();
      await expect(page.getByTestId("workspace-nav")).toBeHidden();
    } finally {
      await page.request.delete("/api/me/preferences/shortcuts.single-key", { headers });
    }
  });
});

test.describe("at 390 px (a phone)", () => {
  test.use({ viewport: { width: 390, height: 844 } });

  test("Lucas opens the Matter list from the Casos button and keeps the section bar's acts on screen", async ({
    browser,
    page,
  }) => {
    test.setTimeout(180_000);
    const { prebillId, matterId } = await prebillReviewedByLucas(browser);

    // lucas.coordinator: the Pre-bill opens on his Matter; the navigator is a drawer behind "Casos".
    await signIn(page, "lucas.coordinator");
    await page.goto(`/prebills/${prebillId}`);
    await expect(page).toHaveURL(new RegExp(`/matters/${matterId}`));
    await expect(page.getByTestId("workspace-nav")).toBeHidden();
    await expect(page.getByTestId("section-conclude")).toBeInViewport();
    await expect(page.getByTestId("section-more")).toBeInViewport();
    await noPageScroll(page);

    // lucas.coordinator: Casos opens the list full screen; Todos os casos closes it and shows the entries grouped by Matter.
    await page.getByTestId("nav-open").click();
    const drawer = page.getByRole("dialog", { name: "Casos da pré-fatura" });
    await expect(drawer.getByTestId("nav-row")).toHaveCount(1);
    await drawer.getByTestId("nav-all").click();
    await expect(drawer).toBeHidden();
    await expect(page.getByTestId("grid-group")).toHaveCount(1);
    await expect(page.getByTestId("pager-position")).toBeInViewport();
    await noPageScroll(page);

    // lucas.coordinator: Escape closes the drawer and focus goes back to the Casos button.
    await page.getByTestId("nav-open").click();
    await page.keyboard.press("Escape");
    await expect(page.getByRole("dialog", { name: "Casos da pré-fatura" })).toBeHidden();
    await expect(page.getByTestId("nav-open")).toBeFocused();

    // lucas.coordinator: back to his Matter from the drawer.
    await page.getByTestId("nav-open").click();
    await page.getByRole("dialog", { name: "Casos da pré-fatura" }).getByTestId("nav-row").click();
    await expect(page.getByTestId("workspace-your-turn")).toBeVisible();
    await expect(page.getByTestId("section-conclude")).toBeInViewport();
  });
});
