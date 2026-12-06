import { expect, test } from "@playwright/test";

import { issuedDraft } from "./prebill-fixture";
import { signIn } from "./sign-in";

// docs/specs/invoices.md §3.4.5 (plan step 4b-2): an issued Invoice shows on the Faturas list and opens its page from the Pre-bill;
// the Pre-bills list's Encaminhadas tab offers the bulk issue. Synthetic data only.
test.describe("Invoices", () => {
  test.setTimeout(240_000); // the worker generates the Pre-bill and issues its Invoice

  test("Ana finds the issued invoice on the Faturas list and opens it from its pre-bill", async ({ page }) => {
    await signIn(page, "ana.admin");
    const { prebillId, invoiceId } = await issuedDraft(page, { document: "invoice" });
    await page.goto(`/prebills/${prebillId}`);
    await expect(page.getByTestId("prebill-state")).toHaveText("Faturada");
    await page.getByTestId("prebill-invoices").getByRole("link").first().click();
    await expect(page).toHaveURL(new RegExp(`/invoices/${invoiceId}$`));
    await expect(page.getByTestId("invoice-state")).toHaveText("Emitida");

    await page.goto("/invoices?sort=-number");
    await expect(page.getByRole("tab", { name: /Emitidas/ })).toBeVisible();
    await expect(page.locator(`a[href="/invoices/${invoiceId}"]`)).toBeVisible();
    await expect(page.getByTestId("invoices-total").first()).toBeVisible();
  });

  // docs/specs/invoices.md §3.7.5 (plan step 7): Reemitir from the Invoice page, then Cancelar e corrigir; each after its dialog.
  test("Ana reissues an invoice, then cancels it to correct the pre-bill", async ({ page }) => {
    await signIn(page, "ana.admin");
    const { prebillId, invoiceId } = await issuedDraft(page, { document: "invoice" });
    await page.goto(`/invoices/${invoiceId}`);
    // The actions wait until the pre-bill's entries are marked billed (a few seconds in the worker).
    await expect(async () => {
      await page.reload();
      await expect(page.getByTestId("invoice-reissue")).toBeEnabled({ timeout: 2_000 });
    }).toPass({ timeout: 120_000 });

    await page.getByTestId("invoice-reissue").click();
    const reissue = page.getByRole("dialog");
    await reissue.getByLabel("Motivo").fill("Endereço novo do pagador");
    await reissue.getByRole("button", { name: "Reemitir" }).click();
    await expect(page).not.toHaveURL(new RegExp(`/invoices/${invoiceId}$`));
    await expect(page.getByTestId("invoice-replaces")).toBeVisible();
    await expect(page.getByTestId("invoice-state")).toHaveText("Emitida");

    await page.getByTestId("invoice-cancel-correct").click();
    const cancel = page.getByRole("dialog");
    await cancel.getByLabel("Motivo").fill("Valor errado");
    await cancel.getByLabel("O que corrigir").fill("Rever a parcela");
    await cancel.getByRole("button", { name: "Cancelar e corrigir" }).click();
    await expect(page.getByTestId("invoice-banner")).toHaveText("Faturas canceladas. A pré-fatura voltou para ajuste.");
    await expect(page.getByTestId("invoice-state")).toHaveText("Cancelada");
    await page.goto(`/prebills/${prebillId}`);
    await expect(page.getByTestId("prebill-issue")).toContainText("Rever a parcela");
  });

  test("the Encaminhadas tab offers the bulk issue with the counts of each document", async ({ page }) => {
    await signIn(page, "ana.admin");
    await issuedDraft(page, { document: "invoice", issue: false });
    await page.goto("/prebills?state=Forwarded");
    await page.getByTestId("prebills-bulk-issue").click();
    const dialog = page.getByRole("dialog");
    await expect(dialog.getByText(/Faturas: \d+ pré-fatura\(s\) encaminhada\(s\) para faturar/)).toBeVisible();
    await expect(dialog.getByTestId("prebills-bulk-issue-confirm")).toBeEnabled();
    await dialog.getByRole("button", { name: "Voltar" }).click();
  });
});
