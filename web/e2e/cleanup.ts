import { expect, type Page } from "@playwright/test";

// The demo Tenant is shared and kept between runs, so a spec closes or deactivates what it creates, also when it fails:
// `const cleanup = cleanupStack();` ... `cleanup.add(() => closeRecord(page, url))` right after creating ... `finally { await cleanup.run(); }`.
// Steps run last-in-first-out (a Matter is closed before its Client) and every one runs even if another fails; the first error is rethrown.
export function cleanupStack() {
  const steps: Array<() => Promise<void>> = [];
  return {
    add(step: () => Promise<void>) {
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
      if (errors.length > 0) throw errors[0];
    },
  };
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

/** Registers the record open on the page (a Client or a Matter just saved) to be closed by `cleanup.run()`. */
export function closeLater(cleanup: ReturnType<typeof cleanupStack>, page: Page) {
  const url = page.url();
  cleanup.add(() => closeRecord(page, url));
}

/**
 * Deactivates the row whose `field` (code by default) equals `code` in a list page that has that filter and an "Ações" menu item (Inativar by default), for the
 * reference data a spec creates (Categories, Rate Tables, ...).
 */
export async function deactivateFromList(
  page: Page,
  path: string,
  code: string,
  menuItem = "Inativar",
  field = "code",
) {
  await page.goto(`${path}?f=${encodeURIComponent(`${field}:eq:${code}`)}`);
  const row = page.getByRole("row").filter({ hasText: code });
  await row.getByRole("button", { name: "Ações" }).click();
  await page.getByRole("menuitem", { name: menuItem, exact: true }).click();
  await expect(row).toContainText(/Inativ/);
}

/** Deactivates a Professional (found by its initials, opened by its person's name) with a reason, like the screen asks. */
export async function deactivateProfessional(page: Page, initials: string, name: string) {
  await page.goto("/professionals");
  const search = page.getByRole("main").getByRole("searchbox");
  await search.fill(initials);
  await search.press("Enter");
  await page.getByRole("link", { name }).click();
  await page.getByRole("button", { name: "Inativar" }).click();
  await page.getByRole("textbox", { name: "Motivo" }).fill("Limpeza do teste e2e");
  await page.getByRole("button", { name: "Confirmar" }).click();
  await expect(page.getByTestId("professional-status")).toHaveText("Inativo");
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
  await page.waitForLoadState("networkidle");
  const link = page.getByRole("link", { name });
  if ((await link.count()) === 0) return;
  await link.click();
  await expect(page.getByRole("checkbox", { name: "Ativo" })).toBeVisible();
  await deactivateWorkGroup(page, new URL(page.url()).pathname);
}
