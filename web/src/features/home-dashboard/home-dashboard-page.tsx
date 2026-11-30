import { lazy, Suspense, useCallback, useEffect, useState } from "react";
import { NavLink } from "react-router";
import { useAuth } from "react-oidc-context";

import { type ApiResult, useApiClient } from "@/api/http";
import { appMessages } from "@/app-messages";
import { useAccess } from "@/auth/access";
import { WidgetSkeleton } from "@/components/charts/visuals-skeleton";
import { Button } from "@/components/ui/button";
import { Card, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { Icon } from "@/components/ui/icon";
import { useI18n } from "@/i18n/i18n";
import { useApi } from "@/useApi";

import type { CatalogueItem, Layout } from "./api";
import { dashboardMessages } from "./messages";

/** The grid, its Widgets and the chart library: a separate chunk, loaded in parallel with the layout (spec §7.6). */
const DashboardBoard = lazy(() => import("./dashboard-board"));

type Health = { status: string };
type Me = { user: string; tenant: string; roles: string[] };

/**
 * Home: the User's Home Dashboard for their Active Profile (glossary; ADR-0040, docs/specs/home-dashboard.md §2). The layout
 * and the catalogue load first and every Widget's skeleton is drawn from them at once; then the Widgets near the viewport
 * load in one batch. Switching the Active Profile switches the Home Dashboard.
 */
export function HomePage() {
  const { access } = useAccess();
  // Wait for the Active Profile, then mount once per Profile: a new Active Profile is a new Home Dashboard.
  if (!access) return <LayoutSkeleton />;
  return <HomeDashboard key={access.activeProfile?.id ?? "none"} />;
}

type Loaded = [ApiResult<Layout>, ApiResult<CatalogueItem[]>];

/**
 * The first load of a Profile's layout and catalogue, shared by every mount in the same moment (React's development
 * double effects, a quick remount), so a screen load sends one layout request (spec §7.1, Example 21).
 */
let firstLoad: { profile: string; promise: Promise<Loaded> } | null = null;

function loadOnce(profile: string, fetchAll: () => Promise<Loaded>): Promise<Loaded> {
  if (firstLoad?.profile === profile) return firstLoad.promise;
  const promise = fetchAll();
  firstLoad = { profile, promise };
  void promise.finally(() =>
    window.setTimeout(() => {
      if (firstLoad?.promise === promise) firstLoad = null;
    }, 2000),
  );
  return promise;
}

function HomeDashboard() {
  const auth = useAuth();
  const api = useApiClient();
  const { m, format } = useI18n(dashboardMessages);
  const app = useI18n(appMessages);
  const { access, can } = useAccess();
  const [layout, setLayout] = useState<Layout | null>(null);
  const [catalogue, setCatalogue] = useState<CatalogueItem[] | null>(null);
  const [failed, setFailed] = useState(false);
  const [editing, setEditing] = useState(false);
  const [refreshAll, setRefreshAll] = useState(0);
  const health = useApi<Health>("/health");
  const me = useApi<Me>("/api/me");
  const issues = useApi<{ total: number }>(can("data-issues.manage") ? "/api/data-issues?pageSize=1" : null);

  const fetchAll = useCallback(
    () => Promise.all([api.get<Layout>("/api/dashboard"), api.get<CatalogueItem[]>("/api/dashboard/catalogue")]),
    [api],
  );
  const apply = useCallback(([l, c]: Awaited<ReturnType<typeof fetchAll>>) => {
    if (l.ok && c.ok) {
      setLayout(l.data);
      setCatalogue(c.data);
      setFailed(false);
    } else {
      setFailed(true);
    }
  }, []);
  const reload = useCallback(() => fetchAll().then(apply), [fetchAll, apply]);

  const profileId = `${access?.login ?? ""}|${access?.activeProfile?.id ?? "none"}`;
  useEffect(() => {
    let alive = true;
    void loadOnce(profileId, fetchAll).then((result) => {
      if (alive) apply(result);
    });
    return () => {
      alive = false;
    };
  }, [fetchAll, apply, profileId]);

  const firstName = (auth.user?.profile.given_name ?? auth.user?.profile.name ?? "").split(" ")[0];

  return (
    <div className="flex flex-col gap-6">
      <div className="flex flex-wrap items-end gap-3">
        <div className="mr-auto flex flex-col gap-1">
          <h1 data-testid="dashboard-greeting">
            {firstName ? format(m.greeting, { name: firstName }) : m.greetingNoName}
          </h1>
          {access?.activeProfile && (
            <p className="text-sm text-muted-foreground">
              {format(m.activeProfile, { name: access.activeProfile.name })}
            </p>
          )}
        </div>
        {!editing && (
          <>
            <Button
              variant="outline"
              onClick={() => setRefreshAll((n) => n + 1)}
              disabled={!layout}
              data-testid="refresh-all"
            >
              <Icon name="refresh" /> {m.refreshAll}
            </Button>
            <Button
              onClick={() => setEditing(true)}
              disabled={!layout}
              data-tour="dashboard-customize"
              data-testid="customize"
            >
              <Icon name="dashboard_customize" /> {m.customize}
            </Button>
          </>
        )}
      </div>

      {issues.status === "ok" && issues.data.total > 0 && (
        <Card data-testid="home-data-issues">
          <CardHeader className="flex flex-row flex-wrap items-center justify-between gap-2">
            <div>
              <CardDescription>{app.m.dataIssues}</CardDescription>
              <CardTitle className="text-warning">
                {app.count(issues.data.total)} {app.m.openDataIssues}
              </CardTitle>
            </div>
            <Button asChild variant="outline">
              <NavLink to="/data-issues">
                <Icon name="report" /> {app.m.reviewDataIssues}
              </NavLink>
            </Button>
          </CardHeader>
        </Card>
      )}

      {failed ? (
        <div role="alert" className="flex flex-col items-start gap-2">
          <p>{m.layoutError}</p>
          <Button variant="outline" onClick={() => void reload()}>
            <Icon name="refresh" /> {m.tryAgain}
          </Button>
        </div>
      ) : !layout || !catalogue ? (
        <LayoutSkeleton />
      ) : (
        <Suspense fallback={<LayoutSkeleton count={layout.widgets.length} />}>
          <DashboardBoard
            layout={layout}
            catalogue={catalogue}
            onLayout={setLayout}
            reload={reload}
            editing={editing}
            setEditing={setEditing}
            refreshAllSignal={refreshAll}
          />
        </Suspense>
      )}

      <p className="flex flex-wrap gap-x-4 gap-y-1 text-xs text-muted-foreground">
        <span>
          {m.apiStatus}:{" "}
          <span data-testid="api-health" className={health.status === "ok" ? "text-success" : ""}>
            {health.status === "ok" ? health.data.status : health.status === "error" ? app.m.unreachable : "…"}
          </span>
        </span>
        <span>
          {app.m.tenant}:{" "}
          <span data-testid="tenant">
            {me.status === "ok" ? me.data.tenant : me.status === "error" ? me.message : "…"}
          </span>
        </span>
      </p>
    </div>
  );
}

function LayoutSkeleton({ count = 3 }: { count?: number }) {
  return (
    <div className="grid grid-cols-1 gap-4 md:grid-cols-2 lg:grid-cols-4">
      {Array.from({ length: Math.max(1, Math.min(count, 6)) }, (_, i) => (
        <div key={i} className="rounded-sm border bg-card p-4">
          <WidgetSkeleton visual="kpi" />
        </div>
      ))}
    </div>
  );
}
