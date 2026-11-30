/**
 * The Home Dashboard API (docs/specs/home-dashboard.md §3). Nothing here names a User, Profile or Professional: the server
 * takes them from the session.
 */
export type WidgetSize = "S" | "M" | "L";
export type Visual = "kpi" | "progress" | "bar" | "line" | "stacked-bar" | "list";
export type Area = "Time" | "Legal" | "Administration";

export type LayoutWidget = { key: string; size: WidgetSize; settings?: Record<string, string> | null };

export type Layout = {
  profile: { id: string; name: string; builtInKey: string | null } | null;
  version: number;
  isDefault: boolean;
  widgets: LayoutWidget[];
};

export type WidgetSetting = { name: string; values: string[]; default: string };

export type CatalogueItem = {
  key: string;
  area: Area;
  visual: Visual;
  sizes: WidgetSize[];
  defaultSize: WidgetSize;
  settings: WidgetSetting[];
};

/** One streamed result: the Widget's data, or why it has none. */
export type BatchLine = {
  key: string;
  asOf?: string | null;
  data?: unknown;
  link?: string | null;
  error?: BatchError | null;
};

export type BatchError =
  "unknown-widget" | "widget-not-available" | "invalid-setting" | "timeout" | "failed" | "refresh-too-soon" | "network";

/** At most this many Widgets per Home Dashboard and per batch (spec §7.7). */
export const MAX_WIDGETS = 24;

/**
 * Sends one batch and calls `onLine` for each Widget as the server finishes it (`application/x-ndjson`). Keys the stream
 * never answered (a dropped connection) come back as "network" errors; an aborted batch reports nothing.
 */
export async function streamBatch(
  token: string | undefined,
  widgets: { key: string; settings?: Record<string, string> | null }[],
  refresh: boolean,
  signal: AbortSignal,
  onLine: (line: BatchLine) => void,
): Promise<void> {
  const answered = new Set<string>();
  const failRest = () => {
    if (signal.aborted) return;
    for (const w of widgets) if (!answered.has(w.key)) onLine({ key: w.key, error: "network" });
  };
  let response: Response;
  try {
    response = await fetch("/api/dashboard/data", {
      method: "POST",
      headers: { "Content-Type": "application/json", ...(token ? { Authorization: `Bearer ${token}` } : {}) },
      body: JSON.stringify({ widgets: widgets.map((w) => ({ key: w.key, settings: w.settings ?? {} })), refresh }),
      signal,
    });
  } catch {
    failRest();
    return;
  }
  if (!response.ok || !response.body) {
    failRest();
    return;
  }
  const reader = response.body.pipeThrough(new TextDecoderStream()).getReader();
  let buffer = "";
  try {
    for (;;) {
      const { value, done } = await reader.read();
      if (done) break;
      buffer += value;
      let newline: number;
      while ((newline = buffer.indexOf("\n")) >= 0) {
        const text = buffer.slice(0, newline).trim();
        buffer = buffer.slice(newline + 1);
        if (!text) continue;
        const line = JSON.parse(text) as BatchLine;
        answered.add(line.key);
        onLine(line);
      }
    }
  } catch {
    // aborted or dropped: report the keys still waiting
  }
  failRest();
}
