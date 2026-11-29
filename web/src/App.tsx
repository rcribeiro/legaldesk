import { Fragment, useState, type ReactNode } from "react";
import { useAuth } from "react-oidc-context";
import { NavLink, Route, Routes, useNavigate } from "react-router";

import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { appMessages } from "@/app-messages";
import { useAccess } from "@/auth/access";
import { AccessProvider } from "@/auth/access-provider";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { Icon } from "@/components/ui/icon";
import { ClientEditor } from "@/features/clients/client-editor";
import { ClientsPage } from "@/features/clients/clients-page";
import { DataIssuesPage } from "@/features/data-issues/data-issues-page";
import { MigrationReportPage } from "@/features/migration-report/migration-report-page";
import { PersonMergePage } from "@/features/person-merge/person-merge-page";
import { ProfileEditor } from "@/features/profiles/profile-editor";
import { ProfileSwitcher } from "@/features/profiles/profile-switcher";
import { ProfilesPage } from "@/features/profiles/profiles-page";
import { MatterEditor } from "@/features/matters/matter-editor";
import { MattersPage } from "@/features/matters/matters-page";
import { CategoriesPage } from "@/features/professionals/categories-page";
import { ProfessionalEditor } from "@/features/professionals/professional-editor";
import { ProfessionalsPage } from "@/features/professionals/professionals-page";
import { SettingsPage } from "@/features/tenant-settings/settings-page";
import { ActivityTypesPage } from "@/features/time-entries/activity-types-page";
import { TimeEntriesPage } from "@/features/time-entries/time-entries-page";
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
    <AccessProvider>
      <Shell onSignOut={() => void auth.signoutRedirect()}>
        <AppRoutes />
      </Shell>
    </AccessProvider>
  );
}

/** The screens; remounted when the User switches Profile, so every page reloads with the new Permissions (ADR-0036). */
function AppRoutes() {
  const { access } = useAccess();
  return (
    <Fragment key={access?.activeProfile?.id ?? "none"}>
      <Routes>
        <Route path="/" element={<Home />} />
        <Route path="/clients" element={<ClientsPage />} />
        <Route path="/clients/new" element={<ClientEditor />} />
        <Route path="/clients/:id" element={<ClientEditor />} />
        <Route path="/matters" element={<MattersPage />} />
        <Route path="/matters/new" element={<MatterEditor />} />
        <Route path="/matters/:id" element={<MatterEditor />} />
        <Route path="/time-entries" element={<TimeEntriesPage key="list" />} />
        <Route path="/time-entries/new" element={<TimeEntriesPage key="new" quickAdd />} />
        <Route path="/time-entries/activity-types" element={<ActivityTypesPage />} />
        <Route path="/professionals" element={<ProfessionalsPage />} />
        <Route path="/professionals/new" element={<ProfessionalEditor />} />
        <Route path="/professionals/categories" element={<CategoriesPage />} />
        <Route path="/professionals/:id" element={<ProfessionalEditor />} />
        <Route path="/data-issues" element={<DataIssuesPage />} />
        <Route path="/persons/merge" element={<PersonMergePage />} />
        <Route path="/migration-report" element={<MigrationReportPage />} />
        <Route path="/profiles" element={<ProfilesPage />} />
        <Route path="/profiles/new" element={<ProfileEditor />} />
        <Route path="/profiles/:id" element={<ProfileEditor />} />
        <Route path="/settings" element={<SettingsPage />} />
        <Route path="*" element={<Home />} />
      </Routes>
    </Fragment>
  );
}

/**
 * The signed-in layout (docs/ux/reference-patterns.md, "Shell and navigation"): a sidebar grouped by area, and a top bar
 * with the global "+ Novo" menu, language, theme and sign-out. On small screens the sidebar opens from a menu button.
 */
