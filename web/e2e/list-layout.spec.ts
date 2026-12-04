import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

/**
 * The top of a list page as a coordinator sees it (docs/ux/reference-patterns.md; Coordenador: reviews his Matters on Pre-bills, generates none and
 * sees no amounts; an Advogado has no Pré-faturas menu since the owner decision of 2026-12-04): the page's title, focused after a move by keyboard,
 * has no focus ring around it; the disabled "Gerar pré-faturas" says why next to it and to screen readers; what the Profile hides
 * shows in a notice, not as loose small text; and the filter controls line up whether or not they have help. Synthetic data only.
 */
test.use({ viewport: { width: 1366, height: 768 } });

test("Lucas reaches Pré-faturas by keyboard: no ring on its title, a reasoned disabled action, a notice and aligned filters", async ({
  page,
}) => {
  await signIn(page, "lucas.coordinator");
  // A move by keyboard (menu search, Enter opens the first result) puts focus on the new page's title, as the shell does.
  await page.keyboard.press("Control+k");
  const menuSearch = page.getByPlaceholder("Pesquisar no menu");
  await expect(menuSearch).toBeFocused();
  await menuSearch.fill("Pré-faturas");
  await menuSearch.press("Enter");
  await expect(page).toHaveURL(/\/prebills$/);
  const heading = page.getByRole("heading", { level: 1, name: "Pré-faturas" });
  await expect(heading).toBeFocused();
  expect(await heading.evaluate((h) => getComputedStyle(h).outlineStyle)).toBe("none");

  const generate = page.getByRole("button", { name: "Gerar pré-faturas" });
  await expect(generate).toBeDisabled();
  await expect(generate).toHaveAccessibleDescription("Seu perfil não permite gerar pré-faturas");
  await expect(page.getByText("Seu perfil não permite gerar pré-faturas", { exact: true })).toBeVisible();

  const notice = page.getByTestId("prebills-amounts-hidden");
  await expect(notice).toHaveRole("note");
  await expect(notice).toContainText("Seu perfil não permite ver valores");

  // Every filter has its label above; the help of "Período até" is behind its (i), so the boxes share one line.
  const client = page.getByLabel("Cliente", { exact: true });
  const feesTo = page.getByLabel("Período até", { exact: true });
  await expect(client).toBeVisible();
  await expect(feesTo).toBeVisible();
  const [a, b] = [await client.boundingBox(), await feesTo.boundingBox()];
  expect(Math.abs(a!.y - b!.y)).toBeLessThanOrEqual(1);
  await expect(feesTo).toHaveAccessibleDescription(/período de honorários termina nesta data/);
});
