import { expect, type Page } from "@playwright/test";

import { accessToken, randomCnpj } from "./sign-in";

/**
 * A synthetic fixed-fee Billing Arrangement with one instalment due in February 2025, set up through the API with the page's
 * own session (a User who may create Clients and edit arrangements, e.g. ana.admin): a new Client and Matter, its own
 * arrangement turned into FIXO (R$ 1.000,00 a month, January–March 2025, first due 05/02/2025), instalments generated. A batch
 * up to 28/02/2025 then bills instalment 1 on a Pre-bill, with no rates or time needed. A past period, so no other spec's
 * current figures move. Synthetic data only.
 */
export async function fixedFeeArrangement(page: Page, options: { responsiblePartnerId?: string } = {}) {
  const headers = { Authorization: `Bearer ${await accessToken(page)}` };
  const json = async (response: Awaited<ReturnType<Page["request"]["get"]>>, what: string) => {
    expect(response.ok(), `${what}: HTTP ${response.status()} ${await response.text()}`).toBe(true);
    return (await response.json()) as Record<string, unknown>;
  };
  const stamp = String(Date.now() % 100_000_000);
  const clientName = `Cliente Pré-fatura ${stamp}`;
  const client = await json(
    await page.request.post("/api/clients", {
      headers,
      data: {
        person: {
          kind: "Company",
          name: clientName,
          taxId: randomCnpj(),
          addresses: [{ street: "Rua Exemplo", municipalityCode: "3550308", main: true }],
        },
      },
    }),
    "client",
  );
  const matter = await json(
    await page.request.post("/api/matters", {
      headers,
      data: {
        clientId: client.id,
        title: `Honorário fixo ${stamp}`,
        openedOn: "2024-01-02",
        ...(options.responsiblePartnerId ? { responsiblePartnerId: options.responsiblePartnerId } : {}),
      },
    }),
    "matter",
  );
  const coverage = (await json(
    await page.request.get(`/api/matters/${String(matter.id)}/billing-coverage`, { headers }),
    "coverage",
  )) as { kinds: { itemKind: string; arrangement: { id: string } | null }[] };
  const arrangementId = coverage.kinds.find((k) => k.itemKind === "Fees")!.arrangement!.id;
  const arrangement = (await json(
    await page.request.get(`/api/billing-arrangements/${arrangementId}`, { headers }),
    "arrangement",
  )) as {
    version: number;
    name: string;
    code: string;
    invoiceLanguage: string;
    payors: { personId: string; share: number }[];
  };
  const feeTypes = (await (await page.request.get("/api/fee-types", { headers })).json()) as {
    id: string;
    code: string;
  }[];
  const saved = (await json(
    await page.request.put(`/api/billing-arrangements/${arrangementId}`, {
      headers,
      data: {
        version: arrangement.version,
        name: arrangement.name,
        feeTypeId: feeTypes.find((t) => t.code === "FIXO")!.id,
        currency: "BRL",
        invoiceLanguage: arrangement.invoiceLanguage,
        payors: arrangement.payors.map((p) => ({ personId: p.personId, share: p.share })),
        fixedFee: {
          currency: "BRL",
          baseValue: 1000,
          periodicityMonths: 1,
          referenceStart: "2025-01-01",
          referenceEnd: "2025-03-31",
          firstDueDate: "2025-02-05",
          correction: "None",
          description: "Parcela mensal",
        },
        instalmentsNeedApproval: false,
      },
    }),
    "fixed fee",
  )) as { version: number };
  await json(
    await page.request.post(`/api/billing-arrangements/${arrangementId}/instalments/generate`, {
      headers,
      data: { version: saved.version },
    }),
    "instalments",
  );
  return { clientId: String(client.id), clientName, arrangementId, arrangementCode: arrangement.code };
}

/** Generates the arrangement's Pre-bill for February 2025 through the API and waits for the batch; returns the Pre-bill's id. */
export async function generatedPrebill(page: Page, arrangementId: string): Promise<string> {
  const headers = { Authorization: `Bearer ${await accessToken(page)}` };
  const started = await page.request.post("/api/prebill-batches", {
    headers,
    data: { arrangementIds: [arrangementId], feesFrom: "2025-01-01", feesTo: "2025-02-28", itemKinds: ["Fees"] },
  });
  expect(started.status(), await started.text()).toBe(202);
  const batchId = ((await started.json()) as { id: string }).id;
  await expect
    .poll(
      async () =>
        ((await (await page.request.get(`/api/prebill-batches/${batchId}`, { headers })).json()) as { state: string })
          .state,
      { timeout: 90_000, intervals: [1000] },
    )
    .toBe("Finished");
  const list = (await (await page.request.get(`/api/prebills?batchId=${batchId}`, { headers })).json()) as {
    items: { id: string }[];
  };
  expect(list.items.length, "the batch generated a Pre-bill").toBe(1);
  return list.items[0]!.id;
}
