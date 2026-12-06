import { useEffect, useState } from "react";

import { useApiClient } from "@/api/http";
import { Badge } from "@/components/ui/badge";
import { Banner } from "@/components/ui/banner";
import { Button } from "@/components/ui/button";
import { DisabledReason } from "@/components/ui/disabled-reason";
import { Icon } from "@/components/ui/icon";
import { openDownload, problemCode } from "@/features/exports/exports";
import { useGet } from "@/features/prebills/use-get";
import { useI18n } from "@/i18n/i18n";

import { documentMessages } from "./documents-messages";

export type DocumentPart = "Letter" | "Report" | "Combined" | "TimeDetail";
export type DocumentState = "Queued" | "Ready" | "Failed";

/** One file of a Draft Invoice or Invoice (src/Modules/Billing/Application/Documents/InvoiceDocumentService.cs, `DocumentRow`). */
export type DocumentRow = {
  id: string;
  part: DocumentPart;
  language: string;
  volume: number;
  version: number;
  origin: "Platform" | "Legacy";
  state: DocumentState;
  errorCode: string | null;
  sizeBytes: number | null;
  renderer: string | null;
  generatedAt: string | null;
  createdAt: string;
};

export type DocumentList = { items: DocumentRow[]; canDownload: boolean; canRegenerate: boolean };

const TONES: Record<DocumentState, "success" | "neutral" | "danger"> = {
  Ready: "success",
  Queued: "neutral",
  Failed: "danger",
};

/**
 * The Documents card of an Invoice or a Draft Invoice (docs/specs/invoices.md §3.8.4): the latest version's files with their state, the
 * earlier versions folded, *Baixar PDF* (a short-lived link opened as a navigation: the page never holds the file, ADR-0048 §4) and
 * *Gerar documento de novo*. While a file is being generated the card asks again every 3 seconds.
 */
export function DocumentsCard({ base, id }: { base: "/api/invoices" | "/api/draft-invoices"; id: string }) {
  const api = useApiClient();
  const { m, format, dateTime, count } = useI18n(documentMessages);
  const [tick, setTick] = useState(0);
  const [banner, setBanner] = useState<{ error: boolean; text: string } | null>(null);
  const [showEarlier, setShowEarlier] = useState(false);
  const result = useGet<DocumentList>(`${base}/${id}/documents`, tick, true);
  const rendering = result.status === "ok" && result.data.items.some((d) => d.state === "Queued");

  useEffect(() => {
    if (!rendering) return;
    const timer = window.setTimeout(() => setTick((t) => t + 1), 3000);
    return () => window.clearTimeout(timer);
  }, [rendering, tick]);

  const errorText = (code: string | null) =>
    code === "document-not-ready" || code === "document-rendering" || code === "amounts-not-permitted"
      ? m[`error.${code}`]
      : m["error.generic"];

  async function download(d: DocumentRow) {
    const r = await api.post<{ url: string }>(`${base}/${id}/documents/${d.id}/download`);
    if (!r.ok) return setBanner({ error: true, text: errorText(problemCode(r)) });
    openDownload(r.data.url);
    setBanner({ error: false, text: m.downloading });
  }

  async function regenerate() {
    const r = await api.post<{ version: number }>(`${base}/${id}/regenerate-document`);
    setBanner(r.ok ? { error: false, text: m.regenerated } : { error: true, text: errorText(problemCode(r)) });
    setTick((t) => t + 1);
  }

  const list = result.status === "ok" ? result.data : null;
  const latest = list?.items.length ? Math.max(...list.items.map((d) => d.version)) : null;
  const current = list?.items.filter((d) => d.version === latest) ?? [];
  const earlier = list?.items.filter((d) => d.version !== latest) ?? [];

  const whyNoDownload = (d: DocumentRow) =>
    d.state === "Queued"
      ? m.whyRendering
      : d.state === "Failed"
        ? m.whyFailed
        : list && !list.canDownload
          ? m.whyNoAmounts
          : undefined;
  const whyNoRegenerate = !list?.canRegenerate ? m.whyNoRegenerate : rendering ? m.whyBusy : undefined;

  const fileLine = (d: DocumentRow) => (
    <li key={d.id} className="flex flex-wrap items-center gap-2 py-1">
      <Icon name="picture_as_pdf" size="sm" />
      <span>
        {d.part === "TimeDetail" ? format(m["part.TimeDetail"], { volume: String(d.volume) }) : m[`part.${d.part}`]}
      </span>
      <span className="text-xs text-muted-foreground">
        {format(m.version, { version: String(d.version) })} · {format(m.language, { language: d.language })}
        {d.generatedAt && ` · ${dateTime(d.generatedAt)}`}
        {d.sizeBytes !== null && ` · ${count(Math.max(1, Math.round(d.sizeBytes / 1024)))} KB`}
      </span>
      <Badge tone={TONES[d.state]}>{m[`state.${d.state}`]}</Badge>
      <DisabledReason reason={whyNoDownload(d)}>
        <Button variant="outline" size="sm" onClick={() => void download(d)}>
          <Icon name="download" size="sm" /> {m.download}
        </Button>
      </DisabledReason>
      {d.renderer === "stub" && <span className="text-xs text-muted-foreground">{m.testRenderer}</span>}
    </li>
  );

  return (
    <section
      aria-labelledby={`documents-${id}`}
      className="rounded-md border p-3 text-sm"
      data-tour="invoice-documents"
    >
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 id={`documents-${id}`} className="font-semibold">
          {m.title}
        </h2>
        <DisabledReason reason={whyNoRegenerate} data-tour="invoice-regenerate">
          <Button variant="outline" size="sm" onClick={() => void regenerate()} title={m.regenerateHelp}>
            <Icon name="refresh" size="sm" /> {m.regenerate}
          </Button>
        </DisabledReason>
      </div>
      <p className="mb-2 text-xs text-muted-foreground">{m.help}</p>
      {banner && (
        <Banner error={banner.error} className="mb-2 text-sm">
          {banner.text}
        </Banner>
      )}
      {list && list.items.length === 0 && <p className="text-muted-foreground">{m.empty}</p>}
      <ul data-testid="documents-current">{current.map(fileLine)}</ul>
      {earlier.length > 0 && (
        <div className="mt-1">
          <Button variant="ghost" size="sm" aria-expanded={showEarlier} onClick={() => setShowEarlier((s) => !s)}>
            <Icon name={showEarlier ? "expand_less" : "expand_more"} size="sm" />{" "}
            {format(m.earlier, { count: String(new Set(earlier.map((d) => d.version)).size) })}
          </Button>
          {showEarlier && <ul className="pl-4">{earlier.map(fileLine)}</ul>}
        </div>
      )}
    </section>
  );
}
