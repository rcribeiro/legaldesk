import { readdirSync, readFileSync } from "node:fs";

import { expect, test, type Page } from "@playwright/test";

import { fixedFeeArrangement, generatedPrebill, issuedDraft } from "./prebill-fixture";
import { accessToken, ensureOwnProfessional, randomCnpj, randomCpf, signIn } from "./sign-in";

/** Every Guided Tour, read from the Feature Guides (web/src/features/<feature>/guide/tour.json). */
type Step = { target: string; title: Record<string, string>; optional?: boolean; only?: string[] };
type TourFile = { feature: string; tours: { id: string; routes: string[]; steps: Step[] }[] };
const featuresDir = new URL("../src/features/", import.meta.url);
const tourFiles: TourFile[] = readdirSync(featuresDir).map(
  (feature) => JSON.parse(readFileSync(new URL(`${feature}/guide/tour.json`, featuresDir), "utf8")) as TourFile,
);
const anchorOf = (step: Step) => /^\[data-tour='([\w-]+)'\]$/.exec(step.target)![1]!;

/** Synthetic records, created through the API, so the tours of record pages ("/clients/:id") can be played. */
async function recordFor(page: Page, route: string): Promise<string> {
  const headers = { Authorization: `Bearer ${await accessToken(page)}` };
  const post = async (path: string, data: unknown) => {
    const response = await page.request.post(path, { headers, data });
    expect(response.ok(), `POST ${path}: HTTP ${response.status()} ${await response.text()}`).toBe(true);
    return ((await response.json()) as { id: string }).id;
  };
  const first = async (path: string) => {
    const response = await page.request.get(path, { headers });
    return ((await response.json()) as { items: { id: string }[] }).items[0]!.id;
  };
  const run = String(Date.now() % 100_000_000);
  const client = () =>
    post("/api/clients", {
      person: {
        kind: "Company",
        name: `Empresa Tour ${run}`,
        tradeName: "Tour",
        taxId: randomCnpj(),
        addresses: [
          { street: "Rua Exemplo", number: "100", municipalityCode: "3550308", postalCode: "01000-000", main: true },
        ],
      },
    });
  switch (route) {
    case "/clients/:id":
      return route.replace(":id", await client());
    case "/time-entries/matter-review/:matterId":
      return route.replace(
        ":matterId",
        await post("/api/matters", { clientId: await client(), title: `Caso Revisão Tour ${run}` }),
      );
    case "/matters/:id":
      return route.replace(":id", await post("/api/matters", { clientId: await client(), title: `Caso Tour ${run}` }));
    case "/billing-arrangements/:id": {
      // A new Matter gets its own Billing Arrangement (ADR-0045): open that one.
      const matterId = await post("/api/matters", { clientId: await client(), title: `Caso Tour ${run}` });
      const coverage = await page.request.get(`/api/matters/${matterId}/billing-coverage`, { headers });
      expect(coverage.ok()).toBe(true);
      const { kinds } = (await coverage.json()) as { kinds: { arrangement: { id: string } | null }[] };
      return route.replace(":id", kinds[0]!.arrangement!.id);
    }
    case "/professionals/:id": {
      const categoryId = await post("/api/professional-categories", {
        code: `T${run}`.slice(0, 10),
        name: `Tour ${run}`,
      });
      const personId = await post("/api/persons", {
        kind: "Individual",
        name: `Pessoa Tour ${run}`,
        taxId: randomCpf(),
      });
      const id = await post("/api/professionals", {
        personId,
        initials: `T${run}`.slice(0, 10),
        startedOn: "2024-03-10",
        period: {
          categoryId,
          partner: false,
          dailyHours: 8,
          // Every Professional Period has an Office and a Practice Group: the demo Tenant's (`make seed`).
          officeId: await first("/api/reference-lists/offices?search=SP-DEMO"),
          practiceGroupId: await first("/api/reference-lists/practice-groups?search=CONT"),
        },
      });
      return route.replace(":id", id);
    }
    case "/profiles/:id":
      return route.replace(
        ":id",
        await post("/api/access/profiles", {
          name: `Perfil Tour ${run}`,
          description: null,
          isDefault: false,
          permissions: ["clients.edit"],
        }),
      );
    case "/work-groups/:id":
      return route.replace(
        ":id",
        await post("/api/work-groups", { name: `Grupo Tour ${run}`, purposes: ["TimeEntries"] }),
      );
    case "/rates/tables/:id":
      return route.replace(
        ":id",
        await post("/api/rate-tables", {
          code: `T${run}`.slice(0, 10),
          name: `Tabela Tour ${run}`,
          currency: "BRL",
          effectiveFrom: "2026-01-01",
        }),
      );
    case "/prebill-batches/:id": {
      const { arrangementId } = await fixedFeeArrangement(page);
      return route.replace(
        ":id",
        await post("/api/prebill-batches", {
          arrangementIds: [arrangementId],
          feesTo: "2025-02-28",
          itemKinds: ["Fees"],
        }),
      );
    }
    case "/prebills/:id": {
      test.setTimeout(150_000); // the worker generates it
      const { arrangementId } = await fixedFeeArrangement(page);
      return route.replace(":id", await generatedPrebill(page, arrangementId));
    }
    case "/draft-invoices/:id": {
      test.setTimeout(180_000); // the worker generates the Pre-bill and issues its Draft Invoice
      return route.replace(":id", (await issuedDraft(page)).draftId!);
    }
    case "/invoices/:id": {
      test.setTimeout(180_000); // the worker generates the Pre-bill and issues its Invoice
      return route.replace(":id", (await issuedDraft(page, { document: "invoice" })).invoiceId!);
    }
    case "/prebills/:id/matters/:matterId": {
      test.setTimeout(150_000); // the worker generates it
      const { arrangementId } = await fixedFeeArrangement(page);
      const prebillId = await generatedPrebill(page, arrangementId);
      const headers = { Authorization: `Bearer ${await accessToken(page)}` };
      const sections = (await (await page.request.get(`/api/prebills/${prebillId}/matters`, { headers })).json()) as {
        items: { matterId: string }[];
      };
      return route.replace(":id", prebillId).replace(":matterId", sections.items[0]!.matterId);
    }
    default:
      throw new Error(`No synthetic record for ${route}: add one here.`);
  }
}

