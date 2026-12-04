import { useEffect, useState } from "react";

import { useApiClient } from "@/api/http";
import { useCurrentUser } from "@/auth/current-user";

import { loadMyProfessional } from "./my-professional";

/**
 * The signed-in User's Professional as a page needs it: `undefined` while asking, `null` when the User is none (the pages of
 * one's own time then say so, PageUnavailable "no-professional"), else the Professional. Shares the menu's answer.
 */
export function useMyProfessional<T extends { id: string }>(): T | null | undefined {
  const api = useApiClient();
  const { user, tenant } = useCurrentUser();
  const { login } = user;
  const [me, setMe] = useState<{ key: string; value: T | null } | null>(null);
  const key = `${tenant}/${login}`;
  useEffect(() => {
    if (!login) return;
    let current = true;
    void loadMyProfessional<T>(api.get, tenant, login).then((value) => {
      if (current) setMe({ key: `${tenant}/${login}`, value });
    });
    return () => {
      current = false;
    };
  }, [api, tenant, login]);
  return me?.key === key ? me.value : undefined;
}
