import { useState } from "react";
import { useNavigate } from "react-router";

import { useAccess } from "@/auth/access";
import { Button } from "@/components/ui/button";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";

import { profileSwitcherMessages } from "./switcher-messages";

/**
 * The profile switcher at the top right of the app (ADR-0036 §3): shows the Active Profile and lets a User who holds several
 * act with another. Self-contained, so the app shell only places it. After a switch the screens reload with the new
 * Permissions and a status message confirms the change.
 */
export function ProfileSwitcher() {
  const { status, access, can, switchProfile } = useAccess();
  const { m, format } = useI18n(profileSwitcherMessages);
  const navigate = useNavigate();
  const [message, setMessage] = useState<{ kind: "ok" | "error"; text: string } | null>(null);

  if (status !== "ok" || !access) return null;
  const active = access.activeProfile;

  return (
    <div className="flex items-center gap-2" data-tour="profile-switcher" data-testid="profile-switcher">
      <DropdownMenu>
        <DropdownMenuTrigger asChild>
          <Button
            variant="outline"
            size="sm"
            aria-label={`${m.actingAs}: ${active?.name ?? m.noAccess}. ${m.switchProfile}`}
          >
            <Icon name="badge" size="sm" />
            <span className="max-w-40 truncate">{active?.name ?? m.noAccess}</span>
            <Icon name="expand_more" size="sm" />
          </Button>
        </DropdownMenuTrigger>
        <DropdownMenuContent className="min-w-56">
          <p className="px-2 py-1 text-xs font-semibold text-muted-foreground">{m.actingAs}</p>
          {access.profiles.map((p) => (
            <DropdownMenuItem
              key={p.id}
              data-testid={`switch-profile-${p.builtInKey ?? p.id}`}
              onSelect={() => {
                if (p.id === active?.id) return;
                void switchProfile(p.id).then((ok) => {
                  setMessage(
                    ok
                      ? { kind: "ok", text: format(m.switchedTo, { name: p.name }) }
                      : { kind: "error", text: m.switchFailed },
                  );
                  if (ok) navigate("/");
                  setTimeout(() => setMessage(null), 5000);
                });
              }}
            >
              <Icon name={p.id === active?.id ? "radio_button_checked" : "radio_button_unchecked"} size="sm" />
              <span aria-current={p.id === active?.id ? "true" : undefined}>{p.name}</span>
            </DropdownMenuItem>
          ))}
          {(access.defaultOnly || access.profiles.length === 1) && (
            <p className="max-w-64 px-2 py-1 text-xs text-muted-foreground">
              {access.defaultOnly ? m.defaultProfileNote : m.onlyProfileNote}
            </p>
          )}
          {can("profiles.manage") && (
            <DropdownMenuItem onSelect={() => navigate("/profiles")}>
              <Icon name="manage_accounts" size="sm" /> {m.manageProfiles}
            </DropdownMenuItem>
          )}
        </DropdownMenuContent>
      </DropdownMenu>
      {message && (
        <span
          role={message.kind === "error" ? "alert" : "status"}
          className={`sr-only text-xs sm:not-sr-only ${message.kind === "error" ? "text-destructive" : "text-success"}`}
        >
          {message.text}
        </span>
      )}
    </div>
  );
}
