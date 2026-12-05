import { expect, type Page, test } from "@playwright/test";

import { issuedDraft } from "./prebill-fixture";
import { accessToken, signIn } from "./sign-in";

/**
 * The eyeball test of 2026-12-05 (docs/specs/invoices.md §3.4.5 "Known refusals"): a Pre-bill's billing office shows on its header
 * and per Payor in the issue dialog; an office without an active Invoice series says so before the click, links to the series admin
 * filtered by it (the new series filled in), and the bulk issue previews the refusal; the Pre-bills list filters and sorts by number.
 * The office this spec creates is deactivated at the end, so it doesn't stay in the demo Tenant's pickers. Synthetic data only.
 */
test.describe("Billing office and series gaps", () => {
  test.setTimeout(240_000); // the worker generates the Pre-bills and issues

  async function api(page: Page) {
    const headers = { Authorization: `Bearer ${await accessToken(page)}` };
    return {
      async post(path: string, data: unknown) {
        const r = await page.request.post(path, { headers, data });
        expect(r.ok(), `${path}: ${r.status()} ${await r.text()}`).toBe(true);
        return (await r.json()) as Record<string, unknown>;
      },
      async put(path: string, data: unknown) {
        const r = await page.request.put(path, { headers, data });
        expect(r.ok(), `${path}: ${r.status()} ${await r.text()}`).toBe(true);
      },
      async get(path: string) {
        const r = await page.request.get(path, { headers });
        expect(r.ok(), `${path}: ${r.status()} ${await r.text()}`).toBe(true);
        return (await r.json()) as Record<string, unknown>;
      },
    };
  }

  test("an office without an invoice series is named before the issue, with the way to create it", async ({ page }) => {
    await signIn(page, "ana.admin");
    const call = await api(page);
    const stamp = String(Date.now() % 100_000_000);
    const code = `SG${stamp}`;
    const name = `Escritório sem série ${stamp}`;
    const office = await call.post("/api/reference-lists/offices", { code, name });
    const officeId = String(office.id);
    try {
      const { prebillId, number } = await issuedDraft(page, {
        document: "invoice",
        issue: false,
        officeId,
        series: false,
      });

      // The header names the billing office; the gap is said before the click and Emitir faturas says why it's disabled.
      await page.goto(`/prebills/${prebillId}`);
      await expect(page.getByTestId("prebill-billing-office")).toContainText(code);
      const gaps = page.getByTestId("prebill-series-gaps");
      await expect(gaps).toContainText(`${code} · ${name}`);
      await expect(gaps).toContainText("não tem série ativa de faturas");
      await expect(page.getByTestId("prebill-issue-invoices-open")).toBeDisabled();

      // The bulk issue on the Encaminhadas tab, narrowed to this Pre-bill by its number, previews the refusal.
      await page.goto(`/prebills?state=Forwarded&number=${number}`);
      await expect(page.getByTestId("prebill-row")).toHaveCount(1);
      await page.getByTestId("prebills-bulk-issue").click();
      const dialog = page.getByRole("dialog");
      await dialog.getByRole("radio", { name: /Faturas:/ }).check();
      await expect(dialog.getByTestId("prebills-bulk-issue-check")).toContainText("0 de 1 pré-fatura(s)");
      const refusals = dialog.getByTestId("prebills-bulk-issue-refusals");
      await expect(refusals).toContainText(code);
      await expect(refusals.getByRole("link", { name: `Pré-fatura ${number}` })).toBeVisible();
      await expect(dialog.getByTestId("prebills-bulk-issue-confirm")).toBeDisabled();
      await expect(dialog).not.toContainText(/\{\w+\}/); // every text has its values (the "{count}" of the eyeball test)
      await dialog.getByRole("button", { name: "Voltar" }).click();

      // The link opens the series admin filtered by the office, the new Invoice series filled in for it.
      await page.goto(`/prebills/${prebillId}`);
      await page.getByTestId("prebill-series-gaps").getByTestId("series-gap-link").click();
      await expect(page).toHaveURL(new RegExp(`/invoice-series\\?office=${officeId}&document=Invoice`));
      const filter = page.getByTestId("invoice-series-office-filter");
      await expect(filter).toContainText(code);
      await expect(filter).toContainText("não tem série ativa");
      await expect(page.locator("#series-office")).toHaveValue(officeId);
      await filter.getByRole("button", { name: "Mostrar todos os escritórios" }).click();
      await expect(filter).toHaveCount(0);
    } finally {
      const entry = await call.get(`/api/reference-lists/offices/${officeId}`);
      await call.put(`/api/reference-lists/offices/${officeId}`, { ...entry, active: false });
    }
  });

  test("the issue dialog shows each payor's office", async ({ page }) => {
    await signIn(page, "ana.admin");
    const { prebillId } = await issuedDraft(page, { document: "invoice", issue: false });
    await page.goto(`/prebills/${prebillId}`);
    await expect(page.getByTestId("prebill-billing-office")).toContainText("SP-DEMO");
    await expect(page.getByTestId("prebill-series-gaps")).toHaveCount(0);
    await page.getByTestId("prebill-issue-invoices-open").click();
    await expect(page.getByRole("dialog").getByTestId("prebill-issue-office-1")).toContainText("SP-DEMO");
  });

  test("the pre-bills list filters by a number or range and sorts by number", async ({ page }) => {
    await signIn(page, "ana.admin");
    await page.goto("/prebills?state=All");
    const filter = page.getByTestId("prebills-number-filter");
    await filter.fill("abc");
    await expect(page.getByText("Digite um número ou uma faixa, como 90-120.")).toBeVisible();
    await filter.fill("1-999999");
    await filter.press("Enter");
    await expect(page).toHaveURL(/number=1-999999/);
    await expect(page.getByTestId("prebills-chip-number")).toContainText("Número: 1-999999");

    await page.getByRole("columnheader", { name: "Número" }).getByRole("button").click();
    await expect(page).toHaveURL(/sort=number/);
    const numbers = async () =>
      (await page.locator("[data-testid=prebill-row] td:first-child").allInnerTexts()).map((t) =>
        Number(t.replace(/\D/g, "")),
      );
    await expect.poll(async () => (await numbers()).length).toBeGreaterThan(1);
    const ascending = await numbers();
    expect(ascending).toEqual([...ascending].sort((a, b) => a - b));
    await page.getByRole("columnheader", { name: "Número" }).getByRole("button").click();
    await expect(page).toHaveURL(/sort=-number/);
    await expect.poll(async () => (await numbers())[0]).toBeGreaterThanOrEqual(ascending.at(-1)!);
  });
});
