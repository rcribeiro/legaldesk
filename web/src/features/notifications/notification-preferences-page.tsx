import { useState } from "react";

import { useApiClient } from "@/api/http";
import { EmptyState, SkeletonRows } from "@/components/list/list-controls";
import { Checkbox } from "@/components/ui/form";
import { Table, Td, Th } from "@/components/ui/table";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";
import { ReminderPreferences } from "@/features/time-entries/reminder-preferences";

import { NOTIFICATION_KINDS } from "./kinds";
import { notificationMessages } from "./messages";

type Preference = { kind: string; inApp: boolean; email: boolean; emailByDefault: boolean };

/** Preferências › Notificações: per event, in the bell and by e-mail (ADR-0047 §10). Each User sets only their own. */
export function NotificationPreferencesPage() {
  const api = useApiClient();
  const { m, format, locale } = useI18n(notificationMessages);
  const list = useApi<Preference[]>("/api/notifications/preferences");
  const [changed, setChanged] = useState<Record<string, Preference>>({});
  const [banner, setBanner] = useState<{ kind: "ok" | "error"; text: string } | null>(null);

  async function save(next: Preference) {
    setChanged((c) => ({ ...c, [next.kind]: next }));
    const result = await api.put(`/api/notifications/preferences/${encodeURIComponent(next.kind)}`, {
      inApp: next.inApp,
      email: next.email,
    });
    setBanner(result.ok ? { kind: "ok", text: m.saved } : { kind: "error", text: m.saveError });
  }

  const rows = list.status === "ok" ? list.data.map((p) => changed[p.kind] ?? p) : [];

  return (
    <div className="flex flex-col gap-4 p-4">
      <h1 className="text-xl font-semibold">{m.title}</h1>
      <p className="max-w-2xl text-sm text-muted-foreground">{m.intro}</p>
      {banner && (
        <p
          role={banner.kind === "error" ? "alert" : "status"}
          className={banner.kind === "error" ? "text-destructive" : "text-sm"}
        >
          {banner.text}
        </p>
      )}
      {list.status === "ok" && rows.length === 0 ? (
        <EmptyState icon="notifications_none" title={m.noKinds} body={m.noKindsBody} />
      ) : (
        <Table data-tour="notification-preferences">
          <thead>
            <tr>
              <Th>{m.event}</Th>
              <Th>{m.inApp}</Th>
              <Th>{m.email}</Th>
            </tr>
          </thead>
          <tbody>
            {list.status === "loading" && <SkeletonRows columns={3} rows={2} />}
            {rows.map((p) => {
              const label = NOTIFICATION_KINDS[p.kind]?.label[locale] ?? p.kind;
              return (
                <tr key={p.kind}>
                  <Td>
                    <span className="block">{label}</span>
                    <span className="text-xs text-muted-foreground">
                      {format(m.emailDefault, { value: p.emailByDefault ? m.yes : m.no })}
                    </span>
                  </Td>
                  <Td>
                    <Checkbox
                      aria-label={`${label}: ${m.inApp}`}
                      checked={p.inApp}
                      onChange={(e) => void save({ ...p, inApp: e.currentTarget.checked })}
                    />
                  </Td>
                  <Td>
                    <Checkbox
                      aria-label={`${label}: ${m.email}`}
                      checked={p.email}
                      onChange={(e) => void save({ ...p, email: e.currentTarget.checked })}
                    />
                  </Td>
                </tr>
              );
            })}
          </tbody>
        </Table>
      )}
      <ReminderPreferences />
    </div>
  );
}