/** Plays the open tour to the end; returns the anchors it highlighted, failing on any step shown without its anchor. */
async function playToTheEnd(page: Page): Promise<string[]> {
  const tour = page.getByTestId("guided-tour");
  await expect(tour).toBeVisible();
  const shown: string[] = [];
  for (let step = 0; step < 40; step++) {
    const anchor = await tour.getAttribute("data-anchor");
    await expect(tour, `step "${anchor}" points at an element on the page`).toHaveAttribute("data-anchored", "true");
    shown.push(anchor!);
    const done = tour.getByRole("button", { name: "Concluir" });
    if (await done.isVisible()) {
      await done.click();
      break;
    }
    await tour.getByRole("button", { name: "Próximo" }).click();
    await expect(tour).not.toHaveAttribute("data-anchor", anchor!);
  }
  await expect(tour).toBeHidden();
  return shown;
}

// ADR-0013: every page's tour plays from the help panel to its last step, and every step it expects on that page
// highlights its element, so a tour can't silently drift from the screen.
for (const file of tourFiles) {
  for (const tour of file.tours) {
    for (const route of tour.routes) {
      test(`the ${file.feature} "${tour.id}" Guided Tour plays to the end on ${route}`, async ({ page }) => {
        await signIn(page, "ana.admin");
        // Pages of one's own time say "you aren't a Professional" (and offer no tour) to a User who is none.
        if (route === "/time-entries/shared" || route === "/time-entries/vacations")
          await ensureOwnProfessional(page, Date.now() % 100_000_000, randomCpf());
        await page.goto(route.includes(":") ? await recordFor(page, route) : route);
        await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
        await page.getByRole("button", { name: "Ajuda" }).click();
        const panel = page.getByTestId("help-panel");
        await expect(panel.getByTestId("help-guide")).toBeVisible();
        const play =
          file.tours.filter((t) => t.routes.includes(route)).length > 1
            ? panel.getByRole("button", { name: `Ver o tour: ${tour.steps[0]!.title["pt-BR"]}` })
            : panel.getByRole("button", { name: "Ver o tour" });
        await play.click();
        const shown = await playToTheEnd(page);
        const expected = tour.steps.filter((s) => !s.optional && (!s.only || s.only.includes(route))).map(anchorOf);
        expect(shown).toEqual(expect.arrayContaining(expected));
      });
    }
  }
}

