import { expect, test } from "@playwright/test";

import { hourlyPrebill } from "./prebill-fixture";
import { signIn } from "./sign-in";

/**
 * Edit Total (docs/specs/prebill-review.md §3.5, §3.8.6, §3.8.7; prebill-review-ux-v2 §2.2, §5.3): the Faturista, who may lower
 * totals, opens the matter's Mais › Editar total do caso…, previews R$ 400,00 for a matter of two 1-hour entries at R$ 400,00 (each
 * goes to half an hour: 30 minutes is a whole number of any usual Billing Increment, so the total lands on the target), applies it,
 * sees the confirmation with Desfazer and undoes it: both entries are back to an hour. The dialogs of the matter and of the
 * whole Pre-bill open with the current total already shown (owner, 2026-12-05), and someone who can't edit totals reads why from
 * the header button without hovering. An hourly arrangement set up through the API
 * with an administrator's session, in March 2025, with unique names. Synthetic data only.
 */
test("the Faturista lowers a matter's total with a preview, applies it and undoes it", async ({ browser, page }) => {
  test.setTimeout(150_000);
  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  const { prebillId, matterId } = await hourlyPrebill(admin);
  await admin.close();

  await signIn(page, "diego.billing");
  await page.goto(`/prebills/${prebillId}/matters/${matterId}`);
  const lines = page.getByTestId("prebill-line");
  await expect(lines).toHaveCount(2);
  await expect(lines.first().getByTestId("line-minutes")).toHaveText("1,00");

  // Mais › Editar total do caso…
  await page.getByTestId("section-more").click();
  await page.getByTestId("section-edit-total").click();
  const dialog = page.getByRole("dialog", { name: /Editar total do caso/ });
  await expect(dialog).toBeVisible();
  // It opens with the current total, read from the stored totals before anything is typed, and says what changes for a matter.
  await expect(dialog.getByTestId("edit-total-current")).toContainText("800,00");
  await expect(dialog).toContainText("todos os lançamentos de horas do caso");

  // Applying needs a preview of the amount typed: disabled until then.
  await expect(dialog.getByTestId("edit-total-apply")).toBeDisabled();
  await dialog.getByTestId("edit-total-target").fill("400,00");
  await dialog.getByTestId("edit-total-calculate").click();
  await expect(dialog.getByTestId("edit-total-residue")).toContainText("Total obtido = alvo");
  await expect(dialog.getByTestId("edit-total-residue")).toContainText("400,00");
  await expect(dialog.getByTestId("edit-total-change")).toHaveCount(2);
  await expect(dialog.getByTestId("edit-total-change").first()).toContainText("1:00 → 0:30");
  await expect(dialog.getByTestId("edit-total-current")).toContainText("800,00");

  await dialog.getByTestId("edit-total-apply").click();
  await expect(dialog).toBeHidden();
  const message = page.getByTestId("workspace-message");
  await expect(message).toContainText("Total ajustado");
  await expect(message).toContainText("800,00");
  await expect(message).toContainText("400,00");
  await expect(lines.first().getByTestId("line-minutes")).toHaveText("0,50");
  await expect(lines.nth(1).getByTestId("line-minutes")).toHaveText("0,50");

  // Desfazer puts both entries back to an hour.
  await page.getByTestId("workspace-undo-act").click();
  await expect(message).toContainText("Ajuste de total desfeito");
  await expect(lines.first().getByTestId("line-minutes")).toHaveText("1,00");
  await expect(lines.nth(1).getByTestId("line-minutes")).toHaveText("1,00");

  // The whole Pre-bill (2 lines here, so available) opens with its current total too.
  await page.getByTestId("prebill-edit-total").click();
  const whole = page.getByRole("dialog", { name: /Editar total da pré-fatura/ });
  await expect(whole.getByTestId("edit-total-current")).toContainText("800,00");
  await expect(whole).toContainText("todos os lançamentos de horas de todos os casos");
  await whole.getByRole("button", { name: "Cancelar" }).click();
  await expect(whole).toBeHidden();

  // Someone who sees the Pre-bill but can't edit totals (the Administrador financeiro): the header button stays focusable, says why
  // to screen readers, and Enter opens the reason in a popover named after the button; Esc closes it and focus goes back.
  const finance = await browser.newPage();
  await signIn(finance, "fabio.finance");
  await finance.goto(`/prebills/${prebillId}/matters/${matterId}`);
  const locked = finance.getByTestId("prebill-edit-total");
  await expect(locked).toHaveAttribute("aria-disabled", "true");
  await expect(locked).toHaveAccessibleDescription(/\S/);
  await locked.focus();
  await finance.keyboard.press("Enter");
  const why = finance.getByRole("dialog", { name: /Editar total/ });
  await expect(why).toBeVisible();
  await expect(why).toHaveAttribute("data-testid", "prebill-edit-total-why");
  await expect(why).not.toBeEmpty();
  await finance.keyboard.press("Escape");
  await expect(why).toBeHidden();
  await expect(locked).toBeFocused();
  await finance.close();
});
