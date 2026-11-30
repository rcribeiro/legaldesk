import { describe, expect, it } from "vitest";

import { looksLikeCourtNumber } from "./matter-lookup";

describe("looksLikeCourtNumber", () => {
  it("recognises a CNJ number with or without punctuation", () => {
    expect(looksLikeCourtNumber("0001234-56.2026.8.26.0100")).toBe(true);
    expect(looksLikeCourtNumber("00012345620268260100")).toBe(true);
  });

  it("leaves Matter codes, CNPJs and words alone", () => {
    expect(looksLikeCourtNumber("1023/7")).toBe(false);
    expect(looksLikeCourtNumber("12.345.678/0001-90")).toBe(false);
    expect(looksLikeCourtNumber("avila trab")).toBe(false);
  });
});
