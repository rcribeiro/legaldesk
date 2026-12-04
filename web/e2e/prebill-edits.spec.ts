import { expect, test } from "@playwright/test";

import { hourlyPrebill } from "./prebill-fixture";
import { signIn } from "./sign-in";

/**
 * Review edits on a Pre-bill's lines (docs/specs/prebill-review.md §3.4, §3.15, plan step 8; prebill-review-ux-v2 §4): the Faturista
 * cuts an hour to half an hour in its cell (the banner shows the matter's amount before and after, the line is marked changed), marks it non-billable with N
 * (struck through, out of the totals), and puts it back with *Voltar ao original*. An hourly arrangement set up through the API with
 * an administrator's session, in March 2025, with unique names. Synthetic data only.
 */
test("the Faturista edits a line's time in place, marks it non-billable from the keyboard and restores it", async ({
  browser,
  page,
}) => {
  test.setTimeout(150_000);
  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  const { prebillId, matterId } = await hourlyPrebill(admin);
  await admin.close();

  await signIn(page, "diego.billing");
  await page.goto(`/prebills/${prebillId}/matters/${matterId}`);
  const lines = page.getByTestId("prebill-line");
  await expect(lines).toHaveCount(2);
  const first = lines.first();

  // The time in its cell (a double-click opens it): 1:00 → 0:30. The matter goes from R$ 800,00 to R$ 600,00 and the line says
  // it was changed.
  await first.locator("[data-column='billable']").dblclick();
  await page.getByRole("textbox", { name: /Tempo revisado/ }).fill("0:30");
  await page.keyboard.press("Enter");
  const message = page.getByTestId("lines-message");
  await expect(message).toContainText("Tempo revisado (cobrado) salvo");
  await expect(message).toContainText("800,00");
  await expect(message).toContainText("600,00");
  await expect(first.getByTestId("line-edited")).toBeVisible();

  // N on the focused line (Enter went a row down: a click brings the focus back): non-billable, kept on the list struck through.
  await first.locator("[data-column='situation']").click();
  await page.keyboard.press("n");
  await expect(message).toContainText("Marcar como não cobrável salvo em 1 lançamento(s)");
  await expect(first).toHaveAttribute("data-state", "NonBillable");
  await expect(first).toContainText("Não cobrável");

  // Voltar ao original: billable again, one hour again.
  await page.getByTestId("line-more").click();
  await page.getByTestId("line-restore-original").click();
  await expect(message).toContainText("Voltar ao original salvo em 1 lançamento(s)");
  await expect(first).toHaveAttribute("data-state", "Billable");
  await expect(first.getByTestId("line-minutes")).toHaveText("1,00");
  // Every field is back: the line no longer says it was changed, also after reading the section again.
  await expect(first.getByTestId("line-edited")).toHaveCount(0);
  await page.reload();
  await expect(lines.first().getByTestId("line-minutes")).toHaveText("1,00");
  await expect(page.getByTestId("line-edited")).toHaveCount(0);
});
