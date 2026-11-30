import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Notifications (ADR-0047 §10): the bell in the header and the notification preferences page.
test("the bell opens the latest notifications and links to the notification preferences", async ({ page }) => {
  await signIn(page, "bruno.lawyer");

  const bell = page.getByRole("button", { name: /^Notificações/ });
  await expect(bell).toBeVisible();
  await bell.click();
  const panel = page.getByRole("dialog", { name: "Notificações" });
  await expect(panel).toBeVisible();
  await panel.getByRole("link", { name: "Preferências de notificação" }).click();

  await expect(page.getByRole("heading", { name: "Preferências de notificação" })).toBeVisible();
  await expect(page).toHaveURL(/\/preferences\/notifications$/);
});
