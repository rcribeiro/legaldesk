import type { ReactNode } from "react";
import { useAuth } from "react-oidc-context";

import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Icon } from "@/components/ui/icon";
import { ThemeToggle } from "@/theme/theme-toggle";
import { useApi } from "@/useApi";

type Health = { status: string };
type Me = { user: string; tenant: string; roles: string[] };

export default function App() {
  const auth = useAuth();

  if (auth.isLoading) return <Centered>Carregando…</Centered>;
  if (auth.error) return <Centered>Erro de autenticação: {auth.error.message}</Centered>;

  if (!auth.isAuthenticated) {
    return (
      <Centered>
        <Card className="w-full max-w-sm">
          <CardHeader>
            <CardTitle>LegalDesk 2027</CardTitle>
            <CardDescription>Ambiente local de desenvolvimento</CardDescription>
          </CardHeader>
          <CardContent>
            <Button className="w-full" onClick={() => void auth.signinRedirect()}>
              <Icon name="login" /> Entrar
            </Button>
          </CardContent>
        </Card>
      </Centered>
    );
  }

  return <Home onSignOut={() => void auth.signoutRedirect()} />;
}

function Home({ onSignOut }: { onSignOut: () => void }) {
  const health = useApi<Health>("/health");
  const me = useApi<Me>("/api/me");

  return (
    <div className="mx-auto flex min-h-svh max-w-3xl flex-col gap-6 p-6">
      <header className="flex items-center justify-between">
        <h1 className="text-xl font-semibold">LegalDesk 2027</h1>
        <div className="flex items-center gap-2">
          <ThemeToggle />
          <Button variant="outline" size="sm" onClick={onSignOut}>
            <Icon name="logout" size="sm" /> Sair
          </Button>
        </div>
      </header>

      <div className="grid gap-4 sm:grid-cols-2">
        <Card>
          <CardHeader>
            <CardDescription>API</CardDescription>
            <CardTitle data-testid="api-health" className={health.status === "ok" ? "text-success" : ""}>
              {health.status === "ok" ? health.data.status : health.status === "error" ? "unreachable" : "…"}
            </CardTitle>
          </CardHeader>
        </Card>
        <Card>
          <CardHeader>
            <CardDescription>Tenant</CardDescription>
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
      <ThemeToggle className="absolute top-6 right-6" />
      {children}
    </div>
  );
}
