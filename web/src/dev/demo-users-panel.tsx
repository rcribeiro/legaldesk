import { useAuth } from "react-oidc-context";

import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { defineMessages } from "@/i18n/locale";

import { DEMO_USERS, type DemoUserLogin } from "./demo-users";

/**
 * LOCAL DEVELOPMENT ONLY (App.tsx renders it under `import.meta.env.DEV`; production builds drop it): the synthetic demo
 * Users, each a button that opens the Keycloak sign-in page with its login filled in (OIDC `login_hint`). The password is
 * never in the code: it is DEMO_USER_PASSWORD in .env.local.
 */
export default function DemoUsersPanel() {
  const auth = useAuth();
  const { m, format } = useI18n(messages);
  const toTest: Record<DemoUserLogin, string> = m;
  return (
    <Card className="w-full max-w-3xl" data-testid="dev-demo-users">
      <CardHeader>
        <CardTitle>
          <h2 id="dev-demo-users-title" className="text-base">
            {m.title}
          </h2>
        </CardTitle>
        <CardDescription>
          {m.description}{" "}
          <span className="font-medium text-foreground">
            {m.password} <code className="font-mono">DEMO_USER_PASSWORD</code> {m.passwordWhere}
          </span>
        </CardDescription>
      </CardHeader>
      <CardContent>
        <ul aria-labelledby="dev-demo-users-title" className="grid gap-2 sm:grid-cols-2">
          {DEMO_USERS.map((user) => (
            <li key={user.login}>
              <button
                type="button"
                className="flex h-full w-full flex-col gap-1 rounded-sm border bg-background p-3 text-left text-sm hover:bg-accent hover:text-accent-foreground focus-visible:ring-2 focus-visible:ring-ring focus-visible:outline-none"
                aria-label={format(m.signInAs, { name: user.name, profile: user.profile })}
                onClick={() => void auth.signinRedirect({ login_hint: user.login, prompt: "login" })}
              >
                <span className="flex items-center gap-2 font-semibold">
                  <Icon name="login" />
                  {user.name}
                </span>
                <span>
                  <code className="font-mono">{user.login}</code> · {user.profile}
                </span>
                <span className="text-muted-foreground">{toTest[user.login]}</span>
              </button>
            </li>
          ))}
        </ul>
      </CardContent>
    </Card>
  );
}

const messages = defineMessages({
  "pt-BR": {
    title: "Usuários de demonstração (só no ambiente local)",
    description: "Clique em um usuário para abrir o login com ele preenchido.",
    password: "Senha:",
    passwordWhere: "no .env.local.",
    signInAs: "Entrar como {name} ({profile})",
    "ana.admin": "Tudo liberado: perfis, configurações, feriados e relatório de migração.",
    "bruno.lawyer": "Lança as próprias horas (já tem horas na Construtora Horizonte) e cadastra clientes e casos.",
    "carla.partner": "Sócia responsável de três casos; revisa as horas da equipe dela (Bruno, Gabriela, Heitor).",
    "diego.billing": "Vê e corrige as horas de todos, revisão por caso e pendências de faturamento.",
    "elisa.billingadmin": "Cadastros do faturamento: regras, tabelas de honorários e códigos de e-billing.",
    "fabio.finance": "Cadastros do financeiro; confira que não vê as horas dos outros.",
    "gabi.paralegal": "Lança as próprias horas; está nas equipes da Carla e do Lucas.",
    "heitor.trainee": "Estagiário: limite de horas por dia e clientes e casos só para consulta.",
    "iris.secretary": "Lança horas para outro profissional (as da Carla no contrato da Construtora Horizonte).",
    "joao.readonly": "Somente consulta: nada se altera e as ações desativadas dizem por quê.",
    "lucas.coordinator": "Aprova e corrige as horas da equipe dele (Gabriela e Heitor).",
    "marina.manager": "Revisa a qualidade das horas de todos, sem ver dados de faturamento.",
  },
  en: {
    title: "Demo users (local environment only)",
    description: "Click a user to open the sign-in page with their username filled in.",
    password: "Password:",
    passwordWhere: "in .env.local.",
    signInAs: "Sign in as {name} ({profile})",
    "ana.admin": "Everything allowed: roles, settings, firm holidays and the migration report.",
    "bruno.lawyer": "Records their own time (already has time on Construtora Horizonte) and adds clients and matters.",
    "carla.partner": "Responsible partner on three matters; reviews her team's time (Bruno, Gabriela, Heitor).",
    "diego.billing": "Sees and corrects everyone's time, matter review and billing issues.",
    "elisa.billingadmin": "Billing setup: billing arrangements, rate tables and e-billing codes.",
    "fabio.finance": "Finance setup; check that they don't see other people's time.",
    "gabi.paralegal": "Records their own time; on both Carla's and Lucas's teams.",
    "heitor.trainee": "Intern: daily hour limit, and clients and matters read-only.",
    "iris.secretary": "Records time for another timekeeper (Carla's, on the Construtora Horizonte contract).",
    "joao.readonly": "Read-only: nothing changes, and disabled actions say why.",
    "lucas.coordinator": "Approves and corrects his team's time (Gabriela and Heitor).",
    "marina.manager": "Reviews the quality of everyone's time, without billing data.",
  },
  es: {
    title: "Usuarios de demostración (solo en el entorno local)",
    description: "Haz clic en un usuario para abrir el inicio de sesión con su usuario ya completado.",
    password: "Contraseña:",
    passwordWhere: "en .env.local.",
    signInAs: "Iniciar sesión como {name} ({profile})",
    "ana.admin": "Todo permitido: perfiles, configuración, feriados y el informe de migración.",
    "bruno.lawyer":
      "Registra sus propias horas (ya tiene horas en Construtora Horizonte) y da de alta clientes y asuntos.",
    "carla.partner": "Socia responsable de tres asuntos; revisa las horas de su equipo (Bruno, Gabriela, Heitor).",
    "diego.billing": "Ve y corrige las horas de todos, la revisión por asunto y los pendientes de facturación.",
    "elisa.billingadmin": "Registros de facturación: reglas, tablas de honorarios y códigos de e-billing.",
    "fabio.finance": "Registros de finanzas; comprueba que no ve las horas de los demás.",
    "gabi.paralegal": "Registra sus propias horas; está en los equipos de Carla y de Lucas.",
    "heitor.trainee": "Pasante: límite de horas por día y clientes y asuntos solo de consulta.",
    "iris.secretary": "Registra horas de otro profesional (las de Carla en el contrato de Construtora Horizonte).",
    "joao.readonly": "Solo consulta: nada cambia y las acciones desactivadas dicen por qué.",
    "lucas.coordinator": "Aprueba y corrige las horas de su equipo (Gabriela y Heitor).",
    "marina.manager": "Revisa la calidad de las horas de todos, sin ver datos de facturación.",
  },
});
