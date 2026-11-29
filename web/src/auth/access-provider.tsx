import { useCallback, useEffect, useMemo, useState, type ReactNode } from "react";

import { useApiClient } from "@/api/http";

import { AccessContext, type Access, type AccessState } from "./access";

/** Loads the signed-in User's access once and after a Profile switch (see `useAccess`). */
export function AccessProvider({ children }: { children: ReactNode }) {
  const api = useApiClient();
  const [state, setState] = useState<{ status: "loading" | "ok" | "error"; access: Access | null }>({
    status: "loading",
    access: null,
  });
  const [refresh, setRefresh] = useState(0);

  useEffect(() => {
    let current = true;
    void api.get<Access>("/api/me/access").then((r) => {
      if (current) setState(r.ok ? { status: "ok", access: r.data } : { status: "error", access: null });
    });
    return () => {
      current = false;
    };
  }, [api, refresh]);

  const switchProfile = useCallback(
    async (profileId: string) => {
      const r = await api.put<Access>("/api/me/active-profile", { profileId });
      if (r.ok) setState({ status: "ok", access: r.data });
      return r.ok;
    },
    [api],
  );

  const value = useMemo<AccessState>(() => {
    const granted = new Set(state.access?.permissions ?? []);
    return {
      ...state,
      can: (permission) => granted.has(permission),
      switchProfile,
      reload: () => setRefresh((r) => r + 1),
    };
  }, [state, switchProfile]);

  return <AccessContext.Provider value={value}>{children}</AccessContext.Provider>;
}
