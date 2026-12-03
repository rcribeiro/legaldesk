import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

/**
 * The demo Users are shared by parallel specs: these tests start from the default menu (expanded, every area open)
 * whatever the real preferences say, and never write the menu's preferences to the server.
 */
const saved: string[] = [];
test.beforeEach(async ({ page }) => {
  saved.length = 0;
  await page.route("**/api/me/preferences", async (route) => {
    if (route.request().method() !== "GET") return route.fallback();
    const response = await route.fetch();
    const values = (await response.json()) as Record<string, string>;
    for (const name of Object.keys(values)) if (name.startsWith("shell.")) delete values[name];
    await route.fulfill({ response, json: values });
  });
  await page.route("**/api/me/preferences/shell.*", async (route) => {
    const value = route.request().postDataJSON() as { value?: string } | null;
    saved.push(value?.value ?? "(removed)");
    await route.fulfill({ status: 204 });
  });
});

test("the header and the menu stay in place: only the content scrolls", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.getByRole("link", { name: "Profissionais", exact: true }).click();
  const heading = page.getByRole("heading", { name: "Profissionais", level: 1 });
  await expect(heading).toBeVisible();
  // Opening a page moves the focus to its title, for keyboard and screen-reader users.
  await expect(heading).toBeFocused();
  // The window itself never scrolls; <main> does.
  const height = page.viewportSize()!.height;
  expect(await page.evaluate("document.documentElement.scrollHeight")).toBeLessThanOrEqual(height + 1);
  await page.evaluate(`document.getElementById("main").scrollTo({ top: 100000 })`);
  await expect(page.getByRole("button", { name: "Ajuda" })).toBeInViewport();
  // The menu stays where it was (an item near its top; the menu scrolls on its own once it is longer than the window).
  await expect(page.getByRole("link", { name: "Profissionais", exact: true })).toBeInViewport();
});

test("the menu search finds a screen by its translated name, without accents (Ctrl+K)", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.keyboard.press("Control+k");
  await expect(page.getByRole("searchbox", { name: "Pesquisar no menu" })).toBeFocused();
  await page.keyboard.type("relatorio migracao");
  await expect(page.getByRole("link", { name: "Relatório de migração" })).toBeVisible();
  await expect(page.getByRole("link", { name: "Clientes" })).toHaveCount(0);
  await page.keyboard.press("Enter");
  await expect(page).toHaveURL(/\/migration-report$/);
});

test("the menu collapses to an icon rail, saved as the User's preference", async ({ page }) => {
  await signIn(page, "ana.admin");
  const nav = page.getByRole("complementary", { name: "Navegação principal" });
  await expect(nav).toHaveAttribute("data-state", "expanded");

  await page.getByRole("button", { name: "Recolher menu" }).click();
  await expect(nav).toHaveAttribute("data-state", "rail");
  expect(saved).toEqual(["rail"]);
  // On the rail, an area's icon opens its items.
  await nav.getByRole("button", { name: "Jurídico" }).click();
  await page.getByRole("menuitem", { name: "Casos" }).click();
  await expect(page).toHaveURL(/\/matters$/);

  await page.getByRole("button", { name: "Expandir menu" }).click();
  await expect(nav).toHaveAttribute("data-state", "expanded");
  expect(saved).toEqual(["rail", "expanded"]);
});

test.describe("on a phone", () => {
  test.use({ viewport: { width: 390, height: 800 } });

  test("the menu is a drawer that closes after choosing a screen", async ({ page }) => {
    await signIn(page, "bruno.lawyer");
    const clients = page.getByRole("link", { name: "Clientes" });
    const toggle = page.getByRole("button", { name: "Abrir menu" });
    await expect(clients).toBeHidden();
    await toggle.click();
    // The drawer takes the focus to its search; Escape closes it and gives the focus back to the menu button.
    await expect(page.getByRole("searchbox", { name: "Pesquisar no menu" })).toBeFocused();
    await page.keyboard.press("Escape");
    await expect(clients).toBeHidden();
    await expect(toggle).toBeFocused();

    // Ctrl+K opens it too.
    await page.keyboard.press("Control+k");
    await expect(page.getByRole("searchbox", { name: "Pesquisar no menu" })).toBeFocused();
    await clients.click();
    await expect(page).toHaveURL(/\/clients$/);
    await expect(clients).toBeHidden();
  });

  test("every header action stays on screen, with no sideways scroll", async ({ page }) => {
    // A lawyer has the most header actions: New, Timer, notifications, help and the account menu.
    await signIn(page, "bruno.lawyer");
    await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
    for (const action of [
      page.getByRole("button", { name: "Abrir menu" }),
      page.locator("[data-tour='timer-button']"),
      page.locator("[data-tour='notification-bell']"),
      page.getByRole("button", { name: "Ajuda" }),
      page.getByTestId("account-menu"),
    ]) {
      await expect(action).toBeInViewport({ ratio: 1 });
    }
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);

    await page.getByRole("button", { name: "Ajuda" }).click();
    await expect(page.getByTestId("help-panel")).toBeVisible();
    await page.keyboard.press("Escape");

    // The Active Profile moves into the account menu.
    await page.getByTestId("account-menu").click();
    await expect(page.getByTestId("profile-switcher").getByRole("button")).toContainText("Advogado");
  });
});
