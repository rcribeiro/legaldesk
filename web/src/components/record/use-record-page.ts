import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";

import { useConfirm, type ConfirmOptions } from "@/components/ui/confirm-dialog";
import { useI18n } from "@/i18n/i18n";

import { recordMessages } from "./messages";
import {
  sectionMarks,
  visibleProblems,
  type RecordChange,
  type RecordProblem,
  type RecordSectionInfo,
  type SectionMark,
} from "./record-state";

export type RecordPageOptions = {
  /** The record's sections in page order; for a Layout, its visible sections (`layoutSections`). */
  sections: RecordSectionInfo[];
  /** Every field (or list row) that differs from what is saved. */
  changes: RecordChange[];
  /** Missing or invalid fields: the form's own checks, plus the last save's refusals marked `server`. */
  problems: RecordProblem[];
  /** Sends the record. Called by Salvar and Ctrl+S only when the form's own checks pass and something changed. */
  onSave: () => void | Promise<void>;
  /** Puts the draft back to what is saved (after the User confirmed Descartar). */
  onDiscard: () => void;
  busy?: boolean;
  /** When this page last saved the record (ISO), for "Tudo salvo às 10:42". */
  savedAt?: string | null;
  /** Why the record can't be changed here: the save bar says it and Salvar stays off. */
  readOnlyReason?: string | null;
};

export type RecordPageState = RecordPageOptions & {
  /** The problems the User sees now (see `visibleProblems`). */
  shown: RecordProblem[];
  marks: Map<string, SectionMark>;
  /** The message to show under a field, by the id of its control. */
  error: (field: string) => string | undefined;
  /** Notes that the User left a field (its own problems show from then on). */
  touch: (field: string) => void;
  save: () => void;
  discard: () => void;
  /** Lets the next navigation through without asking (after a save that moves to the saved record). */
  allowLeave: () => void;
  /** Whether leaving now would lose changes. */
  mustAsk: () => boolean;
  confirm: (options: ConfirmOptions) => Promise<boolean>;
  dialog: ReactNode;
};

/** The section element of a record page, by section key. */
export const sectionId = (key: string) => `record-section-${key}`;

const smooth = (): ScrollBehavior =>
  (window.matchMedia?.("(prefers-reduced-motion: reduce)").matches ?? false) ? "auto" : "smooth";

/**
 * Brings a field into view inside the record page's scrolling region and focuses it; a problem without a control of its own
 * (a whole list) focuses its section's heading instead.
 */
export function focusField(field: string, section?: string) {
  const control = document.getElementById(field);
  const target = control ?? (section ? document.getElementById(`${sectionId(section)}-title`) : null);
  if (!target) return;
  target.scrollIntoView({ block: "center", behavior: smooth() });
  target.focus({ preventScroll: true });
}

/**
 * The state of a record page: which problems show, the save and discard flows (Descartar asks first), and the leave guard's
 * refresh-or-close half (`beforeunload`; the in-app half is `RecordPage`'s blocker). Render the result with `<RecordPage>`.
 */
export function useRecordPage(options: RecordPageOptions): RecordPageState {
  const { m, format } = useI18n(recordMessages);
  const { confirm, dialog } = useConfirm();
  const [touched, setTouched] = useState<ReadonlySet<string>>(new Set());
  const [attempted, setAttempted] = useState(false);
  const { changes, problems, sections, onSave, onDiscard, busy, readOnlyReason, savedAt } = options;
  const dirty = changes.length > 0 && !readOnlyReason;
  const allowed = useRef(false);
  const dirtyRef = useRef(dirty);
  const focusServer = useRef(false);

  useEffect(() => {
    dirtyRef.current = dirty;
    if (dirty) allowed.current = false;
  }, [dirty]);

  // A new save starts the checks over: a field emptied afterwards shows its message when left, not at once.
  const [checkedSince, setCheckedSince] = useState(savedAt);
  if (checkedSince !== savedAt) {
    setCheckedSince(savedAt);
    setTouched(new Set());
    setAttempted(false);
  }

  useEffect(() => {
    if (!dirty) return;
    const onBeforeUnload = (e: BeforeUnloadEvent) => {
      if (allowed.current) return;
      e.preventDefault();
      e.returnValue = "";
    };
    window.addEventListener("beforeunload", onBeforeUnload);
    return () => window.removeEventListener("beforeunload", onBeforeUnload);
  }, [dirty]);

  // After a refused save, the first refused field takes the focus, as the form's own problems do.
  const firstServer = problems.find((p) => p.server);
  useEffect(() => {
    if (!focusServer.current || !firstServer) return;
    focusServer.current = false;
    focusField(firstServer.field, firstServer.section);
  }, [firstServer]);

  const shown = useMemo(() => visibleProblems(problems, touched, attempted), [problems, touched, attempted]);
  const marks = useMemo(() => sectionMarks(sections, changes, shown), [sections, changes, shown]);

  const save = useCallback(() => {
    if (busy || readOnlyReason) return;
    setAttempted(true);
    const own = problems.find((p) => !p.server);
    if (own) {
      focusField(own.field, own.section);
      return;
    }
    if (changes.length === 0) return;
    focusServer.current = true;
    void onSave();
  }, [busy, readOnlyReason, problems, changes.length, onSave]);

  const discard = useCallback(() => {
    if (changes.length === 0 || busy) return;
    const count = changes.length;
    void confirm({
      title: count === 1 ? m.discardTitleOne : format(m.discardTitleMany, { count }),
      description: m.discardBody,
      confirmLabel: m.discard,
      cancelLabel: m.keepEditing,
      destructive: true,
    }).then((ok) => {
      if (!ok) return;
      setTouched(new Set());
      setAttempted(false);
      onDiscard();
    });
  }, [changes.length, busy, confirm, m, format, onDiscard]);

  const touch = useCallback((field: string) => setTouched((t) => (t.has(field) ? t : new Set(t).add(field))), []);

  return {
    ...options,
    shown,
    marks,
    error: (field) => shown.find((p) => p.field === field)?.message,
    touch,
    save,
    discard,
    allowLeave: () => {
      allowed.current = true;
    },
    mustAsk: () => dirtyRef.current && !allowed.current,
    confirm,
    dialog,
  };
}
