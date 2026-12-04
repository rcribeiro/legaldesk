import { useEffect, useRef, useState } from "react";
import { Link } from "react-router";

import { useApiClient, type ApiProblem } from "@/api/http";
import { problemMessages } from "@/api/problem-messages";
import { problemText as describe } from "@/api/problem-text";
import { useAccess } from "@/auth/access";
import { EmptyState } from "@/components/list/list-controls";
import { DateInput } from "@/components/ui/date-input";
import { Button } from "@/components/ui/button";
import { Checkbox, Field, Input, Select, Textarea } from "@/components/ui/form";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import {
  DEFAULT_BILLABLE,
  loadMatter,
  matterCode,
  professionalLabel,
  type ActivityType,
  type MyProfessional,
  type PickedMatter,
  type ProfessionalOption,
  type TimeEntry,
  type TimeEntrySettings,
} from "./api";
import { RejectionDetails } from "./approval-badge";
import { EBILLING_FIELDS, NO_CODES, type EntryCodeValues } from "@/features/ebilling/api";

import { EbillingFields } from "./ebilling-fields";
import { decimalAsClock, formatDuration, MAX_MINUTES, minutesToSave, parseDuration } from "./duration";
import { MatterPicker } from "./matter-picker";
import { ProfessionalPicker } from "./professional-picker";
import type { Timer, TimerList } from "@/features/time-entries/timer-api";

import { timeEntryMessages } from "./messages";
import { useNarrativeSuggestion } from "./narrative-suggestions";
import { foldWord, replaceWordBefore, wordBefore } from "./narrative-shortcut-text";
import type { NarrativeShortcut } from "./narrative-shortcuts-page";
import { shortcutMessages } from "./shortcut-messages";

const FIELDS = [
  "professionalId",
  "billedAsProfessionalId",
  "matterId",
  "activityTypeId",
  "workedOn",
  "minutes",
  "narrative",
  "note",
  "billable",
  "response",
  ...EBILLING_FIELDS,
];

/**
 * The quick add "Lançar horas" form (docs/ux/reference-patterns.md: quick add for the most frequent record), also used
 * to edit an entry. After a new entry is saved it confirms visibly and clears itself, keeping the Professional and the
 * date, so the next entry is typed right away. The server is authoritative; the form mirrors its rules to help.
 */
