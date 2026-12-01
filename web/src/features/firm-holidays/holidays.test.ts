import assert from "node:assert/strict";
import { test } from "node:test";

import { dayIn, placeLabel } from "./holidays.ts";

test("a yearly holiday falls on its day and month each year; 29 February only in leap years", () => {
  assert.equal(dayIn({ date: "2000-12-25", everyYear: true }, 2027), "2027-12-25");
  assert.equal(dayIn({ date: "2027-02-08", everyYear: false }, 2030), "2027-02-08");
  assert.equal(dayIn({ date: "2000-02-29", everyYear: true }, 2027), null);
  assert.equal(dayIn({ date: "2000-02-29", everyYear: true }, 2028), "2028-02-29");
  assert.equal(dayIn({ date: "2000-02-29", everyYear: true }, 2100), null);
});

test("a holiday's place reads as its scope, UF, Municipality or Office", () => {
  const words = { firm: "Todo o escritório", national: "Nacional" };
  const base = { countryCode: null, uf: null, municipalityCode: null, officeId: null };
  const cities = { "3550308": { name: "São Paulo", uf: "SP" } };
  const offices = { o1: "Paulista" };
  assert.equal(placeLabel({ ...base, scope: "Firm" }, words, cities, offices), "Todo o escritório");
  assert.equal(placeLabel({ ...base, scope: "National", countryCode: "BR" }, words, cities, offices), "Nacional");
  assert.equal(placeLabel({ ...base, scope: "State", uf: "SP" }, words, cities, offices), "SP");
  assert.equal(
    placeLabel({ ...base, scope: "Municipality", municipalityCode: "3550308" }, words, cities, offices),
    "São Paulo/SP",
  );
  assert.equal(
    placeLabel({ ...base, scope: "Municipality", municipalityCode: "3304557" }, words, cities, offices),
    "3304557",
  );
  assert.equal(placeLabel({ ...base, scope: "Office", officeId: "o1" }, words, cities, offices), "Paulista");
});
