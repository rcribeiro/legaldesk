/**
 * The month (YYYY-MM) it is now in the firm's time zone, Brasília until the Tenant's time zone becomes a Tenant Setting (as the
 * server's clock). `toISOString()` gives UTC's month, a month ahead from 21:00 on a month's last day. Pure, so `node --test` runs it.
 */
export function firmMonth(now: Date = new Date()): string {
  return new Intl.DateTimeFormat("en-CA", { timeZone: "America/Sao_Paulo" }).format(now).slice(0, 7);
}
