import type { ReactNode } from "react";
import { useAuth } from "react-oidc-context";

import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { appMessages } from "@/app-messages";
import { Icon } from "@/components/ui/icon";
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

  return <Home onSignOut={() => void auth.signoutRedirect()} />;
}

function Home({ onSignOut }: { onSignOut: () => void }) {
  const health = useApi<Health>("/health");
  const me = useApi<Me>("/api/me");
  const { m } = useI18n(appMessages);

  return (
    <div className="mx-auto flex min-h-svh max-w-3xl flex-col gap-6 p-6">
      <header className="flex items-center justify-between">
        <h1 className="text-xl font-semibold">LegalDesk 2027</h1>
        <div className="flex items-center gap-2">
          <LanguageSelect />
          <ThemeToggle />
          <Button variant="outline" size="sm" onClick={onSignOut}>
            <Icon name="logout" size="sm" /> {m.signOut}
          </Button>
        </div>
      </header>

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
