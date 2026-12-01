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

// docs/specs/timesheet-productivity.md §3.3: each User sets the missing time reminder's time and the team digest.
test("a user sets the missing time reminder's time and the team digest", async ({ page }) => {
  await signIn(page, "bruno.lawyer");
  await page.goto("/preferences/notifications");
  const section = page.locator("[data-tour='reminder-preferences']");
  await expect(section.getByRole("heading", { name: "Lembrete de horas" })).toBeVisible();
  const time = section.getByLabel("Horário do lembrete");
  await time.fill("18:15");
  await time.blur();
  await section.getByRole("combobox", { name: "Resumo da minha equipe" }).selectOption("weekly");
  await page.reload();
  await expect(page.locator("[data-tour='reminder-preferences']").getByLabel("Horário do lembrete")).toHaveValue(
    "18:15",
  );
  await expect(page.getByRole("combobox", { name: "Resumo da minha equipe" })).toHaveValue("weekly");
  // Back to the defaults, so the shared demo User keeps them.
  await page.getByRole("combobox", { name: "Resumo da minha equipe" }).selectOption("daily");
  await page.locator("[data-tour='reminder-preferences']").getByLabel("Horário do lembrete").fill("17:30");
  await page.locator("[data-tour='reminder-preferences']").getByLabel("Horário do lembrete").blur();
});
