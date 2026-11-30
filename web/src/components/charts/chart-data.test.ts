import assert from "node:assert/strict";
import { test } from "node:test";

import { barSummary, clock, fold, OTHERS_KEY, progressGeometry, spokenDuration, type BarData } from "./chart-data.ts";

const f = { count: (n: number) => String(n), money: (n: number) => `R$ ${n}` };
const t = {
  barSummary: "{title}: {first} {firstValue}, maior valor; {count}",
  emptySummary: "{title}: nada a mostrar",
  others: "Outros",
  unnamed: "(sem nome)",
};

test("hours show as h:mm and are spoken as hours and minutes", () => {
  assert.equal(clock(990), "16:30");
  assert.equal(clock(5), "0:05");
  assert.equal(clock(2400), "40:00");
  assert.equal(spokenDuration(990), "16 h 30 min");
  assert.equal(spokenDuration(2400), "40 h");
  assert.equal(spokenDuration(30), "30 min");
  assert.equal(spokenDuration(0), "0 h");
});

test("more than 7 categories fold into Outros and the total is kept", () => {
  const nine = Array.from({ length: 9 }, (_, i) => ({ key: `m${i}`, label: `Caso ${i}`, value: (i + 1) * 60 }));
  const folded = fold(nine);
  assert.equal(folded.length, 8);
  assert.equal(folded[0]?.key, "m8");
  assert.equal(folded[7]?.key, OTHERS_KEY);
  assert.equal(folded[7]?.value, 60 + 120);
  assert.equal(
    folded.reduce((s, c) => s + c.value, 0),
    nine.reduce((s, c) => s + c.value, 0),
  );
  assert.equal(fold(nine.slice(0, 7)).length, 7);
  assert.equal(fold([{ key: "z", label: "Z", value: 0 }]).length, 0);
});

test("equal values keep a stable order by label", () => {
  const folded = fold([
    { key: "b", label: "Beta", value: 60 },
    { key: "a", label: "Alfa", value: 60 },
  ]);
  assert.deepEqual(
    folded.map((c) => c.key),
    ["a", "b"],
  );
});

test("the bar summary names the largest category with its value and the count", () => {
  const data: BarData = {
    unit: "minutes",
    total: 990,
    count: 2,
    categories: [
      { key: "1", label: "Consultoria Fictícia", value: 600 },
      { key: "2", label: "Contencioso Fictício", value: 390 },
    ],
  };
  assert.equal(
    barSummary("Horas por caso neste mês", data, t, f, (n) => `${n} casos`),
    "Horas por caso neste mês: Consultoria Fictícia 10 h, maior valor; 2 casos",
  );
  assert.equal(
    barSummary("X", { ...data, categories: [] }, t, f, (n) => `${n}`),
    "X: nada a mostrar",
  );
});

test("the progress bar is capped and the tick sits at the target to date", () => {
  assert.deepEqual(progressGeometry({ recordedMinutes: 990, targetMinutes: 2400, targetToDateMinutes: 1440 }), {
    filled: 41.25,
    tick: 60,
  });
  assert.equal(progressGeometry({ recordedMinutes: 3000, targetMinutes: 2400, targetToDateMinutes: 2400 }).filled, 100);
  assert.deepEqual(progressGeometry({ recordedMinutes: 0, targetMinutes: 0, targetToDateMinutes: 0 }), {
    filled: 0,
    tick: null,
  });
});
