import assert from "node:assert/strict";
import { test } from "node:test";

import { defineMessages, detectLocale, interpolate } from "./locale.ts";

test("a remembered choice wins over the browser language", () => {
  assert.equal(detectLocale("es", ["en-US"]), "es");
});

test("the first supported browser language is used", () => {
  assert.equal(detectLocale(null, ["fr-FR", "es-AR", "en-US"]), "es");
  assert.equal(detectLocale(null, ["pt-PT"]), "pt-BR");
  assert.equal(detectLocale(null, ["en-CA"]), "en");
});

test("pt-BR is the default, and unknown stored values are ignored", () => {
  assert.equal(detectLocale(null, ["de-DE"]), "pt-BR");
  assert.equal(detectLocale("fr", []), "pt-BR");
});

test("placeholders are replaced and unknown ones are kept", () => {
  assert.equal(interpolate("Olá, {name} ({count})", { name: "Ana", count: 2 }), "Olá, Ana (2)");
  assert.equal(interpolate("{missing}"), "{missing}");
});

test("messages are declared in all three languages", () => {
  const messages = defineMessages({ "pt-BR": { save: "Salvar" }, en: { save: "Save" }, es: { save: "Guardar" } });
  assert.equal(messages.es.save, "Guardar");
});
