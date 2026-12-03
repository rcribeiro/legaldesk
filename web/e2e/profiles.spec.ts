import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Profiles (ADR-0036). Nobody switches profile here: the Active Profile is stored per User and other specs run in parallel
// as the same demo Users.

test("a lawyer acts with their Profile and has no Tenant Admin areas", async ({ page }) => {
  await signIn(page, "bruno.lawyer");
  await expect(page.getByTestId("profile-switcher").getByRole("button")).toContainText("Advogado");
  await expect(page.getByRole("link", { name: "Perfis" })).toHaveCount(0);
  await page.getByTestId("profile-switcher").getByRole("button").click();
  await expect(page.getByRole("menuitem", { name: "Advogado" })).toBeVisible();
  await expect(page.getByRole("menuitem", { name: "Gerenciar perfis" })).toHaveCount(0);
  await page.keyboard.press("Escape");

  // By default only the billing Profiles register Clients and Matters (ADR-0036 §8 amendment): the lawyer consults them.
  await page.getByRole("link", { name: "Clientes" }).click();
  await expect(page.getByRole("heading", { name: "Clientes", level: 1 })).toBeVisible();
  await expect(page.getByRole("link", { name: "Novo cliente" })).toHaveCount(0);
});

test("a Tenant Admin keeps Profiles and their Permissions, and every change shows in the history", async ({ page }) => {
  await signIn(page, "ana.admin");
  await expect(page.getByTestId("profile-switcher").getByRole("button")).toContainText("Administrador");
  await page.getByRole("link", { name: "Perfis" }).click();

  // The built-in Profiles; the Administrator can't be deleted.
  await expect(page.getByTestId("profile-row-administrator")).toContainText("Do sistema");
  await expect(page.getByTestId("profile-row-lawyer")).toContainText("Padrão");
  await expect(page.getByTestId("profile-row-billing-clerk")).toBeVisible();

  // A new Profile with one exemption.
  const name = `Revisor E2E ${Date.now()}`;
  await page.getByRole("link", { name: "Novo perfil" }).click();
  await page.getByLabel("Nome").fill(name);
  await page.getByRole("checkbox", { name: "Ver as horas de todos os profissionais" }).check();
  await page.getByRole("checkbox", { name: "Pode lançar em caso encerrado" }).check();
  await page.getByRole("button", { name: "Salvar" }).click();
  // Saving stays on the record (docs/ux/reference-patterns.md, "Record pages").
  await expect(page).toHaveURL(/\/profiles\/[0-9a-f-]{36}$/);
  await expect(page.getByTestId("save-bar-status")).toContainText("Tudo salvo às");
  await page.getByRole("link", { name: "Voltar aos perfis" }).click();
  const row = page.getByRole("row", { name: new RegExp(name) });
  await expect(row).toContainText("2");

  // The demo Users and their Profiles.
  await page.getByRole("tab", { name: "Usuários" }).click();
  await expect(page.getByTestId("user-row-ana.admin")).toContainText("Administrador");
  await expect(page.getByTestId("user-row-bruno.lawyer")).toContainText("Advogado");

  // The history names the exemption by its label.
  await page.getByRole("tab", { name: "Histórico" }).click();
  await expect(page.getByRole("row", { name: new RegExp(name) }).first()).toContainText(
    "+Pode lançar em caso encerrado",
  );

  // Delete the Profile nobody holds.
  await page.getByRole("tab", { name: "Perfis" }).click();
  await page
    .getByRole("row", { name: new RegExp(name) })
    .getByRole("button")
    .click();
  await page.getByRole("menuitem", { name: "Excluir" }).click();
  // The design system's confirmation, never the browser's: titled, focus on Cancelar, Excluir in the danger colour.
  const confirm = page.getByRole("alertdialog", { name: `Excluir o perfil ${name}?` });
  await expect(confirm).toContainText("Esta ação não pode ser desfeita.");
  await expect(confirm.getByRole("button", { name: "Cancelar" })).toBeFocused();
  await confirm.getByRole("button", { name: "Excluir" }).click();
  await expect(confirm).toBeHidden();
  await expect(page.getByRole("status")).toContainText(`Perfil ${name} excluído.`);
});
