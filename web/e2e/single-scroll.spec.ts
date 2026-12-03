import { expect, test, type Page } from "@playwright/test";

import { fixedFeeArrangement, generatedPrebill } from "./prebill-fixture";
import { signIn } from "./sign-in";

/**
 * One scroll level (docs/ux/reference-patterns.md): a data page fills the window under the header, only its region scrolls, and
 * the pager with the position ("1–25 de 70") is on screen without scrolling, at a laptop's 1366×768. Checked on the Pre-bills list
 * and on a Pre-bill's Matter section with its lines. Synthetic data only.
 */
test.use({ viewport: { width: 1366, height: 768 } });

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

  // The Pre-bill: its summary and tab scroll in one region; the tab's pager stays.
  await page.goto(`/prebills/${prebillId}`);
  await expect(page.getByTestId("prebill-section")).toHaveCount(1);
  await expect(position).toHaveText("1–1 de 1");
  await expect(position).toBeInViewport();
  await mainDoesNotScroll(page);

  // The Matter section: the panels and the lines scroll together; the footer says where the view is.
  await page.getByTestId("prebill-section").getByRole("link").first().click();
  await expect(page.getByTestId("prebill-line").first()).toBeAttached();
  await expect(position).toBeInViewport();
  await mainDoesNotScroll(page);
  await page.getByTestId("data-region").evaluate((region) => region.scrollTo({ top: region.scrollHeight }));
  await expect(position).toHaveText(/^Lançamentos 1–1 de 1$/);
  await expect(position).toBeInViewport();
  await expect(page.getByTestId("prebill-line").first()).toBeInViewport();
  await mainDoesNotScroll(page);
});
