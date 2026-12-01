import { useState } from "react";

import { useApiClient } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText } from "@/api/problem-text";
import { Badge } from "@/components/ui/badge";
import { Button } from "@/components/ui/button";
import { Checkbox, Field, Input } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";

import type { HolidayScope } from "./holidays";
import { firmHolidayMessages } from "./messages";

/** A line of the import preview (src/Platform/Calendar/Application/HolidayImportService.cs). */
export type ImportLine = {
  key: string;
  origin: "Law" | "Suggestion" | "Curated" | "Csv";
  date: string;
  everyYear: boolean;
  name: string;
  scope: HolidayScope;
  uf: string | null;
  municipalityCode: string | null;
  officeId: string | null;
  hoursOff: number | null;
  law: string | null;
  ticked: boolean;
  status: "New" | "Exists" | "Refused";
  problem: string | null;
  params: Record<string, string> | null;
  csvLine: number | null;
};

type Result = { key: string; id: string | null; problem: string | null };

/** The most CSV text one import sends (the server refuses more). */
const MAX_CSV = 1_048_576;

/**
 * Importing a year's holidays (ADR-0054 §9-§10): the preview shows the national holidays by law (checked), the days that are
 * holidays only by state or municipal law (unchecked), the known state and municipal holidays of the Offices' places and a CSV's
 * lines; the User checks what to import. The CSV is read in the browser and sent as text (at most 1 MB).
 */
export function ImportPanel({
  year,
  onClose,
  onImported,
}: {
  year: number;
  onClose: () => void;
  onImported: (count: number) => void;
}) {
  const api = useApiClient();
  const { m, format, date } = useI18n(firmHolidayMessages);
  const { m: pm } = useI18n(problemMessages);
  const [csv, setCsv] = useState<string | null>(null);
  const [lines, setLines] = useState<ImportLine[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [results, setResults] = useState<Record<string, Result>>({});

  const origin = (l: ImportLine) =>
    l.origin === "Law"
      ? m.originLaw
      : l.origin === "Suggestion"
        ? m.originSuggestion
        : l.origin === "Curated"
          ? m.originCurated
          : format(m.originCsv, { line: l.csvLine ?? "" });
  const why = (code: string | null, params: Record<string, string> | null, l: ImportLine) =>
    code === "invalid-line"
      ? format(m.invalidLine, { line: l.csvLine ?? "" })
      : code
        ? problemText({ code, message: code, params }, pm, date)
        : "";

  async function preview() {
    setBusy(true);
    setError(null);
    setResults({});
    const result = await api.post<ImportLine[]>("/api/firm-holidays/import/preview", { year, csv });
    setBusy(false);
    if (!result.ok) return setError(result.problems[0]?.message ?? result.message);
    setLines(result.data);
  }

  async function run() {
    const ticked = (lines ?? []).filter((l) => l.ticked);
    if (ticked.length === 0) return setError(m.importNone);
    setBusy(true);
    setError(null);
    // The server builds the lines again from the year and the CSV; only the choice (the keys) is sent.
    const result = await api.post<Result[]>("/api/firm-holidays/import", { year, csv, keys: ticked.map((l) => l.key) });
    setBusy(false);
    if (!result.ok) return setError(result.message);
    setResults(Object.fromEntries(result.data.map((r) => [r.key, r])));
    onImported(result.data.filter((r) => r.id).length);
  }

  return (
    <section
      aria-labelledby="holiday-import-heading"
      className="flex flex-col gap-3 rounded-lg border bg-card p-4"
      data-tour="firm-holiday-import"
    >
      <h2 id="holiday-import-heading" className="text-base font-semibold">
        {format(m.importTitle, { year })}
      </h2>
      <p className="text-sm text-muted-foreground">{m.importIntro}</p>
      <Field id="holiday-import-csv" label={m.importCsv} help={m.importCsvHelp} className="max-w-xl">
        <Input
          type="file"
          accept=".csv,text/csv"
          onChange={(e) => {
            const file = e.target.files?.[0];
            if (!file) return setCsv(null);
            if (file.size > MAX_CSV) return setError(m.importTooLarge);
            void file.text().then(setCsv);
          }}
        />
      </Field>
      {error && (
        <p role="alert" className="text-sm text-destructive">
          {error}
        </p>
      )}
      <div className="flex flex-wrap gap-2">
        <Button type="button" variant="outline" disabled={busy} onClick={() => void preview()}>
          <Icon name="preview" /> {m.importPreview}
        </Button>
        {lines && (
          <Button type="button" disabled={busy} onClick={() => void run()}>
            <Icon name="download_done" /> {m.importRun}
          </Button>
        )}
        <Button type="button" variant="ghost" onClick={onClose}>
          {m.cancel}
        </Button>
      </div>
      {lines && (
        <Table>
          <thead>
            <tr>
              <Th>
                <span className="sr-only">{m.importRun}</span>
              </Th>
              <Th>{m.date}</Th>
              <Th>{m.name}</Th>
              <Th>{m.law}</Th>
              <Th>{m.source}</Th>
              <Th>{m.status}</Th>
            </tr>
          </thead>
          <tbody>
            {lines.map((l) => {
              const done = results[l.key];
              return (
                <tr key={l.key}>
                  <Td>
                    <Checkbox
                      aria-label={l.name}
                      checked={l.ticked}
                      disabled={l.status !== "New" || !!done}
                      onChange={(e) =>
                        setLines((all) =>
                          (all ?? []).map((x) => (x.key === l.key ? { ...x, ticked: e.target.checked } : x)),
                        )
                      }
                    />
                  </Td>
                  <Td className="tabular-nums">{date(l.date)}</Td>
                  <Td>
                    {l.name}
                    {l.uf && <span className="text-muted-foreground"> · {l.uf}</span>}
                  </Td>
                  <Td className="text-xs text-muted-foreground">{l.law}</Td>
                  <Td className="text-xs">{origin(l)}</Td>
                  <Td>
                    {done ? (
                      done.id ? (
                        <Badge tone="success">{m.saved}</Badge>
                      ) : (
                        <span className="text-xs text-destructive">{why(done.problem, null, l)}</span>
                      )
                    ) : l.status === "Refused" ? (
                      <span className="text-xs text-destructive">{why(l.problem, l.params, l)}</span>
                    ) : (
                      <Badge tone={l.status === "New" ? "neutral" : "success"}>
                        {l.status === "New" ? m.statusNew : m.statusExists}
                      </Badge>
                    )}
                  </Td>
                </tr>
              );
            })}
          </tbody>
        </Table>
      )}
    </section>
  );
}
