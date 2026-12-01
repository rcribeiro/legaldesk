/**
 * The Home Dashboard grid and its edit mode (docs/specs/home-dashboard.md §2). Loaded lazily by the page, so the chart
 * library downloads only on this route, in parallel with the layout request (spec §7.6).
 */
import { Dialog } from "radix-ui";
import { useCallback, useEffect, useMemo, useRef, useState, type KeyboardEvent } from "react";
import { useNavigate } from "react-router";

import { type ChartView, WidgetEmpty, WidgetError, WidgetSkeleton } from "@/components/charts/visuals";
import { Button } from "@/components/ui/button";
import { useConfirm } from "@/components/ui/confirm-dialog";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { useApiClient } from "@/api/http";
import { useI18n } from "@/i18n/i18n";
import { cn } from "@/lib/utils";

import { type Area, type CatalogueItem, type Layout, type LayoutWidget, type Visual, type WidgetSize } from "./api";
import { add, changed, MAX_WIDGETS, move, remove, resize, search, setSetting, settingOf } from "./layout-edit";
import { dashboardMessages } from "./messages";
import { LOAD_MARGIN, useWidgetData, type WidgetState } from "./use-widget-data";
import { rendererFor, settingMessages } from "./widget-registry";
import "./widgets";
import "./admin-widgets";

const SIZE_CLASSES: Record<WidgetSize, string> = {
  S: "col-span-1",
  M: "col-span-1 lg:col-span-2",
  L: "col-span-1 md:col-span-2 lg:col-span-4",
};

const AREAS: Area[] = ["Time", "Legal", "Administration"];

type Props = {
  layout: Layout;
  catalogue: CatalogueItem[];
  /** The stored layout changed (saved, reset or reloaded after a conflict). */
  onLayout: (layout: Layout) => void;
  reload: () => Promise<void>;
  editing: boolean;
  setEditing: (editing: boolean) => void;
  refreshAllSignal: number;
};

