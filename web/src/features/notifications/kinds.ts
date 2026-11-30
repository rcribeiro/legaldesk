import { exportMessages } from "@/features/exports/messages";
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
};
