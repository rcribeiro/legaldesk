import { useState, type ReactNode } from "react";
import { Link, useSearchParams } from "react-router";

import { useApiClient } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import { mergeMessages } from "./messages";

type Candidate = {
  id: string;
  kind: "Company" | "Individual" | "Foreign";
  name: string;
  tradeName: string | null;
  taxId: string | null;
  stateRegistration: string | null;
  municipalRegistration: string | null;
  email: string | null;
  phone: string | null;
  legacyId: string | null;
  addresses: {
    id: string;
    street: string;
    number: string | null;
    city: string | null;
    state: string | null;
    main: boolean;
  }[];
  clients: { id: string; code: string }[];
  payorOf: number;
  openIssues: number;
};

const FIELDS = [
  "kind",
  "name",
  "tradeName",
  "taxId",
  "stateRegistration",
  "municipalRegistration",
  "email",
  "phone",
] as const;
type FieldName = (typeof FIELDS)[number];

/**
 * Unificar cadastros (ADR-0028), for Tenant Admins: the Persons sharing a CPF/CNPJ side by side; choose the one to keep and,
 * field by field, the value to keep. Clients, Payor shares and every address move to the kept Person. Can't be undone.
 */
export function PersonMergePage() {
  const [params] = useSearchParams();
  const query = params.get("personId")
    ? `personId=${params.get("personId")}`
    : `taxId=${encodeURIComponent(params.get("taxId") ?? "")}`;
  const candidates = useApi<Candidate[]>(`/api/persons/merge-candidates?${query}`);
  return candidates.status === "ok" ? (
    <MergeForm candidates={candidates.data} />
  ) : (
    <MergeShell>{candidates.status === "error" ? <p role="alert">{candidates.message}</p> : null}</MergeShell>
  );
}

function MergeShell({ children }: { children: ReactNode }) {
  const { m } = useI18n(mergeMessages);
  return (
    <section className="flex flex-col gap-4" aria-labelledby="merge-heading">
      <div data-tour="merge-intro">
        <Link to="/data-issues" className="text-xs text-muted-foreground hover:underline">
          ← {m.title}
        </Link>
        <h1 id="merge-heading" className="text-xl font-semibold">
          {m.title}
        </h1>
        <p className="max-w-3xl text-sm text-muted-foreground">{m.intro}</p>
      </div>
      {children}
    </section>
  );
}

