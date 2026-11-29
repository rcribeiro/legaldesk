import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

// Home Dashboard (ADR-0040, docs/specs/home-dashboard.md). The Widgets' data is covered by the API tests; this checks the
// screen end to end: the layout, edit mode and the catalogue, and that loading never sends a request per Widget.
test("the Home Dashboard loads its layout once and opens the catalogue in edit mode", async ({ page }) => {
  const layoutRequests: string[] = [];
  const dataRequests: string[] = [];
  page.on("request", (request) => {
    const url = new URL(request.url());
    if (url.pathname === "/api/dashboard" && request.method() === "GET") layoutRequests.push(url.pathname);
    if (url.pathname === "/api/dashboard/data") dataRequests.push(request.postData() ?? "");
  });

  await signIn(page, "ana.admin");
  await expect(page.getByTestId("dashboard-greeting")).toBeVisible();
  await expect(page.getByText("Perfil: Administrador")).toBeVisible();
  await expect(page.getByTestId("dashboard-grid").or(page.getByTestId("dashboard-empty"))).toBeVisible();
  expect(layoutRequests).toHaveLength(1);
  expect(dataRequests.length).toBeLessThanOrEqual(1);

  await page.getByRole("button", { name: "Personalizar" }).click();
  await expect(page.getByTestId("dashboard-edit-bar")).toBeVisible();
  await page.getByTestId("add-widgets").click();
  const catalogue = page.getByTestId("widget-catalogue");
  await expect(catalogue.getByRole("heading", { name: "Catálogo de widgets" })).toBeVisible();
  await expect(catalogue.getByRole("searchbox", { name: "Buscar widgets" })).toBeVisible();
  await page.keyboard.press("Escape");
  await expect(catalogue).toBeHidden();
  await page.getByRole("button", { name: "Cancelar" }).click();
  await expect(page.getByRole("button", { name: "Personalizar" })).toBeVisible();
});