export default function DashboardBoard({
  layout,
  catalogue,
  onLayout,
  reload,
  editing,
  setEditing,
  refreshAllSignal,
}: Props) {
  const { m, format, locale } = useI18n(dashboardMessages);
  const api = useApiClient();
  const byKey = useMemo(() => new Map(catalogue.map((c) => [c.key, c])), [catalogue]);
  const visible = useMemo(() => layout.widgets.filter((w) => byKey.has(w.key)), [layout.widgets, byKey]);
  const [edited, setDraft] = useState<LayoutWidget[] | null>(null);
  /** The arrangement being edited; null until the first change. */
  const draft = edited ?? visible;
  const [announcement, setAnnouncement] = useState("");
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [catalogueOpen, setCatalogueOpen] = useState(false);
  const [saving, setSaving] = useState(false);
  const { confirm, dialog } = useConfirm();
  const widgets = editing ? draft : visible;
  const { states, want, load, forget } = useWidgetData(widgets);
  const titleOf = useCallback(
    (key: string) => rendererFor(key, byKey.get(key)?.visual ?? "kpi").title[locale],
    [byKey, locale],
  );

  useEffect(() => {
    if (!banner || banner.kind === "error") return;
    const timer = window.setTimeout(() => setBanner(null), 5000);
    return () => window.clearTimeout(timer);
  }, [banner]);

  // "Atualizar tudo": one batch with every Widget on the screen, bypassing the server cache.
  const lastRefresh = useRef(refreshAllSignal);
  useEffect(() => {
    if (refreshAllSignal === lastRefresh.current) return;
    lastRefresh.current = refreshAllSignal;
    load(
      visible.slice(0, MAX_WIDGETS).map((w) => w.key),
      true,
    );
  }, [refreshAllSignal, visible, load]);

  const finishEditing = () => {
    setDraft(null);
    setEditing(false);
  };

  /** Cancel: back to the stored arrangement; Widgets whose settings changed load again with the stored ones. */
  const cancel = () => {
    const stored = new Map(visible.map((w) => [w.key, JSON.stringify(w.settings ?? {})]));
    draft
      .filter((w) => stored.has(w.key) && stored.get(w.key) !== JSON.stringify(w.settings ?? {}))
      .forEach((w) => forget(w.key));
    finishEditing();
  };

  const save = async () => {
    if (!changed(visible, draft)) {
      finishEditing();
      return;
    }
    setSaving(true);
    const result = await api.put<Layout>("/api/dashboard", { version: layout.version, widgets: draft });
    setSaving(false);
    if (result.ok) {
      onLayout(result.data);
      finishEditing();
      setBanner({ kind: "ok", text: m.saved });
    } else if (result.status === 409) {
      await reload();
      finishEditing();
      setBanner({ kind: "error", text: m.stale });
    } else {
      setBanner({
        kind: "error",
        text: format(m.saveFailed, { reason: result.problems[0]?.message ?? result.message }),
      });
    }
  };

  /**
   * "Restaurar padrão do perfil": the stored arrangement is removed and the Profile default the server answers is shown
   * at once. Widgets whose data was loaded with other settings (the draft's) load again with the default's.
   */
  const reset = async () => {
    const profile = layout.profile?.name ?? "";
    const confirmed = await confirm({
      title: format(m.resetConfirm, { profile }),
      description: m.resetConfirmBody,
      confirmLabel: m.resetConfirmAction,
      destructive: true,
    });
    if (!confirmed) return;
    setSaving(true);
    const result = await api.del<Layout>("/api/dashboard");
    setSaving(false);
    if (!result.ok) {
      setBanner({ kind: "error", text: format(m.saveFailed, { reason: result.message }) });
      return;
    }
    const restored = new Map(result.data.widgets.map((w) => [w.key, JSON.stringify(w.settings ?? {})]));
    draft
      .filter((w) => restored.has(w.key) && restored.get(w.key) !== JSON.stringify(w.settings ?? {}))
      .forEach((w) => forget(w.key));
    onLayout(result.data);
    finishEditing();
    const offered = result.data.widgets.filter((w) => byKey.has(w.key));
    setBanner({ kind: "ok", text: offered.length > 0 ? m.resetDone : format(m.resetDoneEmpty, { profile }) });
  };

  const shown = widgets.filter((w) => states[w.key]?.status !== "hidden");

  /**
   * A Widget came near the viewport: it loads, and so does every Widget before it. A fast scroll (End, a long wheel turn)
   * can jump over Widgets without them ever crossing the viewport; they go in the same batch instead of never loading.
   */
  const wantThrough = (key: string) => {
    const at = shown.findIndex((w) => w.key === key);
    shown.slice(0, at + 1).forEach((w) => want(w.key));
  };

  /**
   * Moves a Widget to a position among the Widgets on screen, by keys: Widgets hidden because their data is no longer
   * available keep their place in the arrangement and never shift a move.
   */
  const moveTo = (key: string, toShown: number, announce = true) => {
    const target = shown[Math.max(0, Math.min(shown.length - 1, toShown))];
    if (!target) return;
    const next = move(
      draft,
      draft.findIndex((w) => w.key === key),
      draft.findIndex((w) => w.key === target.key),
    );
    setDraft(next);
    const position = next.filter((w) => states[w.key]?.status !== "hidden").findIndex((w) => w.key === key) + 1;
    if (announce) setAnnouncement(format(m.moved, { position, total: shown.length }));
  };

  return (
    <div className="flex flex-col gap-4">
      {dialog}
      {editing && (
        <div
          className="flex flex-wrap items-center gap-2 rounded-sm border bg-surface p-3"
          data-tour="dashboard-edit-bar"
          data-testid="dashboard-edit-bar"
        >
          <p className="mr-auto text-sm text-muted-foreground">{m.editing}</p>
          <Button variant="outline" onClick={() => setCatalogueOpen(true)} data-testid="add-widgets">
            <Icon name="add" /> {m.addWidgets}
          </Button>
          <Button variant="ghost" onClick={() => void reset()} disabled={saving} data-testid="dashboard-reset">
            <Icon name="restart_alt" /> {m.resetDefault}
          </Button>
          <Button variant="ghost" onClick={cancel} data-testid="dashboard-cancel">
            {m.cancel}
          </Button>
          <Button onClick={() => void save()} disabled={saving} data-testid="dashboard-done">
            <Icon name="check" /> {m.done}
          </Button>
        </div>
      )}

      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-[var(--ds-foreground-danger)]" : "text-success"}
          data-testid="dashboard-banner"
        >
          {banner.text}
        </p>
      )}

      <p aria-live="assertive" className="sr-only" data-testid="dashboard-announcer">
        {announcement}
      </p>

      {shown.length === 0 ? (
        <section
          className="flex flex-col items-start gap-2 rounded-sm border border-dashed p-6"
          data-testid="dashboard-empty"
        >
          <h2 className="text-base font-semibold">{m.emptyTitle}</h2>
          <p className="text-sm text-muted-foreground">
            {layout.isDefault && layout.profile
              ? format(m.emptyDefaultBody, { profile: layout.profile.name })
              : m.emptyBody}
          </p>
          <Button
            onClick={() => {
              setEditing(true);
              setCatalogueOpen(true);
            }}
          >
            <Icon name="add" /> {m.addWidgets}
          </Button>
        </section>
      ) : (
        <ol className="grid grid-cols-1 items-start gap-4 md:grid-cols-2 lg:grid-cols-4" data-testid="dashboard-grid">
          {shown.map((w, index) => (
            <WidgetCard
              key={w.key}
              widget={w}
              item={byKey.get(w.key)}
              index={index}
              total={shown.length}
              state={states[w.key]}
              editing={editing}
              title={titleOf(w.key)}
              want={wantThrough}
              onRetry={() => load([w.key])}
              onRefresh={() => load([w.key], true)}
              onMove={(to, announce) => moveTo(w.key, to, announce)}
              onAnnounce={setAnnouncement}
              onRemove={() => {
                setDraft(remove(draft, w.key));
                setAnnouncement(format(m.removed, { title: titleOf(w.key) }));
              }}
              onResize={(size) => setDraft(resize(draft, w.key, size))}
              onSetting={(name, value) => {
                setDraft(setSetting(draft, w.key, name, value));
                forget(w.key);
              }}
              onView={(view) => {
                // The table/chart choice is kept in the Widget's settings, saved right away outside edit mode.
                const next = setSetting(visible, w.key, "view", view);
                if (editing) setDraft(setSetting(draft, w.key, "view", view));
                else
                  void api.put<Layout>("/api/dashboard", { version: layout.version, widgets: next }).then(async (r) => {
                    if (r.ok) onLayout(r.data);
                    else if (r.status === 409) {
                      await reload();
                      setBanner({ kind: "error", text: m.stale });
                    } else setBanner({ kind: "error", text: format(m.saveFailed, { reason: r.message }) });
                  });
              }}
              onDragTo={(fromKey) => moveTo(fromKey, index)}
            />
          ))}
        </ol>
      )}

      <CatalogueDialog
        open={catalogueOpen}
        onOpenChange={setCatalogueOpen}
        catalogue={catalogue}
        onDashboard={new Set(draft.map((w) => w.key))}
        full={draft.length >= MAX_WIDGETS}
        titleOf={(item) => rendererFor(item.key, item.visual)}
        onAdd={(item) => {
          const next = add(draft, item);
          setDraft(next);
          setAnnouncement(
            next.length > draft.length
              ? format(m.addedAt, { title: titleOf(item.key), position: next.length, total: next.length })
              : m.full,
          );
        }}
      />
    </div>
  );
}