export function TimeEntryForm({
  entry,
  initialMatterId,
  recordsForOthers,
  billedAsOnly = false,
  me,
  settings,
  today,
  closedThrough = null,
  isClosed = () => false,
  minDay = () => undefined,
  autoFocus,
  onSaved,
  timer,
  onCancel,
  professionalSearchPath,
  onProfessionalChange,
}: {
  entry?: TimeEntry;
  initialMatterId?: string;
  /**
   * The User records time for others: anyone's (time-entries.record-for-others) or their team's (Work Groups, ADR-0043). The
   * Professional is then a picker, searching `professionalSearchPath` (the team) when given.
   */
  recordsForOthers: boolean;
  professionalSearchPath?: string;
  /**
   * Editing someone else's entry with only the right to change who it is billed as (and, with time-entries.set-billable,
   * whether it is billable): every other field is read-only.
   */
  billedAsOnly?: boolean;
  me: MyProfessional | null;
  settings: TimeEntrySettings;
  today: string;
  /** The last day closed by the Cut-off for this User (null when none is, or the User is exempt; ADR-0042). */
  closedThrough?: string | null;
  /** Whether a day is closed for a Professional, Cut-off Unlocks considered. */
  isClosed?: (professionalId: string | null | undefined, day: string) => boolean;
  /** The first day the date field offers for a Professional (unlocks considered). */
  minDay?: (professionalId: string | null | undefined) => string | undefined;
  autoFocus?: boolean;
  onSaved: (entry: TimeEntry) => void;
  onCancel?: () => void;
  /** The Professional the form records for, each time it changes (the page's Cut-off banner follows their Office). */
  onProfessionalChange?: (professionalId: string) => void;
  /** Saving a Timer as an entry (docs/specs/timesheet-productivity.md §3.1): its fields prefill the form, the save goes to the Timer. */
  timer?: Timer;
}) {
  const api = useApiClient();
  const { m, format, date } = useI18n(timeEntryMessages);
  const { m: pm } = useI18n(problemMessages);
  const types = useApi<ActivityType[]>("/api/activity-types?active=true");
  const { can } = useAccess();

  const [professional, setProfessional] = useState<ProfessionalOption | null>(
    entry
      ? { ...entry.professional, displayName: null }
      : me
        ? { id: me.id, initials: me.initials, name: me.person.name, displayName: me.displayName }
        : null,
  );
  const professionalId = professional?.id ?? "";
  useEffect(() => {
    onProfessionalChange?.(professionalId);
    // eslint-disable-next-line react-hooks/exhaustive-deps -- tell the page only when the Professional changes
  }, [professionalId]);
  // Billed as (ADR-0036 §8): only with time-entries.change-billed-as, and never on the User's own time; empty = the worker.
  const [billedAs, setBilledAs] = useState<ProfessionalOption | null>(
    entry?.billedAs && entry.billedAs.id !== entry.professional.id ? { ...entry.billedAs, displayName: null } : null,
  );
  const billedAsRef = useRef<HTMLInputElement>(null);
  // Billed-as and billable change only on Revisão por caso (ADR-0053 §7): the form never sends them.
  const changesBilledAs = false;
  const [matter, setMatter] = useState<PickedMatter | null>(entry?.matter ?? null);
  const [activityTypeId, setActivityTypeId] = useState(entry?.activityType.id ?? timer?.activityTypeId ?? "");
  // E-billing codes (ADR-0037): shown and sent for the Matter's effective Profile; the server ignores them when it is off.
  const [codes, setCodes] = useState<EntryCodeValues>(
    entry?.ebilling
      ? { phase: entry.ebilling.phase, task: entry.ebilling.task, activity: entry.ebilling.activity }
      : NO_CODES,
  );
  const [workedOn, setWorkedOn] = useState(entry?.workedOn ?? timer?.workedOn ?? today);
  /** The Timer's version for its save; read again after a 409. */
  const [timerVersion, setTimerVersion] = useState(timer?.version);
  const [timeText, setTimeText] = useState(
    entry
      ? formatDuration(entry.minutes)
      : timer
        ? formatDuration(Math.max(1, Math.ceil(timer.elapsedSeconds / 60)))
        : "",
  );
  const [timeTouched, setTimeTouched] = useState(false);
  const [narrative, setNarrative] = useState(entry?.narrative ?? timer?.narrative ?? "");
  const [note, setNote] = useState(entry?.note ?? timer?.note ?? "");
  const [showNote, setShowNote] = useState(!!(entry?.note ?? timer?.note));
  // Narrative Suggestions and the Default Narrative (docs/specs/timesheet-productivity.md §3.5), for new entries.
  const {
    suggestion,
    next: nextSuggestion,
    dismiss: dismissSuggestion,
  } = useNarrativeSuggestion(entry ? "" : professionalId, matter?.id, narrative);
  // Narrative Shortcuts (§3.8): the firm's active terms, read once per form; the word before the caret expands with Tab or F9,
  // a Professional's initials with F8 (looked up when asked).
  const { m: sm, format: sformat } = useI18n(shortcutMessages);
  const shortcuts = useApi<NarrativeShortcut[]>("/api/narrative-shortcuts/active");
  const [caret, setCaret] = useState(0);
  const [shortcutNote, setShortcutNote] = useState<string | null>(null);
  const typedWord = wordBefore(narrative, caret);
  const termFor = (word: string) =>
    shortcuts.status === "ok" ? shortcuts.data.find((t) => foldWord(t.abbreviation) === foldWord(word)) : undefined;
  const term = typedWord ? termFor(typedWord.word) : undefined;
  /**
   * Replaces the word before the caret as typing would (an input event), so Ctrl+Z undoes it; where the browser can't, the value
   * is set directly. Only when the field still holds <paramref name="expected"/> with the caret at <paramref name="at"/>: an
   * answer that arrives after the User typed on (F8 looks the initials up) changes nothing.
   */
  const expand = (target: HTMLTextAreaElement, replacement: string, expected: string, at: number) => {
    if (target.value !== expected || target.selectionStart !== at || target.selectionEnd !== at) return;
    const found = wordBefore(expected, at);
    if (!found) return;
    target.focus();
    target.setSelectionRange(found.start, at);
    // execCommand is deprecated but is still the only way to edit a textarea that keeps the browser's undo history.
    const typed = typeof document.execCommand === "function" && document.execCommand("insertText", false, replacement);
    if (!typed) {
      const next = replaceWordBefore(expected, at, replacement);
      if (!next) return;
      setNarrative(next.text);
      setCaret(next.caret);
      requestAnimationFrame(() => target.setSelectionRange(next.caret, next.caret));
    }
    clear("narrative");
  };
  // A Rejected entry: saving it resubmits it, with the worker's optional response (ADR-0042 §5).
  const rejected = entry?.approval?.status === "Rejected";
  const [response, setResponse] = useState("");
  // Billable (ADR-0053 §7): shown read-only; a new entry is billable, an edit keeps it, billing reviewers change it by Matter.
  const setsBillable = false;
  const [billable, setBillable] = useState(entry?.billable ?? DEFAULT_BILLABLE);
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);
  const [notCovered, setNotCovered] = useState(false);
  const [busy, setBusy] = useState(false);
  const formRef = useRef<HTMLFormElement>(null);
  const matterRef = useRef<HTMLInputElement>(null);
  const professionalRef = useRef<HTMLInputElement>(null);
  const activityRef = useRef<HTMLSelectElement>(null);

  const startMatterId = initialMatterId ?? timer?.matterId ?? undefined;
  useEffect(() => {
    if (entry || !startMatterId) {
      if (autoFocus) matterRef.current?.focus();
      return;
    }
    let current = true;
    void loadMatter(api, startMatterId).then((picked) => {
      if (!current || !picked) return;
      setMatter(picked);
      if (autoFocus) activityRef.current?.focus();
    });
    return () => {
      current = false;
    };
  }, [api, entry, startMatterId, autoFocus]);

  const maxMinutes = Math.min(settings.maxMinutesPerDay || MAX_MINUTES, MAX_MINUTES);
  const parsed = parseDuration(timeText);
  // An edited entry keeps its stored minutes until its time is retyped: only newly typed time is rounded (ADR-0034 §3).
  const rounded = minutesToSave(timeText, entry?.minutes ?? null, settings.incrementMinutes);
  const liveTimeError =
    rounded !== null && rounded > maxMinutes
      ? pm["invalid-duration"]
      : timeTouched && timeText.trim() && parsed === null
        ? m.timeInvalid
        : undefined;
  const timeHelp =
    rounded !== null && rounded <= maxMinutes
      ? rounded !== parsed
        ? format(m.timeRoundedUp, { value: formatDuration(rounded), increment: settings.incrementMinutes })
        : format(m.timeIs, { value: formatDuration(rounded) })
      : m.timeHelp;
  const decimalHint = rounded !== null && rounded <= maxMinutes ? decimalAsClock(timeText) : null;
  // A closed Matter refuses only dates after its close date; with no close date it accepts any past date (as LD12).
  // The exemption time-entries.closed-matter lifts the limit (ADR-0036).
  const closedLimit =
    matter?.closed && matter.closedOn && matter.closedOn < today && !can("time-entries.closed-matter")
      ? matter.closedOn
      : null;
  // Future days only on the Complementary Time Client's Matters (Tenant Setting, LegalDesk 12 CLIENTE_TEMPOCOMP).
  const futureAllowed =
    !!matter && !!settings.complementaryTimeClientId && matter.clientId === settings.complementaryTimeClientId;
  const dateMax = closedLimit ?? (futureAllowed ? undefined : today);
  const blocked = matter?.timeEntriesBlocked ?? false;

  const typeOptions = types.status === "ok" ? [...types.data] : [];
  if (entry && !typeOptions.some((t) => t.id === entry.activityType.id)) {
    typeOptions.push({ ...entry.activityType, version: 0, active: false, legacyId: null });
  }

  const clear = (field: string) => setErrors((e) => (e[field] ? { ...e, [field]: "" } : e));
  const problemText = (p: ApiProblem) => describe(p, pm, date, pm.endOfDay);
  const focusFirstError = () =>
    setTimeout(() => formRef.current?.querySelector<HTMLElement>("[aria-invalid='true']")?.focus(), 0);

  function validate(): Record<string, string> {
    const found: Record<string, string> = {};
    if (!professionalId) found.professionalId = pm.required;
    if (!matter) found.matterId = pm.required;
    else if (blocked) found.matterId = pm["matter-time-entries-blocked"];
    if (!activityTypeId) found.activityTypeId = pm.required;
    if (!workedOn) found.workedOn = pm.required;
    else if (workedOn > today && !futureAllowed) found.workedOn = pm["future-date"];
    else if (closedLimit && workedOn > closedLimit) found.workedOn = pm["matter-closed"];
    else if (closedThrough && isClosed(professionalId, workedOn) && workedOn !== entry?.workedOn)
      found.workedOn = format(m.periodClosedThrough, { date: date(closedThrough) });
    if (rounded === null) found.minutes = timeText.trim() ? m.timeInvalid : pm.required;
    else if (rounded > maxMinutes) found.minutes = pm["invalid-duration"];
    if (!narrative.trim()) found.narrative = pm.required;
    else if (narrative.length > 4000) found.narrative = pm["too-long"];
    if (note.length > 2000) found.note = pm["too-long"];
    if (response.length > 2000) found.response = pm["too-long"];
    return found;
  }

  async function submit() {
    setBanner(null);
    const found = validate();
    if (Object.keys(found).length) {
      setErrors(found);
      setTimeTouched(true);
      setBanner({ kind: "error", text: pm.attention });
      focusFirstError();
      return;
    }
    setBusy(true);
    const body = {
      version: entry?.version,
      professionalId,
      matterId: matter!.id,
      activityTypeId,
      workedOn,
      minutes: rounded,
      narrative: narrative.trim(),
      note: note.trim() || null,
      ...(rejected ? { response: response.trim() || null } : {}),
      ebilling: codes,
      ...(setsBillable ? { billable } : {}),
      // Sent only when this User may change it; otherwise the server keeps the default (the worker, or the current one).
      ...(changesBilledAs ? { billedAsProfessionalId: billedAs?.id ?? professionalId } : {}),
    };
    const result = entry
      ? await api.put<TimeEntry>(`/api/time-entries/${entry.id}`, body)
      : timer
        ? await api.post<TimeEntry>(`/api/timers/${timer.id}/save`, { ...body, version: timerVersion })
        : await api.post<TimeEntry>("/api/time-entries", body);
    setBusy(false);
    if (!result.ok && timer && result.status === 409) {
      // The Timer changed since the form opened: read it again, so the next save sends its current version.
      const fresh = await api.get<TimerList>("/api/timers");
      const now = fresh.ok ? fresh.data.timers.find((t) => t.id === timer.id) : undefined;
      if (now) setTimerVersion(now.version);
      setBanner({ kind: "error", text: now ? m.timerChanged : m.timerGone });
      return;
    }
    if (!result.ok) {
      const onFields = result.problems.filter((p) => FIELDS.includes(p.path));
      const elsewhere = result.problems.filter((p) => !FIELDS.includes(p.path));
      setErrors(Object.fromEntries(onFields.map((p) => [p.path, problemText(p)])));
      setBanner({
        kind: "error",
        text:
          result.status === 409
            ? pm.conflict
            : elsewhere.length
              ? elsewhere.map(problemText).join(" ")
              : onFields.length
                ? pm.attention
                : result.message,
      });
      focusFirstError();
      return;
    }
    setErrors({});
    setNotCovered(!!result.data.warnings?.includes("not-covered"));
    onSaved(result.data);
    if (entry) return;
    const saved = result.data;
    setBanner({
      kind: "ok",
      text: format(m.entrySaved, {
        time: formatDuration(saved.minutes),
        matter: matterCode(saved.matter),
        activity: saved.activityType.name,
      }),
    });
    // Ready for the next entry: same Professional and date (and the Matter it was opened for).
    if (!initialMatterId) setMatter(null);
    setActivityTypeId("");
    setTimeText("");
    setTimeTouched(false);
    setNarrative("");
    setNote("");
    setShowNote(false);
    setBillable(DEFAULT_BILLABLE);
    setCodes(NO_CODES);
    setTimeout(() => (initialMatterId ? activityRef.current : matterRef.current)?.focus(), 0);
  }

  if (types.status === "ok" && typeOptions.length === 0) {
    return (
      <EmptyState
        icon="work_history"
        title={m.noActivityTypesTitle}
        body={can("activity-types.manage") ? m.noActivityTypesAdmin : m.noActivityTypesUser}
        action={
          can("activity-types.manage") && (
            <Button asChild>
              <Link to="/time-entries/activity-types">
                <Icon name="add" /> {m.newActivityType}
              </Link>
            </Button>
          )
        }
      />
    );
  }

  const billedAsField = changesBilledAs && (
    <Field
      key="billed-as"
      id="te-billed-as"
      label={m.billedAs}
      help={m.billedAsHelp}
      error={errors.billedAsProfessionalId}
      className="lg:col-span-2"
    >
      <ProfessionalPicker
        value={billedAs}
        inputRef={billedAsRef}
        placeholder={professional ? professionalLabel(professional) : undefined}
        onChange={(picked) => {
          setBilledAs(picked);
          clear("billedAsProfessionalId");
          if (!picked) setTimeout(() => billedAsRef.current?.focus(), 0);
        }}
      />
    </Field>
  );

  return (
    <form
      ref={formRef}
      noValidate
      data-tour="time-entry-form"
      aria-label={entry ? m.editEntry : m.recordTime}
      className="flex flex-col gap-3 rounded-lg border bg-card p-4"
      onSubmit={(e) => {
        e.preventDefault();
        void submit();
      }}
    >
      {notCovered && (
        <p role="alert" className="rounded-sm border border-warning p-2 text-sm" data-testid="not-covered-warning">
          <Icon name="warning" className="mr-1 align-[-2px]" />
          {m.notCoveredWarning}
        </p>
      )}
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-sm text-destructive" : "text-sm font-semibold text-success"}
        >
          {banner.kind === "ok" && <Icon name="check_circle" className="mr-1 align-[-2px]" />}
          {banner.text}
        </p>
      )}
      {rejected && entry && (
        <div
          role="note"
          className="flex flex-col gap-1 rounded-sm border border-warning p-2 text-sm"
          data-testid="rejected-notice"
        >
          <p className="font-semibold">
            <Icon name="undo" className="mr-1 align-[-2px]" />
            {m.rejectedHeading}
          </p>
          <RejectionDetails approval={entry.approval} />
        </div>
      )}
      {billedAsOnly && billedAsField}
      <fieldset disabled={billedAsOnly} className="grid gap-3 sm:grid-cols-2 lg:grid-cols-6">
        <Field
          id="te-professional"
          label={m.professional}
          required
          help={m.professionalHelp}
          error={errors.professionalId}
          className="lg:col-span-2"
        >
          {recordsForOthers ? (
            <ProfessionalPicker
              value={professional}
              inputRef={professionalRef}
              searchPath={professionalSearchPath}
              onChange={(picked) => {
                setProfessional(picked);
                clear("professionalId");
                if (!picked) setTimeout(() => professionalRef.current?.focus(), 0);
              }}
            />
          ) : (
            <Input readOnly value={me ? professionalLabel({ ...me, name: me.person.name }) : ""} />
          )}
        </Field>
        {!billedAsOnly && billedAsField}
        <Field
          id="te-matter"
          label={m.matter}
          required
          help={m.matterHelp}
          error={errors.matterId}
          className="lg:col-span-4"
        >
          <MatterPicker
            value={matter}
            inputRef={matterRef}
            forTime={{ professionalId: professionalId || undefined, workedOn: workedOn || undefined }}
            onChange={(picked) => {
              // Another Matter may use another Code Set, or none: its codes are chosen again.
              if (picked?.id !== matter?.id) setCodes(NO_CODES);
              setMatter(picked);
              clear("matterId");
              if (!picked) setTimeout(() => matterRef.current?.focus(), 0);
            }}
          />
        </Field>
        <EbillingFields
          matterId={matter?.id ?? null}
          value={codes}
          onChange={(next) => {
            setCodes(next);
            EBILLING_FIELDS.forEach(clear);
          }}
          errors={errors}
        />
        {blocked && (
          <p role="alert" className="text-sm text-destructive sm:col-span-2 lg:col-span-6">
            <Icon name="block" className="mr-1 align-[-2px]" />
            {pm["matter-time-entries-blocked"]}
          </p>
        )}
        {matter?.closed && (
          <p className="text-sm text-warning sm:col-span-2 lg:col-span-6">
            <Icon name="info" className="mr-1 align-[-2px]" />
            {matter.closedOn ? format(m.matterClosedNotice, { date: date(matter.closedOn) }) : m.matterClosedNoDate}
          </p>
        )}
        <Field
          id="te-activity"
          label={m.activityType}
          required
          help={m.activityTypeHelp}
          error={errors.activityTypeId}
          className="lg:col-span-2"
        >
          <Select
            ref={activityRef}
            value={activityTypeId}
            onChange={(e) => {
              // The type's Default Narrative fills an empty narrative, or replaces the previous type's untouched default.
              const before = typeOptions.find((t) => t.id === activityTypeId)?.defaultNarrative ?? "";
              const after = typeOptions.find((t) => t.id === e.target.value)?.defaultNarrative ?? "";
              if (!entry && after && (!narrative.trim() || narrative === before)) setNarrative(after);
              setActivityTypeId(e.target.value);
              clear("activityTypeId");
            }}
          >
            <option value="">{types.status === "loading" ? m.loading : m.chooseActivityType}</option>
            {typeOptions.map((t) => (
              <option key={t.id} value={t.id}>
                {t.name}
              </option>
            ))}
          </Select>
        </Field>
        <Field
          id="te-date"
          label={m.date}
          required
          help={[
            m.dateHelp,
            futureAllowed ? m.futureDaysAllowed : null,
            closedThrough ? format(m.periodClosedThrough, { date: date(closedThrough) }) : null,
          ]
            .filter(Boolean)
            .join(" ")}
          error={errors.workedOn}
          className="lg:col-span-2"
        >
          <DateInput
            max={dateMax}
            min={minDay(professionalId)}
            value={workedOn}
            onChange={(e) => {
              setWorkedOn(e.target.value);
              clear("workedOn");
            }}
          />
        </Field>
        <Field
          id="te-time"
          label={m.time}
          required
          help={[
            timeHelp,
            decimalHint ? format(m.timeDecimalHint, { clock: decimalHint }) : "",
            // A Timer that ran past midnight records its start day (owner, 2026-12-01); the User may change the date.
            timer && timer.workedOn < today && workedOn === timer.workedOn ? m.timerPastMidnight : "",
          ]
            .filter(Boolean)
            .join(" ")}
          error={errors.minutes || liveTimeError}
          className="lg:col-span-2"
        >
          <Input
            inputMode="decimal"
            autoComplete="off"
            placeholder="1:30"
            value={timeText}
            onChange={(e) => {
              setTimeText(e.target.value);
              clear("minutes");
            }}
            onBlur={() => setTimeTouched(true)}
          />
        </Field>
        <Field
          id="te-narrative"
          label={m.narrative}
          required
          help={
            shortcutNote ??
            (term && typedWord
              ? sformat(sm.expandHint, { word: typedWord.word, text: term.expansion })
              : suggestion
                ? `${m.suggestionHint}: “${suggestion}”`
                : m.narrativeHelp)
          }
          error={errors.narrative}
          className="sm:col-span-2 lg:col-span-6"
        >
          <Textarea
            rows={3}
            maxLength={4000}
            value={narrative}
            data-tour="narrative"
            onKeyDown={(e) => {
              const target = e.currentTarget;
              const value = target.value;
              const at = target.selectionStart;
              const found = target.selectionEnd === at ? wordBefore(value, at) : null;
              // F9 or Tab: the firm's term before the caret; F8: a Professional's initials (LegalDesk 12's keys).
              if (found && (e.key === "F9" || (e.key === "Tab" && !e.shiftKey && termFor(found.word)))) {
                const t = termFor(found.word);
                e.preventDefault();
                if (t) expand(target, t.expansion, value, at);
                else setShortcutNote(sformat(sm.notFound, { word: found.word }));
                return;
              }
              if (e.key === "F8" && found) {
                e.preventDefault();
                void api
                  .get<{
                    items: ProfessionalOption[];
                  }>(`/api/professionals?status=Active&pageSize=8&search=${encodeURIComponent(found.word)}`)
                  .then((r) => {
                    const p = r.ok
                      ? r.data.items.find((x) => foldWord(x.initials) === foldWord(found.word))
                      : undefined;
                    const name = p?.displayName ?? p?.name;
                    if (name) expand(target, name, value, at);
                    else setShortcutNote(sformat(sm.notFound, { word: found.word }));
                  });
                return;
              }
              if (!suggestion) return;
              if (e.key === "Tab" && !e.shiftKey && !e.altKey && !e.ctrlKey && !e.metaKey) {
                e.preventDefault();
                setNarrative(suggestion);
                clear("narrative");
              } else if (e.key === "ArrowDown" && e.altKey) {
                e.preventDefault();
                nextSuggestion();
              } else if (e.key === "Escape") {
                e.stopPropagation();
                dismissSuggestion();
              }
            }}
            onChange={(e) => {
              setNarrative(e.target.value);
              setCaret(e.target.selectionStart);
              setShortcutNote(null);
              clear("narrative");
            }}
            onSelect={(e) => setCaret(e.currentTarget.selectionStart)}
          />
        </Field>
        {showNote ? (
          <Field
            id="te-note"
            label={m.note}
            help={m.noteHelp}
            error={errors.note}
            className="sm:col-span-2 lg:col-span-6"
          >
            <Textarea
              rows={2}
              maxLength={2000}
              className="min-h-14"
              value={note}
              onChange={(e) => {
                setNote(e.target.value);
                clear("note");
              }}
            />
          </Field>
        ) : (
          <div className="sm:col-span-2 lg:col-span-6">
            <Button type="button" variant="ghost" size="sm" onClick={() => setShowNote(true)}>
              <Icon name="add" size="sm" /> {m.addNote}
            </Button>
          </div>
        )}
        {rejected && (
          <Field
            id="te-response"
            label={m.response}
            help={m.responseHelp}
            error={errors.response}
            className="sm:col-span-2 lg:col-span-6"
          >
            <Textarea
              rows={2}
              maxLength={2000}
              className="min-h-14"
              value={response}
              onChange={(e) => {
                setResponse(e.target.value);
                clear("response");
              }}
            />
          </Field>
        )}
      </fieldset>
      <div className="flex flex-wrap items-center gap-3">
        <div className="mr-auto flex flex-col gap-1" data-field="te-billable">
          <label className="flex items-center gap-2 text-sm">
            <Checkbox
              name="billable"
              disabled={!setsBillable}
              checked={billable}
              aria-describedby={!setsBillable ? "te-billable-help" : undefined}
              aria-invalid={errors.billable ? true : undefined}
              onChange={(e) => {
                setBillable(e.target.checked);
                clear("billable");
              }}
            />
            {m.billable}
          </label>
          {!setsBillable && (
            <p id="te-billable-help" className="text-xs text-muted-foreground">
              {m.billableLocked}
            </p>
          )}
          {errors.billable && (
            <p role="alert" className="text-xs text-destructive">
              {errors.billable}
            </p>
          )}
        </div>
        {onCancel && (
          <Button type="button" variant="ghost" onClick={onCancel}>
            {m.cancel}
          </Button>
        )}
        <Button type="submit" disabled={busy || blocked}>
          <Icon name="save" /> {entry ? m.save : m.saveEntry}
        </Button>
      </div>
    </form>
  );
}