test("a page's tour starts by itself on the first visit, and not after it was seen", async ({ page }) => {
  // The demo Users have tours.auto = off (global-setup.ts); for this page only, answer as if they hadn't.
  await page.route("**/api/me/preferences", async (route) => {
    if (route.request().method() !== "GET") return route.fallback();
    const response = await route.fetch();
    const values = (await response.json()) as Record<string, string>;
    delete values["tours.auto"];
    await route.fulfill({ response, json: values });
  });
  await signIn(page, "bruno.lawyer");
  const tour = page.getByTestId("guided-tour");
  // Earlier runs may have seen the home tour: skip it if it shows, then ask for every tour again.
  await page.waitForTimeout(1500);
  if (await tour.isVisible()) await tour.getByRole("button", { name: "Pular o tour" }).click();
  await page.getByRole("button", { name: "Ajuda" }).click();
  await page.getByRole("button", { name: "Mostrar os tours de novo" }).click();
  await expect(page.getByText("Pronto: os tours voltam a aparecer")).toBeVisible();
  await page.keyboard.press("Escape");

  // The home page's tour now starts by itself.
  await expect(tour).toBeVisible();
  await expect(tour.getByRole("heading", { name: "Encontre qualquer tela" })).toBeVisible();
  await playToTheEnd(page);

  // Seen: it stays seen after a reload (stored on the server for this User).
  await page.reload();
  await expect(page.getByTestId("tenant")).toHaveText("demo");
  await page.waitForTimeout(2000);
  await expect(tour).toBeHidden();
});

test("the help panel lists the page's fields with their help", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.goto("/clients/new");
  const onPage = page.locator("main [data-field]");
  await expect(onPage.first()).toBeVisible();
  const count = await onPage.count();
  await page.getByRole("button", { name: "Ajuda" }).click();
  await expect(page.getByTestId("help-fields").locator("dt")).toHaveCount(count);
});

// A long guide opens at the section about the page (tour.json "sections"); the whole guide is one click away.
test("the help panel opens a long guide at the page's own section", async ({ page }) => {
  await signIn(page, "ana.admin");
  await page.goto("/prebill-batches");
  await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
  await page.getByRole("button", { name: "Ajuda" }).click();
  const panel = page.getByTestId("help-panel");
  const section = panel.getByTestId("help-page-section");
  await expect(page.getByRole("region", { name: "Sobre esta página" })).toBeVisible();
  await expect(section.getByRole("heading", { name: "Lotes de pré-faturas" })).toBeVisible();
  await expect(section.getByRole("heading", { name: "Gerar pré-faturas" })).toHaveCount(0);
  await panel.getByText("Ver o guia completo").click();
  await expect(panel.getByTestId("help-whole-guide").getByRole("heading", { name: "Gerar pré-faturas" })).toBeVisible();
});

// Below md the profile switcher is inside the account menu: the profiles tour points at that menu instead.
test.describe("on a phone", () => {
  test.use({ viewport: { width: 390, height: 800 } });

  test("the profiles tour shows where the active role is", async ({ page }) => {
    await signIn(page, "ana.admin");
    await page.goto("/profiles");
    await expect(page.getByRole("heading", { level: 1 })).toBeVisible();
    await page.getByRole("button", { name: "Ajuda" }).click();
    await page.getByTestId("help-panel").getByRole("button", { name: "Ver o tour" }).click();
    const shown = await playToTheEnd(page);
    expect(shown).toContain("profile-switcher-phone");
  });
});
