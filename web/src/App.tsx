import type { ReactNode } from "react";
import { useAuth } from "react-oidc-context";
import { NavLink, Route, Routes } from "react-router";

import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { appMessages } from "@/app-messages";
import { Icon } from "@/components/ui/icon";
import { ClientEditor } from "@/features/clients/client-editor";
import { ClientsPage } from "@/features/clients/clients-page";
import { MatterEditor } from "@/features/matters/matter-editor";
import { MattersPage } from "@/features/matters/matters-page";
import { useI18n } from "@/i18n/i18n";
import { LanguageSelect } from "@/i18n/language-select";
import { ThemeToggle } from "@/theme/theme-toggle";
import { useApi } from "@/useApi";

type Health = { status: string };
type Me = { user: string; tenant: string; roles: string[] };

export default function App() {
  const auth = useAuth();
  const { m, format } = useI18n(appMessages);

  if (auth.isLoading) return <Centered>{m.loading}</Centered>;
  if (auth.error) return <Centered>{format(m.authError, { message: auth.error.message })}</Centered>;

  if (!auth.isAuthenticated) {
    return (
      <Centered>
        <Card className="w-full max-w-sm">
          <CardHeader>
            <CardTitle>LegalDesk 2027</CardTitle>
            <CardDescription>{m.localEnvironment}</CardDescription>
          </CardHeader>
          <CardContent>
            <Button className="w-full" onClick={() => void auth.signinRedirect()}>
              <Icon name="login" /> {m.signIn}
            </Button>
          </CardContent>
        </Card>
      </Centered>
    );
  }

  return (
    <Shell onSignOut={() => void auth.signoutRedirect()}>
      <Routes>
        <Route path="/" element={<Home />} />
        <Route path="/clients" element={<ClientsPage />} />
        <Route path="/clients/new" element={<ClientEditor />} />
        <Route path="/clients/:id" element={<ClientEditor />} />
        <Route path="/matters" element={<MattersPage />} />
        <Route path="/matters/new" element={<MatterEditor />} />
        <Route path="/matters/:id" element={<MatterEditor />} />
        <Route path="*" element={<Home />} />
      </Routes>
    </Shell>
  );
}

/** Header with navigation, language, theme and sign-out around every signed-in page. */
function Shell({ onSignOut, children }: { onSignOut: () => void; children: ReactNode }) {
  const { m } = useI18n(appMessages);
  const link = ({ isActive }: { isActive: boolean }) =>
    `rounded-sm px-2 py-1 text-sm ${isActive ? "bg-secondary font-semibold text-secondary-foreground" : "text-muted-foreground hover:bg-accent"}`;
  return (
    <div className="mx-auto flex min-h-svh max-w-6xl flex-col gap-6 p-6">
      <header className="flex flex-wrap items-center justify-between gap-3">
        <div className="flex items-center gap-4">
          <span className="text-xl font-semibold">LegalDesk 2027</span>
          <nav aria-label={m.navigation} className="flex gap-1">
            <NavLink to="/" end className={link}>
              {m.home}
            </NavLink>
            <NavLink to="/clients" className={link} data-tour="nav-clients">
              {m.clients}
            </NavLink>
            <NavLink to="/matters" className={link} data-tour="nav-matters">
              {m.matters}
            </NavLink>
          </nav>
        </div>
        <div className="flex items-center gap-2">
          <LanguageSelect />
          <ThemeToggle />
          <Button variant="outline" size="sm" onClick={onSignOut}>
            <Icon name="logout" size="sm" /> {m.signOut}
          </Button>
        </div>
      </header>
      <main>{children}</main>
    </div>
  );
}

function Home() {
  const health = useApi<Health>("/health");
  const me = useApi<Me>("/api/me");
  const { m } = useI18n(appMessages);

  return (
    <div className="flex flex-col gap-6">
      <div className="grid gap-4 sm:grid-cols-2">
        <Card>
          <CardHeader>
            <CardDescription>API</CardDescription>
            <CardTitle data-testid="api-health" className={health.status === "ok" ? "text-success" : ""}>
              {health.status === "ok" ? health.data.status : health.status === "error" ? m.unreachable : "…"}
            </CardTitle>
          </CardHeader>
        </Card>
        <Card>
          <CardHeader>
            <CardDescription>{m.tenant}</CardDescription>
            <CardTitle data-testid="tenant">
              {me.status === "ok" ? me.data.tenant : me.status === "error" ? me.message : "…"}
            </CardTitle>
          </CardHeader>
          {me.status === "ok" && (
            <CardContent className="text-sm text-muted-foreground">
              {me.data.user} · {me.data.roles.join(", ")}
            </CardContent>
          )}
        </Card>
      </div>
    </div>
  );
}

function Centered({ children }: { children: ReactNode }) {
  return (
    <div className="relative flex min-h-svh items-center justify-center p-6">
      <div className="absolute top-6 right-6 flex items-center gap-2">
        <LanguageSelect />
        <ThemeToggle />
      </div>
      {children}
    </div>
  );
}
