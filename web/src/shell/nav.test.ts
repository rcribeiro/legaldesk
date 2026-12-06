import assert from "node:assert/strict";
import { test } from "node:test";

import {
  activeItem,
  disabledReason,
  filterNav,
  HOME,
  isSearchShortcut,
  NAV_GROUPS,
  normalize,
  searchShortcut,
} from "./nav.ts";

const labels: Record<string, string> = {
  legal: "Jurídico",
  clients: "Clientes",
  matters: "Casos",
  time: "Tempo",
  timesheet: "Timesheet",
  professionals: "Profissionais",
  admin: "Administração",
  categories: "Categorias",
  activityTypes: "Tipos de atividade",
  feeTypes: "Tipos de honorário",
  billing: "Faturamento",
  arrangements: "Regras de faturamento",
  billingIssues: "Pendências de faturamento",
  dataIssues: "Pendências de cadastro",
  profiles: "Perfis",
  migrationReport: "Relatório de migração",
};
const labelOf = (k: string) => labels[k] ?? k;
const admin = () => true;
const lawyer = () => false;
const names = (groups: ReturnType<typeof filterNav>) => groups.flatMap((g) => g.items.map((i) => i.label));

test("normalize drops accents, case and extra spaces", () => {
  assert.equal(normalize("  Relatório   de MIGRAÇÃO "), "relatorio de migracao");
});

test("an empty search shows every item the User may see", () => {
  assert.equal(names(filterNav(NAV_GROUPS, "", labelOf, admin, true)).length, 35); // + Modelo de operação, Minutas, Faturas, Lotes de pré-faturas, Férias, Lançamentos vinculados, Termos de substituição, Cotações e índices, Séries de faturas, Integridade do faturamento
  assert.deepEqual(names(filterNav(NAV_GROUPS, "perfis", labelOf, (p) => p === "profiles.manage")), ["profiles"]);
  assert.deepEqual(names(filterNav(NAV_GROUPS, "", labelOf, lawyer)), [
    "clients",
    "matters",
    "timesheet",
    "professionals",
    "indicators", // every signed-in User reads exchange rates and indexes (billing-methods-m3b.md §3.5)
  ]); // no "arrangements": billing data needs billing-arrangements.view (docs/specs/access-by-permission.md §3.3)
  // A lawyer doesn't review Pre-bills unless a Profile lets them (owner decision 2026-12-04): no Pré-faturas, Professional or not;
  // with "Revisar pré-faturas dos meus casos" they reach Minhas revisões.
  assert.ok(!names(filterNav(NAV_GROUPS, "", labelOf, lawyer, true)).includes("prebills"));
  const reviewer = (p: string) => p === "prebills.review-own";
  assert.ok(names(filterNav(NAV_GROUPS, "", labelOf, reviewer, true)).includes("prebills"));
  // Lançamentos vinculados is a Professional's own inbox: an administrator who is none doesn't see it.
  assert.ok(!names(filterNav(NAV_GROUPS, "", labelOf, admin)).includes("sharedEntries"));
});

test("the search matches translated labels without accents, and group names", () => {
  assert.deepEqual(names(filterNav(NAV_GROUPS, "migracao", labelOf, admin)), ["migrationReport"]);
  assert.deepEqual(names(filterNav(NAV_GROUPS, "pendencias", labelOf, admin)), ["billingIssues", "dataIssues"]);
  assert.deepEqual(names(filterNav(NAV_GROUPS, "juridico", labelOf, admin)), ["clients", "matters"]);
  assert.deepEqual(names(filterNav(NAV_GROUPS, "tipos ativ", labelOf, admin)), ["activityTypes"]);
  assert.deepEqual(names(filterNav(NAV_GROUPS, "categ", labelOf, lawyer)), []);
});

test("Ctrl+K always opens the search; / only outside a text field", () => {
  const key = (k: string, extra: Partial<Parameters<typeof isSearchShortcut>[0]> = {}) => ({
    key: k,
    ctrlKey: false,
    metaKey: false,
    altKey: false,
    target: { tagName: "DIV" },
    ...extra,
  });
  assert.equal(isSearchShortcut(key("k", { ctrlKey: true })), true);
  assert.equal(isSearchShortcut(key("K", { metaKey: true, target: { tagName: "INPUT" } })), true);
  assert.equal(isSearchShortcut(key("/")), true);
  assert.equal(isSearchShortcut(key("/", { target: { tagName: "INPUT" } })), false);
  assert.equal(isSearchShortcut(key("k")), false);
});

test("the active item is the longest matching path, child routes included", () => {
  const items = [HOME, ...NAV_GROUPS.flatMap((g) => g.items)];
  assert.equal(activeItem("/", items)?.label, "home");
  assert.equal(activeItem("/time-entries/new", items)?.label, "timesheet");
  assert.equal(activeItem("/time-entries/activity-types", items)?.label, "activityTypes");
  assert.equal(activeItem("/professionals/categories", items)?.label, "categories");
  assert.equal(activeItem("/professionals/3f2a", items)?.label, "professionals");
  assert.equal(activeItem("/persons/merge", items), undefined);
});

test("the search shortcut reads ⌘K on Apple platforms and Ctrl+K elsewhere", () => {
  assert.equal(searchShortcut("MacIntel").label, "⌘K");
  assert.equal(searchShortcut("Win32").label, "Ctrl+K");
});

test("Modelo de operação needs both Permissions: shown disabled with the reason to a User who holds one", () => {
  const item = NAV_GROUPS.flatMap((g) => g.items).find((i) => i.to === "/admin/workflow-template")!;
  const configurator = (p: string) => p === "configuration.manage";
  assert.ok(names(filterNav(NAV_GROUPS, "", labelOf, configurator)).includes("workflowTemplate"));
  assert.equal(disabledReason(item, configurator), "workflowTemplateNeedsBoth");
  assert.equal(disabledReason(item, admin), null);
  assert.ok(!names(filterNav(NAV_GROUPS, "", labelOf, lawyer)).includes("workflowTemplate"));
});
