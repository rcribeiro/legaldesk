import { expect, test } from "@playwright/test";

import { issuedDraft } from "./prebill-fixture";
import { signIn } from "./sign-in";

// docs/specs/invoices.md §3.4.2 (plan step 3a): a released Pre-bill issues its Draft Invoices from the dialog, the Draft is approved
// and its approval undone on its page, and *Cancelar minutas e ajustar* returns the Pre-bill for changes. Synthetic data only.
test.describe("Draft invoices", () => {
  test.setTimeout(240_000); // the worker generates the Pre-bill and issues its Draft Invoices

  test("Ana issues the draft invoices of a released pre-bill from the dialog and opens the draft", async ({ page }) => {
    await signIn(page, "ana.admin");
    const { prebillId } = await issuedDraft(page, { issue: false });
    await page.goto(`/prebills/${prebillId}`);
    await expect(page.getByTestId("prebill-state")).toHaveText("Encaminhada para minuta");
    await page.getByTestId("prebill-issue-open").click();
    const dialog = page.getByRole("dialog");
    await expect(dialog.getByRole("button", { name: /Emitir 1 minuta/ })).toBeEnabled();
    await dialog.getByRole("button", { name: /Emitir 1 minuta/ }).click();
    await expect(page.getByText(/Minutas emitidas: \d+/)).toBeVisible({ timeout: 60_000 });
    await expect(page.getByTestId("prebill-state")).toHaveText("Minuta emitida");
    await page.getByTestId("prebill-drafts").getByRole("link").first().click();
    await expect(page.getByTestId("draft-state")).toHaveText("Aguardando aprovação");
  });

  test("Ana records the client's approval, undoes it, then cancels the drafts to adjust the pre-bill", async ({
    page,
  }) => {
    await signIn(page, "ana.admin");
    const { prebillId, draftId } = await issuedDraft(page);
    await page.goto(`/draft-invoices/${draftId}`);
    await page.getByTestId("draft-approve").click();
    await page.getByRole("dialog").getByLabel("Quem aprovou no cliente").fill("Compras do cliente");
    await page.getByRole("dialog").getByRole("button", { name: "Registrar aprovação" }).click();
    await expect(page.getByText("Aprovação registrada.")).toBeVisible();
    await expect(page.getByTestId("draft-state")).toHaveText("Aprovada");

    await page.getByTestId("draft-undo-approval").click();
    await page.getByRole("dialog").getByLabel("Motivo").fill("Registrada por engano");
    await page.getByRole("dialog").getByRole("button", { name: "Desfazer aprovação" }).click();
    await expect(page.getByText("Aprovação desfeita.")).toBeVisible();
    await expect(page.getByTestId("draft-state")).toHaveText("Aguardando aprovação");

    await page.goto(`/prebills/${prebillId}`);
    await page.getByTestId("prebill-cancel-drafts").click();
    await page.getByRole("dialog").getByLabel("O que ajustar").fill("O cliente pediu outro vencimento");
    await page.getByRole("dialog").getByRole("button", { name: "Cancelar minutas e ajustar" }).click();
    await expect(page.getByText("Minutas canceladas; a pré-fatura está em ajuste.")).toBeVisible();
    await expect(page.getByTestId("prebill-state")).toHaveText("Em ajuste");
    await expect(page.getByText("Em ajuste: O cliente pediu outro vencimento")).toBeVisible();

    await page.getByTestId("prebill-return").click();
    await expect(page.getByText("Pré-fatura de volta à revisão.")).toBeVisible();
    await expect(page.getByTestId("prebill-state")).toHaveText(/Revisada/);
  });

  test("the Minutas list shows the draft under Aguardando aprovação", async ({ page }) => {
    await signIn(page, "ana.admin");
    const { clientName } = await issuedDraft(page);
    await page.goto("/draft-invoices");
    await expect(page.getByRole("heading", { name: "Minutas", level: 1 })).toBeVisible();
    await expect(page.getByTestId("draft-row").filter({ hasText: clientName }).first()).toBeVisible();
  });
});