type CardProps = {
  widget: LayoutWidget;
  item: CatalogueItem | undefined;
  index: number;
  total: number;
  state: WidgetState | undefined;
  editing: boolean;
  title: string;
  want: (key: string) => void;
  onRetry: () => void;
  onRefresh: () => void;
  onMove: (to: number, announce?: boolean) => void;
  onAnnounce: (text: string) => void;
  onRemove: () => void;
  onResize: (size: WidgetSize) => void;
  onSetting: (name: string, value: string) => void;
  onView: (view: ChartView) => void;
  onDragTo: (fromKey: string) => void;
};

/** One Widget: a region with a heading, its ⋮ menu, its data (or skeleton, empty, error) and "Atualizado às". */
function WidgetCard(props: CardProps) {
  const { widget, item, index, total, state, editing, title, want } = props;
  const { m, format, locale, count } = useI18n(dashboardMessages);
  const navigate = useNavigate();
  const s = useI18n(settingMessages).m as Record<string, string>;
  const ref = useRef<HTMLLIElement>(null);
  const [grabbed, setGrabbed] = useState<number | null>(null);
  const visual = item?.visual ?? "kpi";
  const renderer = rendererFor(widget.key, visual);
  const view: ChartView = widget.settings?.view === "table" ? "table" : "chart";
  const headingId = `widget-${widget.key.replace(/\W/g, "-")}`;
  const settings = Object.fromEntries(
    (item?.settings ?? []).map((st) => [st.name, settingOf(widget, item, st.name) ?? st.default]),
  );

  // Load when within 400 px of the viewport; Widgets that arrive together share one batch.
  useEffect(() => {
    const element = ref.current;
    if (!element) return;
    if (typeof IntersectionObserver === "undefined") {
      want(widget.key);
      return;
    }
    const observer = new IntersectionObserver(
      (entries) => {
        if (entries.some((e) => e.isIntersecting)) {
          want(widget.key);
          observer.disconnect();
        }
      },
      { rootMargin: LOAD_MARGIN },
    );
    observer.observe(element);
    return () => observer.disconnect();
  }, [want, widget.key, state === undefined]); // eslint-disable-line react-hooks/exhaustive-deps

  const onHandleKey = (event: KeyboardEvent<HTMLButtonElement>) => {
    if (event.key === " " || event.key === "Enter") {
      event.preventDefault();
      if (grabbed === null) {
        setGrabbed(index);
        props.onAnnounce(format(m.grabbed, { title, position: index + 1, total }));
      } else {
        setGrabbed(null);
        props.onAnnounce(format(m.dropped, { title, position: index + 1, total }));
      }
    } else if (grabbed !== null && ["ArrowUp", "ArrowLeft", "ArrowDown", "ArrowRight"].includes(event.key)) {
      event.preventDefault();
      props.onMove(index + (event.key === "ArrowUp" || event.key === "ArrowLeft" ? -1 : 1));
      requestAnimationFrame(() => ref.current?.querySelector<HTMLButtonElement>("[data-handle]")?.focus());
    } else if (grabbed !== null && event.key === "Escape") {
      event.preventDefault();
      props.onMove(grabbed, false);
      setGrabbed(null);
      props.onAnnounce(m.moveCancelled);
      requestAnimationFrame(() => ref.current?.querySelector<HTMLButtonElement>("[data-handle]")?.focus());
    }
  };

  const loaded =
    state?.status === "ok"
      ? state
      : state?.status === "loading" || state?.status === "error"
        ? state.previous
        : undefined;
  const args = loaded ? { data: loaded.data, view, title, locale, settings, count } : null;
  const empty = args && renderer.empty?.(args);

  return (
    <li
      ref={ref}
      className={cn(SIZE_CLASSES[widget.size], "list-none")}
      data-testid={`widget-${widget.key}`}
      draggable={editing}
      onDragStart={(e) => e.dataTransfer.setData("text/x-widget-key", widget.key)}
      onDragOver={(e) => editing && e.preventDefault()}
      onDrop={(e) => {
        const from = e.dataTransfer.getData("text/x-widget-key");
        if (editing && from) props.onDragTo(from);
      }}
    >
      <section
        aria-labelledby={headingId}
        className={cn(
          "flex h-full flex-col gap-3 rounded-sm border bg-card p-4 text-card-foreground",
          grabbed !== null && "ring-[3px] ring-ring",
        )}
        data-tour={index === 0 ? "dashboard-widget" : undefined}
      >
        <header className="flex items-start gap-2">
          {editing && (
            <button
              type="button"
              data-handle
              className="-ml-1 cursor-grab rounded-xs p-1 text-muted-foreground outline-none focus-visible:ring-[3px] focus-visible:ring-ring"
              aria-label={format(m.moveHandle, { title })}
              aria-describedby={`${headingId}-handle-help`}
              aria-pressed={grabbed !== null}
              onKeyDown={onHandleKey}
            >
              <Icon name="drag_indicator" />
              <span id={`${headingId}-handle-help`} className="sr-only">
                {m.moveHandleHelp}
              </span>
            </button>
          )}
          <h2 id={headingId} className="mr-auto text-sm leading-6 font-semibold">
            {title}
          </h2>
          <DropdownMenu>
            <DropdownMenuTrigger asChild>
              <Button
                variant="ghost"
                size="icon"
                className="-mt-1 -mr-2 size-8"
                aria-label={format(m.actionsFor, { title })}
              >
                <Icon name="more_vert" />
              </Button>
            </DropdownMenuTrigger>
            <DropdownMenuContent>
              {loaded?.link && (
                <DropdownMenuItem onSelect={() => navigate(loaded.link!)}>
                  <Icon name="list" /> {m.viewAll}
                </DropdownMenuItem>
              )}
              {renderer.hasTable && (
                <DropdownMenuItem onSelect={() => props.onView(view === "table" ? "chart" : "table")}>
                  <Icon name={view === "table" ? "bar_chart" : "table_chart"} />{" "}
                  {view === "table" ? m.viewChart : m.viewTable}
                </DropdownMenuItem>
              )}
              <DropdownMenuItem onSelect={props.onRefresh}>
                <Icon name="refresh" /> {m.refresh}
              </DropdownMenuItem>
              {editing && (
                <>
                  <DropdownMenuItem disabled={index === 0} onSelect={() => props.onMove(index - 1)}>
                    <Icon name="arrow_upward" /> {m.moveUp}
                  </DropdownMenuItem>
                  <DropdownMenuItem disabled={index === total - 1} onSelect={() => props.onMove(index + 1)}>
                    <Icon name="arrow_downward" /> {m.moveDown}
                  </DropdownMenuItem>
                  <DropdownMenuItem onSelect={props.onRemove}>
                    <Icon name="delete" /> {m.remove}
                  </DropdownMenuItem>
                </>
              )}
            </DropdownMenuContent>
          </DropdownMenu>
        </header>

        {editing && item && (
          <div className="flex flex-wrap items-end gap-3 text-xs">
            {item.sizes.length > 1 && (
              <fieldset className="flex flex-col gap-1">
                <legend className="mb-1 font-semibold">{m.size}</legend>
                <div className="flex gap-1">
                  {item.sizes.map((size) => (
                    <Button
                      key={size}
                      size="sm"
                      variant={widget.size === size ? "default" : "outline"}
                      aria-pressed={widget.size === size}
                      onClick={() => props.onResize(size)}
                    >
                      {m[`size${size}`]}
                    </Button>
                  ))}
                </div>
              </fieldset>
            )}
            {item.settings.map((setting) => (
              <label key={setting.name} className="flex flex-col gap-1">
                <span className="font-semibold">{s[setting.name] ?? setting.name}</span>
                <select
                  className="h-6 rounded-xs border border-input bg-background px-1"
                  value={settings[setting.name]}
                  onChange={(e) => props.onSetting(setting.name, e.target.value)}
                >
                  {setting.values.map((v) => (
                    <option key={v} value={v}>
                      {s[v] ?? v}
                    </option>
                  ))}
                </select>
              </label>
            ))}
          </div>
        )}

        <div className="flex-1" aria-busy={state?.status === "loading"}>
          {state?.status === "error" && !loaded ? (
            <WidgetError message={state.error === "timeout" ? m.errorTimeout : m.errorFailed} onRetry={props.onRetry} />
          ) : !loaded || !args ? (
            <WidgetSkeleton visual={visual} />
          ) : empty ? (
            <WidgetEmpty message={empty.message} action={empty.action} />
          ) : (
            renderer.render(args)
          )}
          {state?.status === "error" && loaded && (
            <WidgetError message={state.error === "timeout" ? m.errorTimeout : m.errorFailed} onRetry={props.onRetry} />
          )}
        </div>

        <footer className="flex items-center justify-between gap-2 text-xs text-muted-foreground">
          {loaded?.asOf ? (
            <span data-testid="widget-as-of">
              {format(m.updatedAt, {
                time: new Intl.DateTimeFormat(locale, { hour: "2-digit", minute: "2-digit" }).format(
                  new Date(loaded.asOf),
                ),
              })}
            </span>
          ) : (
            <span />
          )}
          {state?.status === "ok" && state.notice === "refresh-too-soon" && (
            <span role="status">{m.refreshTooSoon}</span>
          )}
        </footer>
      </section>
    </li>
  );
}

