import { expect, test, type Page } from "@playwright/test";

import { fixedFeeArrangement, generatedPrebill } from "./prebill-fixture";
import { signIn } from "./sign-in";

/**
 * One scroll level (docs/ux/reference-patterns.md): a data page fills the window under the header, only its region scrolls, and
 * the pager with the position ("1–25 de 70") is on screen without scrolling, at a laptop's 1366×768. Checked on the Pre-bills list
 * and on a Pre-bill's Matter section with its lines. Synthetic data only.
 */

/** The shell's <main> never scrolls on a data page: its content fits it. */
async function mainDoesNotScroll(page: Page) {
  const overflow = await page.evaluate(() => {
    const main = document.getElementById("main")!;
    return main.scrollHeight - main.clientHeight;
  });
  expect(overflow).toBeLessThanOrEqual(1);
}

test("the pager is on screen without scrolling on the Pre-bills list and on a Matter section", async ({
  browser,
  page,
}) => {
  await page.setViewportSize({ width: 1366, height: 768 });
  test.setTimeout(150_000);
  const admin = await browser.newPage();
  await signIn(admin, "ana.admin");
  const setup = await fixedFeeArrangement(admin);
  const prebillId = await generatedPrebill(admin, setup.arrangementId);
  await admin.close();

  await signIn(page, "diego.billing");
  await page.goto("/prebills?state=All");
  await expect(page.getByTestId("prebill-row").first()).toBeVisible();
  const position = page.getByTestId("pager-position");
  await expect(position).toHaveText(/^1–\d+ de [\d.]+$/);
  await expect(position).toBeInViewport();
  await mainDoesNotScroll(page);

  // The Pre-bill: Casos, its summary and the Matters scroll in one region; the tab's pager stays.
  await page.goto(`/prebills/${prebillId}?show=matters`);
  await expect(page.getByTestId("prebill-section")).toHaveCount(1);
  await expect(position).toHaveText("1–1 de 1");
  await expect(position).toBeInViewport();
  await mainDoesNotScroll(page);

  // The Matter section: the lines grid is the one scrolling region, its header and totals row stuck to it; the footer says where
  // the view is and which page of 100.
  await page.getByTestId("prebill-section").getByRole("link").first().click();
  await expect(page.getByTestId("prebill-line").first()).toBeAttached();
  await expect(position).toBeInViewport();
  await mainDoesNotScroll(page);
  const grid = page.getByRole("grid");
  await grid.evaluate((element) => element.scrollTo({ top: element.scrollHeight }));
  await expect(position).toHaveText(/^Lançamentos 1–1 de 1$/);
  await expect(page.getByTestId("pager-page")).toHaveText("Página 1 de 1");
  await expect(position).toBeInViewport();
  await expect(page.getByTestId("prebill-line").first()).toBeInViewport();
  await expect(page.getByTestId("grid-totals")).toBeInViewport();
  await mainDoesNotScroll(page);
});

test.describe("at phone width", () => {
  test.use({ viewport: { width: 390, height: 844 } });

  test("a list keeps one scroll level, its pager in view and no sideways page scroll", async ({ page }) => {
    await signIn(page, "diego.billing");
    await page.goto("/clients?status=");
    await expect(page.getByTestId("pager-position")).toBeInViewport();
    await mainDoesNotScroll(page);
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);
    expect(await page.evaluate(() => document.getElementById("main")!.scrollWidth)).toBeLessThanOrEqual(390);
  });
});
