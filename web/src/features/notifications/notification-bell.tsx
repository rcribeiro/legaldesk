import { Popover } from "radix-ui";
import { useCallback, useEffect, useState } from "react";
import { Link, useNavigate } from "react-router";

import { useApiClient } from "@/api/http";
import { Button } from "@/components/ui/button";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import type { KindText, NotificationItem } from "./kinds";
import { notificationMessages } from "./messages";

/** How often the unread count is read while the page is visible. */
const POLL_MS = 60_000;

/** Another part of the app (e.g. an Export that just ended) asks the bell to read its count now. */
export const NOTIFICATIONS_CHANGED = "legaldesk:notifications-changed";

/**
 * The bell in the header (ADR-0047 §10): the unread count, read every minute while the page is visible and when it comes back,
 * and the latest notifications in a popover. Opening one marks it read and goes to the page it links to.
 */
export function NotificationBell() {
  const api = useApiClient();
  const navigate = useNavigate();
  const { m, format, count, dateTime, locale } = useI18n(notificationMessages);
  const [unread, setUnread] = useState(0);
  const [items, setItems] = useState<NotificationItem[] | null>(null);
  const [failed, setFailed] = useState(false);
  const [open, setOpen] = useState(false);
  // Each kind's texts load with the first list, not with the shell (every Feature's bell texts would weigh on the entry bundle).
  const [kinds, setKinds] = useState<Record<string, KindText> | null>(null);

  const readCount = useCallback(async () => {
    const result = await api.get<{ unread: number }>("/api/notifications/unread-count");
    if (result.ok) setUnread(result.data.unread);
  }, [api]);

  const readList = useCallback(async () => {
    const [result, texts] = await Promise.all([
      api.get<{ unread: number; items: NotificationItem[] }>("/api/notifications"),
      import("./kinds").then((k) => k.NOTIFICATION_KINDS),
    ]);
    setKinds(texts);
    setFailed(!result.ok);
    if (result.ok) {
      setItems(result.data.items);
      setUnread(result.data.unread);
    }
  }, [api]);

  useEffect(() => {
    const tick = () => {
      if (document.visibilityState === "visible") void readCount();
    };
    tick();
    const timer = window.setInterval(tick, POLL_MS);
    document.addEventListener("visibilitychange", tick);
    window.addEventListener(NOTIFICATIONS_CHANGED, tick);
    return () => {
      window.clearInterval(timer);
      document.removeEventListener("visibilitychange", tick);
      window.removeEventListener(NOTIFICATIONS_CHANGED, tick);
    };
  }, [readCount]);

  function onOpenChange(next: boolean) {
    setOpen(next);
    if (next) void readList();
  }

  async function openItem(item: NotificationItem) {
    if (!item.readAt) await api.post(`/api/notifications/${item.id}/read`);
    setOpen(false);
    void readCount();
    navigate(item.link);
  }

  async function markAll() {
    await api.post("/api/notifications/read-all");
    await readList();
  }

  const label = unread > 0 ? format(m.bellUnread, { count: count(unread) }) : m.bell;
  const textOf = (item: NotificationItem) => kinds?.[item.kind]?.text(item.values, locale, count) ?? m.unknownKind;

  return (
    <Popover.Root open={open} onOpenChange={onOpenChange}>
      <Popover.Trigger asChild>
        <Button
          variant="header"
          className="relative h-[50px] w-11 p-0 sm:w-[50px]"
          aria-label={label}
          title={label}
          data-tour="notification-bell"
        >
          <Icon name={unread > 0 ? "notifications_active" : "notifications"} size="lg" />
          {unread > 0 && (
            <span
              aria-hidden
              data-testid="notification-unread"
              className="absolute top-2 right-1.5 min-w-4 rounded-full bg-destructive-surface px-1 text-[10px] leading-4 font-semibold text-[var(--ds-foreground-light)]"
            >
              {unread > 99 ? "99+" : unread}
            </span>
          )}
        </Button>
      </Popover.Trigger>
      <Popover.Portal>
        <Popover.Content
          align="end"
          sideOffset={0}
          aria-label={m.bell}
          className="z-50 flex max-h-[70vh] w-80 flex-col rounded-b-lg border bg-popover text-sm text-popover-foreground shadow-[var(--ds-elevation-sm)]"
        >
          <div className="flex items-center gap-2 border-b px-3 py-2">
            <span className="mr-auto font-semibold">{m.bell}</span>
            <Button variant="ghost" size="sm" onClick={() => void markAll()} disabled={unread === 0}>
              {m.markAllRead}
            </Button>
          </div>
          <ul className="flex-1 overflow-y-auto" aria-live="polite">
            {failed && (
              <li role="alert" className="px-3 py-4 text-muted-foreground">
                {m.loadError}
              </li>
            )}
            {items?.length === 0 && <li className="px-3 py-4 text-muted-foreground">{m.noNotifications}</li>}
            {items?.map((item) => (
              <li key={item.id} className="border-b last:border-b-0">
                <button
                  type="button"
                  className="flex w-full flex-col items-start gap-1 px-3 py-2 text-left outline-none hover:bg-accent focus-visible:bg-accent"
                  onClick={() => void openItem(item)}
                >
                  <span className={item.readAt ? "" : "font-semibold"}>{textOf(item)}</span>
                  <span className="text-xs text-muted-foreground">{dateTime(item.createdAt)}</span>
                </button>
              </li>
            ))}
          </ul>
          <Link
            to="/preferences/notifications"
            className="border-t px-3 py-2 text-primary underline-offset-2 hover:underline"
            onClick={() => setOpen(false)}
          >
            {m.preferencesLink}
          </Link>
        </Popover.Content>
      </Popover.Portal>
    </Popover.Root>
  );
}