/** "Adicionar widgets": the Widget Catalogue, searchable, grouped by area; Widgets already on the dashboard show "Adicionado". */
function CatalogueDialog({
  open,
  onOpenChange,
  catalogue,
  onDashboard,
  full,
  titleOf,
  onAdd,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  catalogue: CatalogueItem[];
  onDashboard: Set<string>;
  full: boolean;
  titleOf: (item: CatalogueItem) => ReturnType<typeof rendererFor>;
  onAdd: (item: CatalogueItem) => void;
}) {
  const { m, locale } = useI18n(dashboardMessages);
  const [query, setQuery] = useState("");
  const found = search(
    catalogue,
    query,
    (item) => `${titleOf(item).title[locale]} ${titleOf(item).description[locale]}`,
  );
  const areaName: Record<Area, string> = { Time: m.areaTime, Legal: m.areaLegal, Administration: m.areaAdministration };

  return (
    <Dialog.Root open={open} onOpenChange={onOpenChange}>
      <Dialog.Portal>
        <Dialog.Overlay className="fixed inset-0 z-50 bg-[color-mix(in_srgb,var(--ds-background-backdrop)_30%,transparent)]" />
        <Dialog.Content
          data-testid="widget-catalogue"
          className="fixed inset-y-0 right-0 z-50 flex w-full max-w-md flex-col border-l bg-background shadow-[var(--ds-elevation-sm)] outline-none"
        >
          <div className="flex h-[50px] shrink-0 items-center gap-2 border-b bg-surface px-4">
            <Dialog.Title className="mr-auto text-base font-semibold">{m.catalogueTitle}</Dialog.Title>
            <Dialog.Close asChild>
              <Button variant="ghost" size="icon" aria-label={m.close} title={m.close}>
                <Icon name="close" size="lg" />
              </Button>
            </Dialog.Close>
          </div>
          <div className="flex flex-1 flex-col gap-4 overflow-y-auto p-4">
            <Dialog.Description className="text-sm text-muted-foreground">{m.catalogueDescription}</Dialog.Description>
            <label className="flex flex-col gap-1 text-sm">
              <span className="font-semibold">{m.catalogueSearch}</span>
              <input
                type="search"
                value={query}
                onChange={(e) => setQuery(e.target.value)}
                className="h-[34px] rounded-sm border border-input bg-background px-2"
              />
            </label>
            {full && <p role="status">{m.full}</p>}
            {catalogue.length === 0 && <p>{m.catalogueEmpty}</p>}
            {catalogue.length > 0 && found.length === 0 && <p role="status">{m.noMatch}</p>}
            {AREAS.map((area) => {
              const items = found.filter((i) => i.area === area);
              if (items.length === 0) return null;
              return (
                <section key={area} className="flex flex-col gap-2" aria-labelledby={`area-${area}`}>
                  <h3
                    id={`area-${area}`}
                    className="text-xs font-semibold tracking-wide text-muted-foreground uppercase"
                  >
                    {areaName[area]}
                  </h3>
                  <ul className="flex flex-col gap-2">
                    {items.map((item) => {
                      const text = titleOf(item);
                      const there = onDashboard.has(item.key);
                      return (
                        <li
                          key={item.key}
                          className="flex items-start gap-3 rounded-sm border p-3"
                          data-testid={`catalogue-${item.key}`}
                        >
                          <Icon
                            name={THUMBNAILS[item.visual]}
                            size="lg"
                            className="mt-0.5 text-[var(--ds-foreground-brand)]"
                          />
                          <div className="mr-auto flex flex-col">
                            <span className="font-semibold">{text.title[locale]}</span>
                            <span className="text-sm text-muted-foreground">{text.description[locale]}</span>
                          </div>
                          {there ? (
                            <span className="flex items-center gap-1 text-sm text-success">
                              <Icon name="check" /> {m.added}
                            </span>
                          ) : (
                            <Button size="sm" variant="outline" disabled={full} onClick={() => onAdd(item)}>
                              {m.add}
                            </Button>
                          )}
                        </li>
                      );
                    })}
                  </ul>
                </section>
              );
            })}
          </div>
        </Dialog.Content>
      </Dialog.Portal>
    </Dialog.Root>
  );
}

/** A small picture of each visual in the catalogue. */
const THUMBNAILS: Record<Visual, string> = {
  kpi: "pin",
  progress: "linear_scale",
  bar: "bar_chart",
  line: "show_chart",
  "stacked-bar": "stacked_bar_chart",
  list: "list",
};
