import { expect, test, type Page } from "@playwright/test";

import { signIn } from "./sign-in";

/**
 * Record pages (docs/ux/reference-patterns.md, "Record pages"), on the Profile editor: one scroll (the form), the save bar always
 * on screen with the count of changes and links to the fields to fix, Ctrl+S, the section jump with Alt+n and its marks,
 * Descartar and the leave guard, both asked with the design system's dialog. Synthetic data only.
 */

async function mainDoesNotScroll(page: Page) {
  const overflow = await page.evaluate(() => {
    const main = document.getElementById("main")!;
    return { y: main.scrollHeight - main.clientHeight, x: main.scrollWidth - main.clientWidth };
  });
  expect(overflow.y).toBeLessThanOrEqual(1);
  expect(overflow.x).toBeLessThanOrEqual(1);
}

test("a record page keeps the save bar on screen, jumps to sections and fields, and asks before losing changes", async ({
  page,
}) => {
  await page.setViewportSize({ width: 1366, height: 768 });
  await signIn(page, "ana.admin");
  await page.goto("/profiles/new");
  const bar = page.getByTestId("save-bar");
  const status = page.getByTestId("save-bar-status");
  const jump = page.getByTestId("section-jump");
  await expect(status).toHaveText("Nenhuma alteração");
  await expect(bar.getByRole("button", { name: "Salvar" })).toBeDisabled();
  await expect(jump.getByRole("link")).toHaveCount(6);
  await expect(page.getByTestId("record-summary")).toBeVisible();
  await mainDoesNotScroll(page);

  // A permission in the Horas section: one change, an amber dot on its section; the bar stays in view at the bottom.
  await page.getByRole("checkbox", { name: "Ver as horas de todos os profissionais" }).check();
  await expect(status).toHaveText("1 alteração não salva");
  await expect(jump.getByRole("link", { name: /Horas/ }).getByTestId("section-changed")).toBeVisible();
  await expect(bar).toBeInViewport();
  await mainDoesNotScroll(page);

  // Salvar without a name: nothing is sent, the bar links to the field, the section shows its error count, focus goes there.
  await page.keyboard.press("Control+s");
  await expect(page.getByLabel("Nome")).toBeFocused();
  await expect(page.getByTestId("save-bar-problems").getByRole("button", { name: "Nome" })).toBeVisible();
  await expect(jump.getByRole("link", { name: /Geral/ }).getByTestId("section-errors")).toHaveText(/^1/);
  await expect(page).toHaveURL(/\/profiles\/new$/);

  // Alt+5 jumps to the fifth section; the link to the field brings focus back to it.
  await page.keyboard.press("Alt+5");
  await expect(jump.getByRole("link", { name: /Horas/ })).toHaveAttribute("aria-current", "location");
  await page.getByTestId("save-bar-problems").getByRole("button", { name: "Nome" }).click();
  await expect(page.getByLabel("Nome")).toBeFocused();

  // Typing a name clears the problem; Ctrl+S saves and stays on the record.
  await page.getByLabel("Nome").fill(`Registro E2E ${Date.now()}`);
  await expect(page.getByTestId("save-bar-problems")).toHaveCount(0);
  await expect(status).toHaveText("2 alterações não salvas");
  await page.keyboard.press("Control+s");
  await expect(page).toHaveURL(/\/profiles\/[0-9a-f-]{36}$/);
  await expect(status).toContainText("Tudo salvo às");

  // A change, then leaving: asked first; "Continuar editando" keeps the page.
  await page.getByRole("textbox", { name: "Descrição" }).fill("Perfil do teste de página de registro");
  await expect(status).toHaveText("1 alteração não salva");
  await page.getByRole("link", { name: "Voltar aos perfis" }).click();
  const leave = page.getByRole("alertdialog", { name: "Sair sem salvar?" });
  await expect(leave.getByRole("button", { name: "Continuar editando" })).toBeFocused();
  await leave.getByRole("button", { name: "Continuar editando" }).click();
  await expect(page).toHaveURL(/\/profiles\/[0-9a-f-]{36}$/);

  // Descartar asks, then puts the saved value back; leaving is then free.
  await bar.getByRole("button", { name: "Descartar" }).click();
  const discard = page.getByRole("alertdialog", { name: "Descartar 1 alteração?" });
  await discard.getByRole("button", { name: "Descartar" }).click();
  await expect(page.getByRole("textbox", { name: "Descrição" })).toHaveValue("");
  await expect(status).toContainText("Tudo salvo às");
  await page.getByRole("link", { name: "Voltar aos perfis" }).click();
  await expect(page).toHaveURL(/\/profiles$/);
});

test("at phone width the sections are a strip above the form and the save bar stays on screen", async ({ page }) => {
  await page.setViewportSize({ width: 390, height: 844 });
  await signIn(page, "ana.admin");
  await page.goto("/profiles/new");
  const jump = page.getByTestId("section-jump");
  const form = page.getByTestId("record-form");
  await expect(jump).toBeVisible();
  const [jumpBox, formBox] = [await jump.boundingBox(), await form.boundingBox()];
  expect(jumpBox!.y + jumpBox!.height).toBeLessThanOrEqual(formBox!.y + 1);
  await expect(page.getByTestId("record-summary")).toBeHidden();

  await page.getByRole("checkbox", { name: "Pode lançar em caso encerrado" }).check();
  await expect(page.getByTestId("save-bar")).toBeInViewport();
  await expect(page.getByTestId("save-bar").getByRole("button", { name: "Salvar" })).toBeEnabled();
  await mainDoesNotScroll(page);
});
