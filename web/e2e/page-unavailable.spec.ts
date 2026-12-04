import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// The signed-in User's Professional couldn't be read (network, 5xx): pages of one's own time say they couldn't open, never
// "not a Professional", and the help panel's disabled tour says the same.
test("a failed read of the User's Professional shows the failed state, not 'not a Professional'", async ({ page }) => {
  await page.route("**/api/professionals/me", (route) => route.fulfill({ status: 503, body: "" }));
  await signIn(page, "bruno.lawyer");
  await page.goto("/time-entries/shared");
  await expect(page.getByRole("heading", { level: 1, name: "Não foi possível abrir" })).toBeVisible();
  await expect(page.getByTestId("page-unavailable")).toHaveAttribute("data-reason", "failed");
  await expect(page.getByText("Você ainda não é um profissional")).toHaveCount(0);
  await page.getByRole("button", { name: "Ajuda" }).click();
  const play = page
    .getByTestId("help-panel")
    .getByRole("button", { name: /Ver o tour/ })
    .first();
  await expect(play).toBeDisabled();
  await expect(play).toHaveAccessibleDescription(/a página não pôde ser carregada/);
});

// A User with another Profile gets a direct "Trocar para …" on a page their Active Profile can't open.
test("the no-access state offers switching to the User's other Profiles", async ({ page }) => {
  await page.route("**/api/me/access", async (route) => {
    const response = await route.fetch();
    const access = await response.json();
    access.profiles = [
      ...access.profiles,
      { id: "00000000-0000-0000-0000-0000000000e2", name: "Perfil extra", builtInKey: null },
    ];
    await route.fulfill({ response, json: access });
  });
  await signIn(page, "bruno.lawyer");
  await page.goto("/settings");
  await expect(page.getByRole("heading", { level: 1, name: "Sem acesso" })).toBeVisible();
  await expect(
    page.getByTestId("page-unavailable").getByRole("button", { name: "Trocar para Perfil extra" }),
  ).toBeVisible();
});
