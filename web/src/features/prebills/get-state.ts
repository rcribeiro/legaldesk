import type { Answered } from "@/api/answer";

/** A GET's state (use-get.ts); an answer carries the request it answers (`answerFor`, `@/api/answer`). */
export type GetState<T> =
  | { status: "loading" }
  | (Answered<T> & { version: unknown; stale?: boolean })
  | { status: "error"; httpStatus: number };
