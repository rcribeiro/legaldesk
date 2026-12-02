import assert from "node:assert/strict";
import { test } from "node:test";

import { workGroupHistoryLines, type WorkGroupHistoryWords } from "./history.ts";

const w: WorkGroupHistoryWords = {
  created: "Grupo criado: {name}",
  activated: "Reativado",
  deactivated: "Inativado",
  name: "Nome",
  purposes: "Módulos",
  overMembers: "Direitos sobre a equipe",
  seeLeaders: "Visualizar responsáveis",
  overLeaders: "Direitos dos responsáveis",
  members: "Integrantes",
  yes: "sim",
  no: "não",
  none: "nenhum",
  more: "e mais {count}",
  purpose: { TimeEntries: "Timesheet (horas)", Expenses: "Despesas" },
  right: { Record: "Incluir", Change: "Alterar" },
  role: { Leader: "Responsável", Member: "Integrante" },
  from: "desde {day}",
  until: "até {day}",
  on: "em {day}",
  startMoved: "início {was} → {day}",
  date: (iso) => `${iso.slice(8, 10)}/${iso.slice(5, 7)}/${iso.slice(0, 4)}`,
};

test("a structured Work Group change is worded in the User's language", () => {
  const created = JSON.stringify({
    v: 1,
    items: [
      {
        t: "created",
        name: "Contencioso SP",
        active: true,
        purposes: ["TimeEntries"],
        overMembers: ["Record", "Change"],
        seeLeaders: true,
        overLeaders: [],
      },
      {
        t: "members",
        changes: [
          { k: "Added", who: "HDM", role: "Leader" },
          { k: "Added", who: "BRU", role: "Member", from: "2026-11-01" },
        ],
      },
    ],
  });
  assert.deepEqual(workGroupHistoryLines(created, w), [
    "Grupo criado: Contencioso SP",
    "Módulos: Timesheet (horas)",
    "Direitos sobre a equipe: Incluir, Alterar",
    "Visualizar responsáveis: sim",
    "Direitos dos responsáveis: nenhum",
    "Integrantes: +HDM (Responsável), +BRU (Integrante) desde 01/11/2026",
  ]);
  const changed = JSON.stringify({
    v: 1,
    items: [
      { t: "name", before: "A", after: "B" },
      { t: "active", after: false },
      { t: "purposes", added: ["Expenses"], removed: ["TimeEntries"] },
      {
        t: "members",
        changes: [
          { k: "RoleChanged", who: "BF", before: "Member", after: "Leader" },
          { k: "StartMoved", who: "CF", role: "Leader", was: "2026-11-20", day: "2026-11-01" },
          { k: "Ended", who: "BF", role: "Member", day: "2026-11-10" },
          { k: "Removed", who: "DF" },
        ],
        more: 3,
      },
    ],
  });
  assert.deepEqual(workGroupHistoryLines(changed, w), [
    "Nome: A → B",
    "Inativado",
    "Módulos: +Despesas, −Timesheet (horas)",
    "Integrantes: BF: Integrante → Responsável, CF (Responsável): início 20/11/2026 → 01/11/2026, −BF (Integrante) em 10/11/2026, −DF, e mais 3",
  ]);
});

test("plain-text rows (older rows, the Pre-load) are shown as they are", () => {
  assert.equal(workGroupHistoryLines("Pre-load: created from LegalDesk 12", w), null);
});

test("a damaged structured row falls back to its text", () => {
  assert.equal(workGroupHistoryLines('{"v":1,"items":[{"t":"members"}]}', w), null);
});
