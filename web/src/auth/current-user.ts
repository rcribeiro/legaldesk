import { useMemo } from "react";
import { useAuth } from "react-oidc-context";

import type { LayoutUser } from "@/configuration/types";

/** Reads the access token's claims (already validated by Keycloak and the API; used here only for display and Conditions). */
function claims(token: string | undefined): Record<string, unknown> {
  if (!token) return {};
  try {
    const payload = (token.split(".")[1] ?? "").replace(/-/g, "+").replace(/_/g, "/");
    const bytes = Uint8Array.from(atob(payload), (c) => c.charCodeAt(0));
    return JSON.parse(new TextDecoder().decode(bytes)) as Record<string, unknown>;
  } catch {
    return {};
  }
}

/** The signed-in User as Conditions see it (`user.login`, `user.roles`), their Tenant, and today in its time zone. */
export function useCurrentUser(): { user: LayoutUser; today: string; tenant: string } {
  const token = useAuth().user?.access_token;
  return useMemo(() => {
    const c = claims(token);
    const login = typeof c.preferred_username === "string" ? c.preferred_username : "";
    const roles = Array.isArray(c.roles) ? (c.roles as string[]) : [];
    // Brasília until the Tenant's time zone becomes a Tenant Setting (same as the server's LegalClock).
    const today = new Intl.DateTimeFormat("en-CA", { timeZone: "America/Sao_Paulo" }).format(new Date());
    const tenant = typeof c.tenant === "string" ? c.tenant : "";
    return { user: { id: login, login, roles }, today, tenant };
  }, [token]);
}
