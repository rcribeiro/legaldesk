import type { ApiResult } from "@/api/http";

type Get = <T>(path: string) => Promise<ApiResult<T>>;

/** The answer when `GET /api/professionals/me` failed (network, 5xx): not "no Professional", so pages say it failed instead. */
export const MY_PROFESSIONAL_FAILED = "failed";

/** The signed-in User's Professional, null when the User is none (404), or MY_PROFESSIONAL_FAILED. */
export type MyProfessionalAnswer<T> = T | null | typeof MY_PROFESSIONAL_FAILED;

/** One answer per signed-in User (Tenant and login) and app load: the menu and every page that asks share it. */
let cached: { key: string; answer: Promise<unknown> } | null = null;

/**
 * The signed-in User's Professional (`GET /api/professionals/me`), or null when the User is none: the API answers 404 then
 * (a Faturista, a Tenant Admin without timekeeping), which is an answer, not an error, so it is kept like any other and never
 * asked again on the next page. Another failure (network, 5xx) answers MY_PROFESSIONAL_FAILED and is not kept, so a later
 * page asks again.
 */
export function loadMyProfessional<T>(get: Get, tenant: string, login: string): Promise<MyProfessionalAnswer<T>> {
  const key = `${tenant}/${login}`;
  if (cached?.key !== key) {
    const answer = get<T>("/api/professionals/me").then((r): MyProfessionalAnswer<T> => {
      if (r.ok) return r.data;
      if (r.status === 404) return null;
      if (cached?.answer === answer) cached = null;
      return MY_PROFESSIONAL_FAILED;
    });
    cached = { key, answer };
  }
  return cached.answer as Promise<MyProfessionalAnswer<T>>;
}

/** After a Professional is created or changed, the next ask reads it again (it may be the signed-in User's own). */
export function forgetMyProfessional() {
  cached = null;
}
