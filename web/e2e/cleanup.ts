import { expect, type Page, test as base } from "@playwright/test";

export { expect };

/** The records a test creates in the shared demo Tenant, to close or deactivate when it ends. */
export type Cleanup = {
  /** Registers a step right after the record exists. Steps run last-in-first-out (a Matter is closed before its Client). */
  add(step: () => Promise<void>): void;
  /** Runs every step, also after one fails, then throws one error naming all the failures. */
  run(): Promise<void>;
};

export function cleanupStack(): Cleanup {
  const steps: Array<() => Promise<void>> = [];
  return {
    add(step) {
      steps.unshift(step);
    },
    async run() {
      const errors: unknown[] = [];
      for (const step of steps) {
        try {
          await step();
        } catch (error) {
          errors.push(error);
        }
      }
      if (errors.length > 0) {
        const lines = errors.map((e) => (e instanceof Error ? e.message.split("\n")[0] : String(e)));
        throw new Error(`${errors.length} cleanup step(s) failed: ${lines.join(" | ")}`, { cause: errors });
      }
    },
  };
}

/**
 * The `test` of the specs that create records: it adds a `cleanup` fixture. Playwright tears the fixture down after the test,
 * also when it fails or times out, with its own timeout, and reports a teardown error apart from the test's error.
 *
 *   test("...", async ({ page, cleanup }) => { ...; cleanup.add(() => closeRecord(page, url)); });
 */
export const test = base.extend<{ cleanup: Cleanup }>({
  cleanup: [
    // Playwright needs the destructured first argument (it reads the fixtures a fixture uses); `page` keeps the page alive for the steps.
    async ({ page }, use) => {
      void page;
      const cleanup = cleanupStack();
      await use(cleanup);
      await cleanup.run();
    },
    { timeout: 60_000 },
  ],
});

/** A list page has loaded when its result count has text (the count is empty while loading). */
async function listLoaded(page: Page) {
  await expect(page.getByTestId("result-count")).not.toHaveText("");
}

/** Closes the Client or Matter at `url` through its "Encerrar" action (a reason is required); does nothing if it is already closed. */
export async function closeRecord(page: Page, url: string) {
  await page.goto(url);
  const status = page.getByTestId(/^(client|matter)-status$/);
  await expect(status).toBeVisible();
  if ((await status.textContent())?.includes("Encerrado")) return;
  await page.getByRole("button", { name: "Encerrar", exact: true }).click();
  await page.getByRole("textbox", { name: /Motivo/ }).fill("Limpeza do teste e2e");
  await page.getByRole("button", { name: "Confirmar" }).click();
  await expect(status).toContainText("Encerrado");
}

/** Registers the record open on the page (a Client or a Matter just saved) to be closed when the test ends. */
export function closeLater(cleanup: Cleanup, page: Page) {
  const url = page.url();
  cleanup.add(() => closeRecord(page, url));
}

/**
 * Deactivates the row whose `field` (code by default) equals `value` in a list page that has that filter and an "Ações" menu
 * with `menuItem` (Inativar by default), for the reference data a spec creates. Nothing to do if the row is gone (the list hides
 * inactive rows) or its menu has no such action (it is already inactive).
 */
export async function deactivateFromList(
  page: Page,
  path: string,
  value: string,
  menuItem = "Inativar",
  field = "code",
) {
  await page.goto(`${path}?f=${encodeURIComponent(`${field}:eq:${value}`)}`);
  await listLoaded(page);
  const row = page.getByRole("row").filter({ hasText: value });
  if ((await row.count()) === 0) return;
  await row.getByRole("button", { name: "Ações" }).click();
  const item = page.getByRole("menuitem", { name: menuItem, exact: true });
  if ((await item.count()) === 0) {
    await page.keyboard.press("Escape");
    return;
  }
  await item.click();
  // Done when the row shows it is inactive, or the list no longer shows it.
  await expect.poll(async () => (await row.count()) === 0 || /Inativ/.test(await row.first().innerText())).toBe(true);
}

/** Deactivates a Professional (found by its initials, opened by its person's name) with a reason; nothing to do if it is gone or inactive. */
export async function deactivateProfessional(page: Page, initials: string, name: string) {
  await page.goto("/professionals");
  const search = page.getByRole("main").getByRole("searchbox");
  await search.fill(initials);
  await search.press("Enter");
  await listLoaded(page);
  const link = page.getByRole("link", { name });
  if ((await link.count()) === 0) return;
  await link.click();
  const status = page.getByTestId("professional-status");
  await expect(status).toBeVisible();
  if ((await status.textContent())?.includes("Inativo")) return;
  await page.getByRole("button", { name: "Inativar" }).click();
  await page.getByRole("textbox", { name: "Motivo" }).fill("Limpeza do teste e2e");
  await page.getByRole("button", { name: "Confirmar" }).click();
  await expect(status).toHaveText("Inativo");
}

/** Deactivates the Work Group open at `path` (after confirming), unless it is already inactive. */
export async function deactivateWorkGroup(page: Page, path: string) {
  await page.goto(path);
  const active = page.getByRole("checkbox", { name: "Ativo" });
  await expect(active).toBeVisible();
  if (!(await active.isChecked())) return;
  await active.uncheck();
  await page.getByRole("button", { name: "Salvar" }).click();
  await page.getByTestId("confirm-dialog").getByRole("button", { name: "Salvar e inativar" }).click();
  await expect(page.getByText(/Grupo .* salvo\./)).toBeVisible();
}

/** The same, finding the Work Group by its name on the list (the active tab); does nothing if it isn't there. */
export async function deactivateWorkGroupByName(page: Page, name: string) {
  await page.goto("/work-groups");
  const search = page.getByRole("searchbox", { name: "Buscar por nome" });
  await search.fill(name);
  await search.press("Enter");
  await listLoaded(page);
  const link = page.getByRole("link", { name });
  if ((await link.count()) === 0) return;
  await link.click();
  await deactivateWorkGroup(page, new URL(page.url()).pathname);
}
