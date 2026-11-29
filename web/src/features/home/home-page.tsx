import { NavLink } from "react-router";

import { appMessages } from "@/app-messages";
import { useAccess } from "@/auth/access";
import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

type Health = { status: string };
type Me = { user: string; tenant: string; roles: string[] };

/** Home: what needs attention, the API status and the signed-in User's Tenant. */
export function HomePage() {
  const health = useApi<Health>("/health");
  const me = useApi<Me>("/api/me");
  const { m, count } = useI18n(appMessages);
  const { can, access } = useAccess();
  // What needs attention (docs/ux/reference-patterns.md): open Data Issues, for the Users who work on them.
  const issues = useApi<{ total: number }>(can("data-issues.manage") ? "/api/data-issues?pageSize=1" : null);

  return (
    <div className="flex flex-col gap-6">
      <h1>{m.home}</h1>
      {issues.status === "ok" && issues.data.total > 0 && (
        <Card data-testid="home-data-issues">
          <CardHeader className="flex flex-row flex-wrap items-center justify-between gap-2">
            <div>
              <CardDescription>{m.dataIssues}</CardDescription>
              <CardTitle className="text-warning">
                {count(issues.data.total)} {m.openDataIssues}
              </CardTitle>
            </div>
            <Button asChild variant="outline">
              <NavLink to="/data-issues">
                <Icon name="report" /> {m.reviewDataIssues}
              </NavLink>
            </Button>
          </CardHeader>
        </Card>
      )}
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
              {me.data.user}
              {access?.activeProfile && ` · ${access.activeProfile.name}`}
            </CardContent>
          )}
        </Card>
      </div>
    </div>
  );
}
