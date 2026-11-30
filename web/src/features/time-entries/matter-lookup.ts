/** Typed text that looks like a CNJ court number (NNNNNNN-DD.AAAA.J.TR.OOOO), which Matter search doesn't cover yet. */
export const looksLikeCourtNumber = (text: string) => /^\d{7}-?\d{2}\.?\d{4}\.?\d\.?\d{2}\.?\d{4}$/.test(text.trim());