function MergeForm({ candidates }: { candidates: Candidate[] }) {
  const { m, format } = useI18n(mergeMessages);
  const { m: pm } = useI18n(problemMessages);
  const api = useApiClient();
  const first = candidates[0];
  const [keepId, setKeepId] = useState(first?.id ?? "");
  const [included, setIncluded] = useState<string[]>(candidates.map((c) => c.id));
  // Per field, whose value stays: the kept record's, or the first one that has a value.
  const [choice, setChoice] = useState<Record<FieldName, string>>(
    () =>
      Object.fromEntries(
        FIELDS.map((f) => [f, (first?.[f] ? first : (candidates.find((c) => c[f]) ?? first))?.id ?? ""]),
      ) as Record<FieldName, string>,
  );
  const [confirmed, setConfirmed] = useState(false);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [done, setDone] = useState<{ name: string; clients: { id: string; code: string }[] } | null>(null);

  if (candidates.length < 2) {
    return (
      <MergeShell>
        <p>{m.none}</p>
      </MergeShell>
    );
  }

  const byId = new Map(candidates.map((c) => [c.id, c]));
  const kept = byId.get(keepId)!;
  const chosen = (f: FieldName) => {
    const owner = byId.get(choice[f]);
    return owner && included.includes(owner.id) ? owner[f] : kept[f];
  };
  const show = (c: Candidate, f: FieldName) => (f === "kind" ? m[c.kind] : (c[f] ?? m.empty));
  const others = included.filter((id) => id !== keepId);

  async function merge() {
    setBusy(true);
    setError(null);
    const person = Object.fromEntries(FIELDS.map((f) => [f, chosen(f)]));
    const result = await api
      .post<{ id: string }>("/api/persons/merge", { keepId, mergeIds: others, person })
      .finally(() => setBusy(false));
    if (!result.ok) {
      const problem = result.problems[0];
      const text = problem ? ((pm as Record<string, string>)[problem.code] ?? problem.message) : result.message;
      setError(format(m.failed, { message: text }));
      return;
    }
    setDone({
      name: String(person.name ?? kept.name),
      clients: candidates.filter((c) => included.includes(c.id)).flatMap((c) => c.clients),
    });
  }

  if (done) {
    return (
      <MergeShell>
        <div role="status" className="flex flex-col gap-2 rounded-lg border p-4">
          <p className="flex items-center gap-2 font-semibold text-success">
            <Icon name="check_circle" /> {m.merged}
          </p>
          <p>
            {done.name} · {m.clients}:{" "}
            {done.clients.length === 0
              ? m.noClients
              : done.clients.map((cl, i) => (
                  <span key={cl.id}>
                    {i > 0 && ", "}
                    <Link to={`/clients/${cl.id}`} className="text-[var(--ds-foreground-brand)] hover:underline">
                      {cl.code}
                    </Link>
                  </span>
                ))}
          </p>
        </div>
      </MergeShell>
    );
  }

  return (
    <MergeShell>
      <p role="note" className="flex items-center gap-2 text-sm text-warning">
        <Icon name="warning" /> {m.notUndoable}
      </p>

      <div className="overflow-x-auto">
        <Table>
          <thead>
            <tr>
              <Th>{m.field}</Th>
              {candidates.map((c) => (
                <Th key={c.id} className={included.includes(c.id) ? "" : "opacity-60"}>
                  <label className="flex items-center gap-2 font-normal">
                    <input
                      type="checkbox"
                      checked={included.includes(c.id)}
                      disabled={c.id === keepId}
                      onChange={(e) =>
                        setIncluded((ids) => (e.target.checked ? [...ids, c.id] : ids.filter((id) => id !== c.id)))
                      }
                    />
                    {m.include}
                  </label>
                  <label className="mt-1 flex items-center gap-2 font-semibold">
                    <input
                      type="radio"
                      name="keep"
                      checked={keepId === c.id}
                      disabled={!included.includes(c.id)}
                      onChange={() => setKeepId(c.id)}
                    />
                    {m.keep}
                  </label>
                  <span className="mt-1 block text-xs font-normal text-muted-foreground">
                    {m.legacyId}: {c.legacyId ?? m.empty}
                  </span>
                  <span className="block text-xs font-normal">
                    {m.clients}:{" "}
                    {c.clients.length === 0
                      ? m.noClients
                      : c.clients.map((cl, i) => (
                          <span key={cl.id}>
                            {i > 0 && ", "}
                            <Link
                              to={`/clients/${cl.id}`}
                              className="text-[var(--ds-foreground-brand)] hover:underline"
                            >
                              {cl.code}
                            </Link>
                          </span>
                        ))}
                  </span>
                  <span className="block text-xs font-normal">{format(m.payorOf, { count: String(c.payorOf) })}</span>
                  {c.openIssues > 0 && (
                    <Badge tone="warning">{format(m.issues, { count: String(c.openIssues) })}</Badge>
                  )}
                </Th>
              ))}
            </tr>
          </thead>
          <tbody>
            {FIELDS.map((f) => (
              <tr key={f}>
                <Td className="font-semibold">{m[f]}</Td>
                {candidates.map((c) => (
                  <Td key={c.id} className={included.includes(c.id) ? "" : "opacity-60"}>
                    <label className="flex items-start gap-2">
                      <input
                        type="radio"
                        name={`field-${f}`}
                        checked={choice[f] === c.id}
                        disabled={!included.includes(c.id)}
                        onChange={() => setChoice((x) => ({ ...x, [f]: c.id }))}
                      />
                      <span className="break-all">{show(c, f)}</span>
                    </label>
                  </Td>
                ))}
              </tr>
            ))}
          </tbody>
        </Table>
        <p className="mt-2 text-xs text-muted-foreground">{m.contactsHint}</p>
      </div>

      <div>
        <h2 className="text-sm font-semibold">{m.addresses}</h2>
        <ul className="mt-1 text-sm">
          {candidates
            .filter((c) => included.includes(c.id))
            .flatMap((c) => c.addresses)
            .map((a) => (
              <li key={a.id}>
                {[a.street, a.number].filter(Boolean).join(", ")}
                {a.city && ` — ${a.city}${a.state ? `/${a.state}` : ""}`}
                {a.main && <span className="text-muted-foreground"> ({m.main})</span>}
              </li>
            ))}
        </ul>
      </div>

      <div className="flex flex-col gap-3 rounded-lg border p-4">
        <p>
          {others.length > 0
            ? format(m.summary, { count: String(others.length), name: String(chosen("name") ?? kept.name) })
            : m.needTwo}
        </p>
        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" checked={confirmed} onChange={(e) => setConfirmed(e.target.checked)} />
          {m.confirm}
        </label>
        {error && (
          <p role="alert" className="text-destructive">
            {error}
          </p>
        )}
        <div>
          <Button
            disabled={!confirmed || others.length === 0 || busy}
            onClick={() => void merge()}
            data-tour="merge-confirm"
          >
            <Icon name="merge" /> {m.merge}
          </Button>
        </div>
      </div>
    </MergeShell>
  );
}