function Shell({ onSignOut, children }: { onSignOut: () => void; children: ReactNode }) {
  const { m } = useI18n(appMessages);
  const navigate = useNavigate();
  const [menuOpen, setMenuOpen] = useState(false);
  const { can } = useAccess();
  const administers = (
    [
      "professionals.manage",
      "activity-types.manage",
      "data-issues.manage",
      "migration-report.manage",
      "profiles.manage",
      "configuration.manage",
    ] as const
  ).some(can);
  const link = ({ isActive }: { isActive: boolean }) =>
    `flex items-center gap-2 rounded-sm px-3 py-1.5 text-sm ${isActive ? "bg-secondary font-semibold text-secondary-foreground" : "text-muted-foreground hover:bg-accent hover:text-accent-foreground"}`;
  return (
    <div className="flex min-h-svh">
      <aside
        className={`${menuOpen ? "flex" : "hidden"} fixed inset-y-0 left-0 z-40 w-56 flex-col gap-4 border-r bg-card p-4 md:static md:flex print:hidden`}
        aria-label={m.navigation}
      >
        <span className="px-3 text-lg font-semibold">LegalDesk 2027</span>
        <nav className="flex flex-col gap-1" onClick={() => setMenuOpen(false)}>
          <NavLink to="/" end className={link}>
            <Icon name="home" /> {m.home}
          </NavLink>
          <p className="mt-3 px-3 text-xs font-semibold tracking-wide text-muted-foreground uppercase">{m.legal}</p>
          <NavLink to="/clients" className={link} data-tour="nav-clients">
            <Icon name="groups" /> {m.clients}
          </NavLink>
          <NavLink to="/matters" className={link} data-tour="nav-matters">
            <Icon name="folder_open" /> {m.matters}
          </NavLink>
          <p className="mt-3 px-3 text-xs font-semibold tracking-wide text-muted-foreground uppercase">{m.time}</p>
          <NavLink to="/time-entries" end className={link} data-tour="nav-time-entries">
            <Icon name="schedule" /> {m.timesheet}
          </NavLink>
          <NavLink to="/professionals" end className={link} data-tour="nav-professionals">
            <Icon name="badge" /> {m.professionals}
          </NavLink>
          {administers && (
            <p className="mt-3 px-3 text-xs font-semibold tracking-wide text-muted-foreground uppercase">{m.admin}</p>
          )}
          {can("profiles.manage") && (
            <NavLink to="/profiles" className={link} data-tour="nav-profiles">
              <Icon name="manage_accounts" /> {m.profiles}
            </NavLink>
          )}
          {can("professionals.manage") && (
            <NavLink to="/professionals/categories" className={link} data-tour="nav-categories">
              <Icon name="category" /> {m.categories}
            </NavLink>
          )}
          {can("activity-types.manage") && (
            <NavLink to="/time-entries/activity-types" className={link} data-tour="nav-activity-types">
              <Icon name="work_history" /> {m.activityTypes}
            </NavLink>
          )}
          {can("data-issues.manage") && (
            <NavLink to="/data-issues" className={link} data-tour="nav-data-issues">
              <Icon name="report" /> {m.dataIssues}
            </NavLink>
          )}
          {can("migration-report.manage") && (
            <NavLink to="/migration-report" className={link} data-tour="nav-migration-report">
              <Icon name="fact_check" /> {m.migrationReport}
            </NavLink>
          )}
          {can("configuration.manage") && (
            <NavLink to="/settings" className={link} data-tour="nav-settings">
              <Icon name="settings" /> {m.settings}
            </NavLink>
          )}
        </nav>
      </aside>
      <div className="flex min-w-0 flex-1 flex-col">
        <header className="flex flex-wrap items-center gap-2 border-b px-4 py-2 md:px-6 print:hidden">
          <Button
            variant="ghost"
            size="sm"
            className="md:hidden"
            aria-label={m.navigation}
            aria-expanded={menuOpen}
            onClick={() => setMenuOpen((o) => !o)}
          >
            <Icon name="menu" />
          </Button>
          <div className="ml-auto flex items-center gap-2">
            <DropdownMenu>
              <DropdownMenuTrigger asChild>
                <Button size="sm" data-tour="new-anything">
                  <Icon name="add" size="sm" /> {m.new} <Icon name="expand_more" size="sm" />
                </Button>
              </DropdownMenuTrigger>
              <DropdownMenuContent>
                {can("clients.edit") && (
                  <DropdownMenuItem onSelect={() => navigate("/clients/new")}>
                    <Icon name="person_add" size="sm" /> {m.client}
                  </DropdownMenuItem>
                )}
                {can("matters.edit") && (
                  <DropdownMenuItem onSelect={() => navigate("/matters/new")}>
                    <Icon name="create_new_folder" size="sm" /> {m.matter}
                  </DropdownMenuItem>
                )}
                {(can("time-entries.record") || can("time-entries.record-for-others")) && (
                  <DropdownMenuItem onSelect={() => navigate("/time-entries/new")}>
                    <Icon name="more_time" size="sm" /> {m.timeEntry}
                  </DropdownMenuItem>
                )}
                {can("professionals.manage") && (
                  <DropdownMenuItem onSelect={() => navigate("/professionals/new")}>
                    <Icon name="badge" size="sm" /> {m.professional}
                  </DropdownMenuItem>
                )}
              </DropdownMenuContent>
            </DropdownMenu>
            <ProfileSwitcher />
            <LanguageSelect />
            <ThemeToggle />
            <Button variant="outline" size="sm" onClick={onSignOut}>
              <Icon name="logout" size="sm" /> {m.signOut}
            </Button>
          </div>
        </header>
        <main className="mx-auto w-full max-w-6xl flex-1 p-4 md:p-6 print:max-w-none print:p-0">{children}</main>
      </div>
    </div>
  );
}

function Home() {
  const health = useApi<Health>("/health");
  const me = useApi<Me>("/api/me");
  const { m } = useI18n(appMessages);
  const { can, access } = useAccess();
  // What needs attention (docs/ux/reference-patterns.md): open Data Issues, for the Users who work on them.
  const issues = useApi<{ total: number }>(can("data-issues.manage") ? "/api/data-issues?pageSize=1" : null);

  return (
    <div className="flex flex-col gap-6">
      {issues.status === "ok" && issues.data.total > 0 && (
        <Card data-testid="home-data-issues">
          <CardHeader className="flex flex-row flex-wrap items-center justify-between gap-2">
            <div>
              <CardDescription>{m.dataIssues}</CardDescription>
              <CardTitle className="text-warning">
                {issues.data.total.toLocaleString()} {m.openDataIssues}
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
