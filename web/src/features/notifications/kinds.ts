import { exportMessages } from "@/features/exports/messages";
import { holidayNotificationMessages } from "@/features/firm-holidays/notification-messages";
import { documentMessages } from "@/features/invoices/documents-messages";
import { approvalNotificationMessages } from "@/features/time-entries/approval-notification-messages";
import { reminderMessages } from "@/features/time-entries/reminder-messages";
import { sharedNotificationMessages } from "@/features/time-entries/shared-notification-messages";
import { interpolate, type Locale } from "@/i18n/locale";

/** A notification as the API returns it. */
export type NotificationItem = {
  id: string;
  kind: string;
  values: Record<string, string>;
  link: string;
  createdAt: string;
  readAt: string | null;
};

/** How a notification kind reads in the bell and in Preferências › Notificações, in each language. */
export type KindText = {
  /** The event's name in the preferences list. */
  label: Record<Locale, string>;
  /** The bell's text, from the notification's values. */
  text: (values: Record<string, string>, locale: Locale, count: (n: number) => string) => string;
};

/**
 * Every notification kind the web knows, by key (the API's `NotificationKind.Key`). A Feature that raises notifications adds its
 * kinds here; a kind missing from this table still shows, with a generic text.
 */
export const NOTIFICATION_KINDS: Record<string, KindText> = {
  // A Draft Invoice's or Invoice's PDF failed after its retries (invoices.md §3.8.4): its number, and whether it is a Draft.
  "invoices.document-failed": {
    label: {
      "pt-BR": documentMessages["pt-BR"].kindLabel,
      en: documentMessages.en.kindLabel,
      es: documentMessages.es.kindLabel,
    },
    text: (values, locale) => {
      const m = documentMessages[locale];
      return interpolate(values.document === "draft-invoice" ? m.notifyDraft : m.notifyInvoice, {
        number: values.number ?? "",
      });
    },
  },
  // An Export ended (ADR-0048 §7): the list's name comes in the values, in each language.
  "export.finished": {
    label: {
      "pt-BR": exportMessages["pt-BR"].kindLabel,
      en: exportMessages.en.kindLabel,
      es: exportMessages.es.kindLabel,
    },
    text: (values, locale, count) => {
      const m = exportMessages[locale];
      const list = values[`name.${locale}`] ?? values["name.pt-BR"] ?? values.list ?? "";
      const template =
        values.outcome === "ready" ? m.notifyReady : values.outcome === "canceled" ? m.notifyCanceled : m.notifyFailed;
      return interpolate(template, { list, count: count(Number(values.rows ?? 0)) });
    },
  },
  // The yearly holiday reminder (ADR-0054 §11): next year's holidays are missing, or its national holidays were added.
  "calendar.holidays": {
    label: {
      "pt-BR": holidayNotificationMessages["pt-BR"].kindLabel,
      en: holidayNotificationMessages.en.kindLabel,
      es: holidayNotificationMessages.es.kindLabel,
    },
    text: (values, locale) => {
      const m = holidayNotificationMessages[locale];
      const added = Number(values.added ?? 0);
      return interpolate(added > 0 ? m.notifyAdded : m.notifyMissing, {
        year: values.year ?? "",
        added: String(added),
      });
    },
  },
  // A reviewer rejected some of the User's time entries (ADR-0042 §5): how many and the last day to fix them.
  "time-entries.rejected": {
    label: {
      "pt-BR": approvalNotificationMessages["pt-BR"].kindLabel,
      en: approvalNotificationMessages.en.kindLabel,
      es: approvalNotificationMessages.es.kindLabel,
    },
    text: (values, locale, count) => {
      const m = approvalNotificationMessages[locale];
      const n = Number(values.count ?? 0);
      const fixBy = /^\d{4}-\d{2}-\d{2}$/.test(values.fixBy ?? "")
        ? new Intl.DateTimeFormat(locale, { timeZone: "UTC" }).format(new Date(`${values.fixBy}T00:00:00Z`))
        : "";
      return interpolate(n === 1 ? m.notifyOne : m.notifyMany, { count: count(n), date: fixBy });
    },
  },
  // A colleague shared a time entry with the User (docs/specs/timesheet-productivity.md §3.10): who and the day, nothing else.
  "time-entries.shared": {
    label: {
      "pt-BR": sharedNotificationMessages["pt-BR"].kindLabel,
      en: sharedNotificationMessages.en.kindLabel,
      es: sharedNotificationMessages.es.kindLabel,
    },
    text: (values, locale) =>
      interpolate(sharedNotificationMessages[locale].notify, {
        who: values.offeredBy ?? "",
        day: isoDay(values.day, locale),
      }),
  },
  // A change of the User's entry couldn't reach a colleague's accepted copy (spec §3.10): which colleague and the day.
  "time-entries.shared-sync-refused": {
    label: {
      "pt-BR": sharedNotificationMessages["pt-BR"].syncLabel,
      en: sharedNotificationMessages.en.syncLabel,
      es: sharedNotificationMessages.es.syncLabel,
    },
    text: (values, locale) =>
      interpolate(sharedNotificationMessages[locale].syncNotify, {
        who: values.colleague ?? "",
        day: isoDay(values.day, locale),
      }),
  },
  // Missing Time Reminders (docs/specs/timesheet-productivity.md §3.3): the User's missing days, and a Leader's team digest.
  "time-entries.missing-time": {
    label: {
      "pt-BR": reminderMessages["pt-BR"].reminderKind,
      en: reminderMessages.en.reminderKind,
      es: reminderMessages.es.reminderKind,
    },
    text: (values, locale, count) =>
      interpolate(reminderMessages[locale].reminderText, {
        missing: values.missing ?? "",
        days: count(Number(values.days ?? 0)),
        date: /^\d{4}-\d{2}-\d{2}$/.test(values.firstDay ?? "")
          ? new Intl.DateTimeFormat(locale, { timeZone: "UTC" }).format(new Date(`${values.firstDay}T00:00:00Z`))
          : "",
      }),
  },
  "time-entries.team-missing-time": {
    label: {
      "pt-BR": reminderMessages["pt-BR"].digestKind,
      en: reminderMessages.en.digestKind,
      es: reminderMessages.es.digestKind,
    },
    text: (values, locale, count) =>
      interpolate(reminderMessages[locale].digestText, {
        members: count(Number(values.members ?? 0)),
        missing: values.missing ?? "",
      }),
  },
};

/** An ISO day from a notification's values, as a date in the User's language; empty when absent. */
function isoDay(value: string | undefined, locale: Locale): string {
  return /^\d{4}-\d{2}-\d{2}$/.test(value ?? "")
    ? new Intl.DateTimeFormat(locale, { timeZone: "UTC" }).format(new Date(`${value}T00:00:00Z`))
    : "";
}
