import { useEffect, useState } from "react";

import { useApiClient } from "@/api/http";

/**
 * Whether the signed-in User is a Professional (`GET /api/professionals/me`, once per app load): the menu shows them items every
 * Professional may open, such as *Pré-faturas* for a Section Reviewer without billing Permissions. False while loading or on 404.
 */
export function useIsProfessional(): boolean {
  const api = useApiClient();
  const [is, setIs] = useState(false);
  useEffect(() => {
    let current = true;
    void api.get<{ id: string }>("/api/professionals/me").then((r) => {
      if (current) setIs(r.ok);
    });
    return () => {
      current = false;
    };
  }, [api]);
  return is;
}
