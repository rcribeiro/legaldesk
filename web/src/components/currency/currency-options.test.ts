import assert from "node:assert/strict";
import { test } from "node:test";

import { currencyOptions, exactCurrency, filterCurrencies, type TenantCurrency } from "./currency-options.ts";

const currency = (code: string, over: Partial<TenantCurrency> = {}): TenantCurrency => ({
  code,
  isoCode: code,
  name: `Tenant ${code}`,
  symbol: null,
  decimals: 2,
  active: true,
  isIso: true,
  ...over,
});

const tenant: TenantCurrency[] = [
  currency("USD"),
  currency("BRL"),
  currency("EUR"),
  currency("GBP", { active: false }),
  currency("PX", { isoCode: null, isIso: false, name: "Moeda fictícia" }),
  currency("R2", { isoCode: "BRL", isIso: false, name: "Real (legado)" }),
];

test("offers only the active ISO currencies, by code, named in the app's language", () => {
  const pt = currencyOptions(tenant, "pt-BR");
  assert.deepEqual(
    pt.map((o) => o.code),
    ["BRL", "EUR", "USD"],
  );
  assert.equal(pt[0].label, "BRL — Real brasileiro");
  assert.equal(currencyOptions(tenant, "en-US")[2].label, "USD — US Dollar");
  assert.match(currencyOptions(tenant, "es-419")[0].label, /^BRL — real brasileño$/i);
  assert.ok(pt.every((o) => !o.unavailable));
});

test("a value the record holds shows even when it is no longer offered, and is never offered", () => {
  const options = currencyOptions(tenant, "pt-BR", ["gbp", "PX", "", "BRL"]);
  assert.deepEqual(
    options.map((o) => [o.code, o.unavailable]),
    [
      ["BRL", false],
      ["EUR", false],
      ["USD", false],
      ["GBP", true],
      ["PX", true],
    ],
  );
  // No ISO name: the Tenant's own name.
  assert.equal(options[4].label, "PX — Moeda fictícia");
  assert.ok(!filterCurrencies(options, "").some((o) => o.unavailable));
  assert.equal(exactCurrency(options, "gbp"), null);
});

test("search finds codes first, then names, ignoring accents and case", () => {
  const options = currencyOptions(tenant, "pt-BR");
  assert.deepEqual(
    filterCurrencies(options, "us").map((o) => o.code),
    ["USD"],
  );
  assert.deepEqual(
    filterCurrencies(options, "dolar").map((o) => o.code),
    ["USD"],
  );
  assert.deepEqual(
    filterCurrencies(options, "e").map((o) => o.code),
    ["EUR", "BRL", "USD"],
  );
  assert.deepEqual(filterCurrencies(options, "xyz"), []);
  assert.equal(exactCurrency(options, " usd ")?.code, "USD");
  assert.equal(exactCurrency(options, "BRL — Real brasileiro")?.code, "BRL");
  assert.equal(exactCurrency(options, "Real"), null);
});
