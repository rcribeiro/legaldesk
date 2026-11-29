import { useCallback, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { useAuth } from "react-oidc-context";

import { useApiClient } from "@/api/http";
import { useCurrentUser } from "@/auth/current-user";

import { PreferencesContext } from "./preferences-context";

const cacheKey = (user: string) => `legaldesk.preferences.${user}`;

function readCache(user: string): Record<string, string> {
  try {
    return JSON.parse(localStorage.getItem(cacheKey(user)) ?? "{}") as Record<string, string>;
  } catch {
    return {};
  }
}

function writeCache(user: string, values: Record<string, string>) {
  try {
    localStorage.setItem(cacheKey(user), JSON.stringify(values));
  } catch {
    // storage blocked: the API still keeps them
  }
}

/**
 * The signed-in User's own preferences (Guided Tours seen, menu collapsed), stored by the API (`/api/me/preferences`)
 * so they follow the User across browsers. A copy in this browser paints the first screen before the API answers.
 */
export function PreferencesProvider({ children }: { children: ReactNode }) {
  const signedIn = !!useAuth().user?.access_token;
  const api = useApiClient();
  const apiRef = useRef(api);
  useEffect(() => {
    apiRef.current = api;
  }, [api]);
  const { user, tenant } = useCurrentUser();
  // Two Users (or one User in two Tenants) on the same browser never see each other's copy.
  const owner = `${tenant}/${user.login}`;
  const [values, setValues] = useState<Record<string, string>>(() => readCache(owner));
  const [loaded, setLoaded] = useState(false);
  // Changes not yet confirmed by the API: they win over a load that answers after them.
  const pending = useRef(new Map<string, string | null>());

  // Loaded once per User and Tenant; a renewed token doesn't reload (and can't undo a change still being saved).
  useEffect(() => {
    if (!signedIn) return;
    let cancelled = false;
    void apiRef.current.get<Record<string, string>>("/api/me/preferences").then((result) => {
      if (cancelled) return;
      if (result.ok) {
        const merged = { ...result.data };
        for (const [name, value] of pending.current) {
          if (value === null) delete merged[name];
          else merged[name] = value;
        }
        setValues(merged);
        writeCache(owner, merged);
      }
      setLoaded(true);
    });
    return () => {
      cancelled = true;
    };
  }, [signedIn, owner]);

  const set = useCallback(
    (name: string, value: string | null) => {
      setValues((current) => {
        const next = { ...current };
        if (value === null) delete next[name];
        else next[name] = value;
        writeCache(owner, next);
        return next;
      });
      pending.current.set(name, value);
      const path = `/api/me/preferences/${encodeURIComponent(name)}`;
      void (value === null ? apiRef.current.del(path) : apiRef.current.put(path, { value })).then(() => {
        if (pending.current.get(name) === value) pending.current.delete(name);
      });
    },
    [owner],
  );

  const context = useMemo(() => ({ values, loaded, set }), [values, loaded, set]);
  return <PreferencesContext.Provider value={context}>{children}</PreferencesContext.Provider>;
}
