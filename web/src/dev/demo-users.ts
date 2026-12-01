/**
 * LOCAL DEVELOPMENT ONLY. The synthetic demo Users of src/Host.Api/DemoTenant.cs and infra/keycloak/realm-dev.json, for the
 * "sign in as" list on the pre-sign-in page (demo-users-panel.tsx). App.tsx loads it only under `import.meta.env.DEV`, so a
 * production build has neither the list nor this module (`npm run lint` checks the build, scripts/check-bundle-budget.mjs).
 * demo-users.test.ts keeps it in step with DemoTenant.cs and realm-dev.json. No passwords here: the demo password is
 * DEMO_USER_PASSWORD in the git-ignored .env.local.
 *
 * `profile` is the built-in Profile's name, Tenant data in pt-BR (BuiltInProfilesSeed and later seeds); `key` its
 * BuiltInProfiles constant (Identity.Contracts/IAccess.cs).
 */
export const DEMO_USERS = [
  { login: "ana.admin", name: "Ana Exemplo", key: "administrator", profile: "Administrador" },
  { login: "bruno.lawyer", name: "Bruno Exemplo", key: "lawyer", profile: "Advogado" },
  { login: "carla.partner", name: "Carla Exemplo", key: "partner", profile: "Sócio revisor" },
  { login: "diego.billing", name: "Diego Exemplo", key: "billing-clerk", profile: "Faturista" },
  { login: "elisa.billingadmin", name: "Elisa Exemplo", key: "billing-admin", profile: "Administrador de faturamento" },
  { login: "fabio.finance", name: "Fábio Exemplo", key: "finance-admin", profile: "Administrador financeiro" },
  { login: "gabi.paralegal", name: "Gabriela Exemplo", key: "paralegal", profile: "Paralegal" },
  { login: "heitor.trainee", name: "Heitor Exemplo", key: "trainee", profile: "Estagiário" },
  { login: "iris.secretary", name: "Íris Exemplo", key: "secretary", profile: "Secretariado" },
  { login: "joao.readonly", name: "João Exemplo", key: "read-only", profile: "Somente consulta" },
  { login: "lucas.coordinator", name: "Lucas Exemplo", key: "coordinator", profile: "Coordenador" },
  { login: "marina.manager", name: "Marina Exemplo", key: "practice-group-leader", profile: "Gerente jurídico" },
] as const;

export type DemoUserLogin = (typeof DEMO_USERS)[number]["login"];
