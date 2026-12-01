import { expect, test } from "@playwright/test";

import { signIn } from "./sign-in";

/**
 * Shared Entries (docs/specs/timesheet-productivity.md §3.10): Bruno shares an entry with Carla from the Timesheet; Carla is
 * notified and accepts it in Tempo › Lançamentos vinculados. A past day two weeks back, so the current week other specs total
 * doesn't change; a new narrative each run, so the spec runs again on the same stack.
 */
test("a lawyer shares an entry and the partner accepts it", async ({ browser }) => {
  const stamp = Date.now();
  const narrative = `Audiência vinculada E2E ${stamp}`;
  const day = (() => {
    const d = new Date();
    d.setUTCDate(d.getUTCDate() - 14);
    // eslint-disable-next-line no-restricted-syntax -- a past date-only value for the spec's data
    return d.toISOString().slice(0, 10);
  })();
  const monday = (() => {
    const d = new Date(`${day}T00:00:00Z`);
    d.setUTCDate(d.getUTCDate() - ((d.getUTCDay() + 6) % 7));
    // eslint-disable-next-line no-restricted-syntax -- arithmetic on a date-only value, not today
    return d.toISOString().slice(0, 10);
  })();

  const lawyerContext = await browser.newContext();
  const lawyer = await lawyerContext.newPage();
  await signIn(lawyer, "bruno.lawyer");
  // The entry, on a Matter and Activity Type of Bruno's demo entries (`make seed`).
  const created = await lawyer.evaluate(
    async ({ day, narrative }) => {
      const key = Object.keys(sessionStorage).find((k) => k.startsWith("oidc.user:"));
      const token = key ? (JSON.parse(sessionStorage.getItem(key)!) as { access_token: string }).access_token : "";
      const call = (method: string, path: string, body?: unknown) =>
        fetch(path, {
          method,
          headers: { Authorization: `Bearer ${token}`, "Content-Type": "application/json" },
          body: body === undefined ? undefined : JSON.stringify(body),
        });
      const me = (await (await call("GET", "/api/professionals/me")).json()) as { id: string };
      const list = (await (await call("GET", "/api/time-entries?range=all&pageSize=1")).json()) as {
        items: { matter: { id: string }; activityType: { id: string } }[];
      };
      const sample = list.items[0];
      if (!sample) return "no demo entries";
      const entry = await call("POST", "/api/time-entries", {
        professionalId: me.id,
        matterId: sample.matter.id,
        activityTypeId: sample.activityType.id,
        workedOn: day,
        minutes: 60,
        narrative,
      });
      return entry.ok ? "ok" : `entry failed: ${entry.status} ${await entry.text()}`;
    },
    { day, narrative },
  );
  expect(created).toBe("ok");

  await lawyer.goto(`/time-entries?from=${monday}`);
  const row = lawyer.getByRole("row", { name: new RegExp(narrative) });
  await row.getByRole("button", { name: "Ações" }).click();
  await lawyer.getByRole("menuitem", { name: "Vincular a colegas…" }).click();
  const dialog = lawyer.getByRole("dialog", { name: "Vincular a colegas" });
  await dialog.getByLabel("Colega").fill("CAR");
  await dialog.getByRole("option", { name: /CAR/ }).first().click();
  await dialog.getByRole("button", { name: "Vincular", exact: true }).click();
  await expect(lawyer.getByText("Lançamento vinculado a 1 colega(s).")).toBeVisible();
  await lawyerContext.close();

  const partnerContext = await browser.newContext();
  const partner = await partnerContext.newPage();
  await signIn(partner, "carla.partner");
  await partner.goto("/time-entries/shared");
  const offer = partner.getByRole("row", { name: new RegExp(narrative) });
  await expect(offer).toContainText("1:00");
  await offer.getByRole("button", { name: "Aceitar", exact: true }).click();
  await expect(partner.getByText("Lançamento aceito: já está nas suas horas.")).toBeVisible();
  await partner.getByRole("tab", { name: /Aceitos/ }).click();
  await expect(partner.getByRole("row", { name: new RegExp(narrative) })).toBeVisible();
  await partnerContext.close();
});
