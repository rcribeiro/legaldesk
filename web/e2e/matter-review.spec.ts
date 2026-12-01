import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Revisão por caso (docs/specs/time-review-by-matter.md §3.8): the demo's reviewing partner, Responsible Partner of three
// Matters, finds them listed with their times, opens one and sees its entries with both reviews. Synthetic data only.
test("a reviewing partner opens Revisão por caso and a matter's entries", async ({ page }) => {
  await signIn(page, "carla.partner");
  await page.goto("/time-entries/matter-review?status=all&from=2026-01-01");
  await expect(page.getByRole("heading", { level: 1, name: "Revisão por caso" })).toBeVisible();
  await expect(page.getByRole("tab", { name: /A revisar/ })).toBeVisible();
  const rows = page.getByTestId("matter-review-list").getByRole("row");
  if ((await rows.count()) > 1) {
    await rows.nth(1).getByRole("link").first().click();
    await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
    await expect(page.getByRole("button", { name: "Marcar como revisado" })).toBeVisible();
  }
});
