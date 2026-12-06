import { expect, type Page } from "@playwright/test";

import { accessToken, randomCnpj, randomCpf } from "./sign-in";

/**
 * A synthetic fixed-fee Billing Arrangement with one instalment due in February 2025, set up through the API with the page's
 * own session (a User who may create Clients and edit arrangements, e.g. ana.admin): a new Client and Matter, its own
 * arrangement turned into FIXO (R$ 1.000,00 a month, January–March 2025, first due 05/02/2025), instalments generated. A batch
 * up to 28/02/2025 then bills instalment 1 on a Pre-bill, with no rates or time needed. A past period, so no other spec's
 * current figures move. Synthetic data only.
 */
export async function fixedFeeArrangement(
  page: Page,
  options: { responsiblePartnerId?: string; officeId?: string } = {},
) {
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
        // The Matter's Office is its own arrangement's billing office, which every Pre-bill needs: the demo SP-DEMO unless given.
        officeId:
          options.officeId ??
          (
            (await json(
              await page.request.get("/api/reference-lists/offices?search=SP-DEMO", { headers }),
              "office",
            )) as {
              items: { id: string }[];
            }
          ).items[0]!.id,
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

/**
 * A synthetic hourly arrangement with two 1-hour entries in March 2025, set up through the API with an administrator's session (e.g.
 * ana.admin): a Category with a rate of R$ 400,00 an hour from 2025 in a new rate table, a Professional (no User) in it, a new Client
 * whose default rate table it is, a Matter on its own (hourly) arrangement, an Activity Type and the entries; then its Pre-bill for
 * March 2025. With `matters: 2`, a second Matter of the same Client moves its Fees coverage onto the first one's arrangement and
 * gets the same entries, so the Pre-bill has two sections. With `entries`, that many 30-minute entries over March instead (a section
 * longer than a page of the grid). A past month, so no other spec's current figures move. Synthetic data only.
 */
export async function hourlyPrebill(page: Page, options: { matters?: 1 | 2; entries?: number } = {}) {
  const headers = { Authorization: `Bearer ${await accessToken(page)}` };
  const json = async (response: Awaited<ReturnType<Page["request"]["get"]>>, what: string) => {
    expect(response.ok(), `${what}: HTTP ${response.status()} ${await response.text()}`).toBe(true);
    return (await response.json()) as Record<string, unknown>;
  };
  const post = (path: string, data: unknown) => page.request.post(path, { headers, data });
  const stamp = String(Date.now() % 100_000_000);
  const code = `H${stamp}`.slice(0, 10);
  const category = await json(
    await post("/api/professional-categories", { code, name: `Categoria ${code}` }),
    "category",
  );
  const table = await json(
    await post("/api/rate-tables", { code, name: `Tabela ${code}`, currency: "BRL", effectiveFrom: "2025-01-01" }),
    "rate table",
  );
  const created = await json(
    await page.request.get(`/api/rate-tables/${String(table.id)}`, { headers }),
    "rate table read",
  );
  await json(
    await page.request.put(`/api/rate-tables/${String(table.id)}/versions/2025-01`, {
      headers,
      data: { version: created.version, rates: [{ categoryId: category.id, rate: 400 }] },
    }),
    "rates",
  );
  const reference = async (path: string) =>
    ((await json(await page.request.get(path, { headers }), path)) as { items: { id: string }[] }).items[0]!.id;
  const office = await reference("/api/reference-lists/offices?search=SP-DEMO");
  const person = await json(
    await post("/api/persons", { kind: "Individual", name: `Advogada Horas ${code}`, taxId: randomCpf() }),
    "person",
  );
  const professional = await json(
    await post("/api/professionals", {
      personId: person.id,
      initials: code,
      startedOn: "2024-01-02",
      period: {
        categoryId: category.id,
        partner: false,
        dailyHours: 8,
        officeId: office,
        practiceGroupId: await reference("/api/reference-lists/practice-groups?search=CONT"),
      },
    }),
    "professional",
  );
  const clientName = `Cliente Horas ${stamp}`;
  const client = await json(
    await post("/api/clients", {
      person: {
        kind: "Company",
        name: clientName,
        taxId: randomCnpj(),
        addresses: [{ street: "Rua Exemplo", municipalityCode: "3550308", main: true }],
      },
    }),
    "client",
  );
  await json(
    await page.request.put(`/api/clients/${String(client.id)}/rate-default`, {
      headers,
      data: { version: 0, rateTableId: table.id },
    }),
    "client rate table",
  );
  const matter = await json(
    await post("/api/matters", {
      clientId: client.id,
      title: `Consultoria por hora ${stamp}`,
      openedOn: "2024-01-02",
      officeId: office,
    }),
    "matter",
  );
  const coverage = (await json(
    await page.request.get(`/api/matters/${String(matter.id)}/billing-coverage`, { headers }),
    "coverage",
  )) as { kinds: { itemKind: string; arrangement: { id: string } | null }[] };
  const arrangementId = coverage.kinds.find((k) => k.itemKind === "Fees")!.arrangement!.id;
  const matterIds = [String(matter.id)];
  if (options.matters === 2) {
    const second = await json(
      await post("/api/matters", {
        clientId: client.id,
        title: `Parecer por hora ${stamp}`,
        openedOn: "2024-01-02",
        officeId: office,
      }),
      "second matter",
    );
    const own = (await json(
      await page.request.get(`/api/matters/${String(second.id)}/billing-coverage`, { headers }),
      "second coverage",
    )) as { kinds: { itemKind: string; arrangement: { id: string } | null }[] };
    type Coverage = { matterId: string; itemKind: string; fromMonth: string; toMonth?: string | null };
    const coverageOf = async (id: string) =>
      (await json(await page.request.get(`/api/billing-arrangements/${id}`, { headers }), "arrangement")) as {
        version: number;
        coverage: Coverage[];
      };
    const putCoverage = async (id: string, version: number, coverage: Coverage[]) =>
      json(
        await page.request.put(`/api/billing-arrangements/${id}/coverage`, {
          headers,
          data: {
            version,
            coverage: coverage.map((c) => ({ matterId: c.matterId, itemKind: c.itemKind, fromMonth: c.fromMonth })),
          },
        }),
        "coverage",
      );
    // Its own arrangement lets go of its fees; the first Matter's arrangement takes them (coverage never overlaps).
    const ownId = own.kinds.find((k) => k.itemKind === "Fees")!.arrangement!.id;
    const released = await coverageOf(ownId);
    await putCoverage(
      ownId,
      released.version,
      released.coverage.filter((c) => c.itemKind !== "Fees"),
    );
    const taking = await coverageOf(arrangementId);
    await putCoverage(arrangementId, taking.version, [
      ...taking.coverage,
      { matterId: String(second.id), itemKind: "Fees", fromMonth: "2024-01-01" },
    ]);
    matterIds.push(String(second.id));
  }
  const type = await json(await post("/api/activity-types", { name: `Pesquisa ${code}` }), "activity type");
  const entries = options.entries
    ? Array.from({ length: options.entries }, (_, n) => ({
        day: `2025-03-${String(1 + (n % 28)).padStart(2, "0")}`,
        minutes: 30,
        narrative: `Pesquisa fictícia ${n + 1}`,
      }))
    : ["2025-03-10", "2025-03-11"].map((day) => ({ day, minutes: 60, narrative: "Pesquisa fictícia" }));
  for (const matterId of matterIds) {
    for (const entry of entries) {
      await json(
        await post("/api/time-entries", {
          professionalId: professional.id,
          matterId,
          activityTypeId: type.id,
          workedOn: entry.day,
          minutes: entry.minutes,
          narrative: entry.narrative,
          billable: true,
        }),
        "time entry",
      );
    }
  }
  const prebillId = await generatedPrebill(page, arrangementId, { feesFrom: "2025-03-01", feesTo: "2025-03-31" });
  return { prebillId, matterId: matterIds[0]!, matterIds, clientName };
}

/** Generates the arrangement's Pre-bill (February 2025 by default) through the API and waits for the batch; returns its id. */
export async function generatedPrebill(
  page: Page,
  arrangementId: string,
  period: { feesFrom: string; feesTo: string } = { feesFrom: "2025-01-01", feesTo: "2025-02-28" },
): Promise<string> {
  const headers = { Authorization: `Bearer ${await accessToken(page)}` };
  const started = await page.request.post("/api/prebill-batches", {
    headers,
    data: { arrangementIds: [arrangementId], ...period, itemKinds: ["Fees"] },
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

/**
 * A synthetic issued Draft Invoice (docs/specs/invoices.md §3.4.2), set up through the API with an administrator's session: a
 * fixed-fee Pre-bill whose Matter is in the demo Office SP-DEMO (so its billing office has a draft series, created here when the
 * Tenant has none), every section concluded, released for a draft invoice, issued, and the issue job followed to its end.
 * With `issue: false` it stops once released, for specs that issue from the screen; with `document: "invoice"` it releases the
 * Pre-bill to invoice and issues its Invoice instead (plan step 4b, an Invoice series created likewise). With `officeId` the
 * Matter is in that Office instead, and `series: false` leaves its series as they are (a Pre-bill whose office has none). Synthetic
 * data only.
 */
export async function issuedDraft(
  page: Page,
  options: { issue?: boolean; document?: "draft" | "invoice"; officeId?: string; series?: boolean } = {},
) {
  const document = options.document ?? "draft";
  const seriesDocument = document === "invoice" ? "Invoice" : "Draft";
  const headers = { Authorization: `Bearer ${await accessToken(page)}` };
  const json = async (response: Awaited<ReturnType<Page["request"]["get"]>>, what: string) => {
    expect(response.ok(), `${what}: HTTP ${response.status()} ${await response.text()}`).toBe(true);
    return (await response.json()) as Record<string, unknown>;
  };
  const offices = (await json(
    await page.request.get("/api/reference-lists/offices?search=SP-DEMO", { headers }),
    "offices",
  )) as { items: { id: string }[] };
  const officeId = options.officeId ?? offices.items[0]!.id;
  const list = await page.request.get("/api/invoice-series", { headers });
  expect(list.ok(), await list.text()).toBe(true);
  const rows = (await list.json()) as { officeId: string; document: string; kind: string; active: boolean }[];
  if (
    options.series !== false &&
    !rows.some((r) => r.officeId === officeId && r.document === seriesDocument && r.kind === "Standard" && r.active)
  ) {
    // Another spec may create it at the same time: a refusal is fine as long as the series then exists.
    await page.request.post("/api/invoice-series", {
      headers,
      data: { officeId, document: seriesDocument, kind: "Standard", firstNumber: 1 },
    });
  }
  const { arrangementId, clientName } = await fixedFeeArrangement(page, { officeId });
  const prebillId = await generatedPrebill(page, arrangementId);
  const sections = (await json(
    await page.request.get(`/api/prebills/${prebillId}/matters`, { headers }),
    "sections",
  )) as {
    items: { matterId: string }[];
  };
  await json(
    await page.request.post(`/api/prebills/${prebillId}/sections/conclude`, {
      headers,
      data: { matterIds: sections.items.map((s) => s.matterId), expectedCount: sections.items.length },
    }),
    "conclude",
  );
  const issue = async () =>
    (await json(await page.request.get(`/api/prebills/${prebillId}/issue`, { headers }), "issue state")) as {
      state: string;
      version: number;
      drafts: { id: string; number: number }[];
      invoices: { id: string; number: number }[];
    };
  const numberOf = async () =>
    ((await json(await page.request.get(`/api/prebills/${prebillId}`, { headers }), "prebill")) as { number: number })
      .number;
  await expect.poll(async () => (await issue()).state).toMatch(/^Reviewed/);
  await json(
    await page.request.post(`/api/prebills/${prebillId}/forward`, {
      headers,
      data: { version: (await issue()).version, document },
    }),
    "forward",
  );
  if (options.issue === false)
    return { prebillId, clientName, draftId: null, invoiceId: null, number: await numberOf() };
  const queued = await page.request.post(`/api/prebills/${prebillId}/issue`, {
    headers,
    data: { version: (await issue()).version, document },
  });
  expect(queued.status(), await queued.text()).toBe(202);
  await expect
    .poll(async () => (await issue()).state, { timeout: 60_000, intervals: [1000] })
    .toBe(document === "invoice" ? "Invoiced" : "DraftIssued");
  const done = await issue();
  return {
    prebillId,
    clientName,
    draftId: done.drafts[0]?.id ?? null,
    invoiceId: done.invoices[0]?.id ?? null,
    number: await numberOf(),
  };
}
