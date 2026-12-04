import { useEffect, useState } from "react";

import { useApiClient } from "@/api/http";
import { useCurrentUser } from "@/auth/current-user";

import { loadMyProfessional, MY_PROFESSIONAL_FAILED } from "./my-professional";

/**
 * Whether the signed-in User is a Professional (`GET /api/professionals/me`, once per app load, shared with the pages that ask):
 * the menu shows them items every Professional may open, such as *Pré-faturas* for a Section Reviewer without billing
 * Permissions. False while loading, for a User with no Professional (404) and when the question failed.
 */
export function useIsProfessional(): boolean {
  const api = useApiClient();
  const { user, tenant } = useCurrentUser();
  const { login } = user;
  const [is, setIs] = useState(false);
  useEffect(() => {
    if (!login) return;
    let current = true;
    void loadMyProfessional<{ id: string }>(api.get, tenant, login).then((me) => {
      if (current) setIs(me !== null && me !== MY_PROFESSIONAL_FAILED);
    });
    return () => {
      current = false;
    };
  }, [api, tenant, login]);
  return is;
}
