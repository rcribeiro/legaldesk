import { useMemo } from "react";

import { useI18n } from "@/i18n/i18n";

import { failureText } from "./failure-text";
import type { ApiProblem } from "./http";
import { problemMessages } from "./problem-messages";
import { problemText } from "./problem-text";

/**
 * The API's problems in the User's language: `describe(problem)` for a field's message (with its params), and
 * `failure(result, shown)` for the banner of a failed request (see {@link failureText}).
 */
export function useProblems() {
  const { m: pm, date } = useI18n(problemMessages);
  return useMemo(() => {
    const describe = (p: ApiProblem) => problemText(p, pm, date, pm.endOfDay);
    return {
      pm,
      describe,
      failure: (
        result: { status: number; message: string; problems: ApiProblem[] },
        shown?: (path: string) => boolean,
      ) => failureText(result, describe, pm, shown),
    };
  }, [pm, date]);
}
