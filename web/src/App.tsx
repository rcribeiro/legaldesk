import { Fragment, lazy, Suspense, type ReactNode } from "react";
import { useAuth } from "react-oidc-context";
import { Route, Routes, useLocation } from "react-router";

import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { appMessages } from "@/app-messages";
import { useAccess } from "@/auth/access";
import { AccessProvider } from "@/auth/access-provider";
import { Icon } from "@/components/ui/icon";
import { HomePage } from "@/features/home-dashboard/home-dashboard-page";
import { type PagePath } from "@/routes";
import { AppShell } from "@/shell/app-shell";
import { missingPermissions } from "@/shell/page-access";
import { RouteErrorBoundary } from "@/shell/route-error-boundary";
import { useI18n } from "@/i18n/i18n";
import { LanguageSelect } from "@/i18n/language-select";
import { ThemeToggle } from "@/theme/theme-toggle";
import { syncAccessToken } from "@/auth/token";

// LOCAL DEVELOPMENT ONLY: the "sign in as" list of the synthetic demo Users. `import.meta.env.DEV` is false in every
// production build, so the bundler drops this import and the module (scripts/check-bundle-budget.mjs fails the lint if not).
const PageUnavailable = lazy(() =>
  import("@/components/page-unavailable").then((m) => ({ default: m.PageUnavailable })),
);

const DemoUsersPanel = import.meta.env.DEV ? lazy(() => import("@/dev/demo-users-panel")) : null;

// Each page loads with its route (efficiency audit §5.2): the entry chunk holds the shell, the Home page and shared code;
// a Feature's screens, and what only they import (CEL, editors), come in their own chunk when first opened.
const ArrangementEditor = lazy(() =>
  import("@/features/billing-arrangements/arrangement-editor").then((m) => ({ default: m.ArrangementEditor })),
);
const ArrangementsPage = lazy(() =>
  import("@/features/billing-arrangements/arrangements-page").then((m) => ({ default: m.ArrangementsPage })),
);
const FeeTypesPage = lazy(() =>
  import("@/features/billing-arrangements/fee-types-page").then((m) => ({ default: m.FeeTypesPage })),
);
const RateRulesPage = lazy(() =>
  import("@/features/rates/rate-rules-page").then((m) => ({ default: m.RateRulesPage })),
);
const RateTablePage = lazy(() =>
  import("@/features/rates/rate-table-page").then((m) => ({ default: m.RateTablePage })),
);
const RateTablesPage = lazy(() =>
  import("@/features/rates/rate-tables-page").then((m) => ({ default: m.RateTablesPage })),
);
const CodeSetsPage = lazy(() =>
  import("@/features/ebilling/code-sets-page").then((m) => ({ default: m.CodeSetsPage })),
);
const BillingIssuesPage = lazy(() =>
  import("@/features/billing-issues/billing-issues-page").then((m) => ({ default: m.BillingIssuesPage })),
);
const DraftInvoicesPage = lazy(() =>
  import("@/features/draft-invoices/draft-invoices-page").then((m) => ({ default: m.DraftInvoicesPage })),
);
const DraftInvoicePage = lazy(() =>
  import("@/features/draft-invoices/draft-invoice-page").then((m) => ({ default: m.DraftInvoicePage })),
);
const InvoicesPage = lazy(() => import("@/features/invoices/invoices-page").then((m) => ({ default: m.InvoicesPage })));
const InvoicePage = lazy(() => import("@/features/invoices/invoice-page").then((m) => ({ default: m.InvoicePage })));
const PrebillsPage = lazy(() => import("@/features/prebills/prebills-page").then((m) => ({ default: m.PrebillsPage })));
const PrebillPage = lazy(() => import("@/features/prebills/prebill-page").then((m) => ({ default: m.PrebillPage })));
const BatchesPage = lazy(() => import("@/features/prebills/batches-page").then((m) => ({ default: m.BatchesPage })));
const BatchPage = lazy(() => import("@/features/prebills/batch-page").then((m) => ({ default: m.BatchPage })));
const ClientEditor = lazy(() => import("@/features/clients/client-editor").then((m) => ({ default: m.ClientEditor })));
const ClientsPage = lazy(() => import("@/features/clients/clients-page").then((m) => ({ default: m.ClientsPage })));
const FirmHolidaysPage = lazy(() =>
  import("@/features/firm-holidays/firm-holidays-page").then((m) => ({ default: m.FirmHolidaysPage })),
);
const InvoiceSeriesPage = lazy(() =>
  import("@/features/invoice-series/invoice-series-page").then((m) => ({ default: m.InvoiceSeriesPage })),
);
const BillingIntegrityPage = lazy(() =>
  import("@/features/billing-integrity/billing-integrity-page").then((m) => ({ default: m.BillingIntegrityPage })),
);
const IndicatorsPage = lazy(() =>
  import("@/features/indicators/indicators-page").then((m) => ({ default: m.IndicatorsPage })),
);
const AllExportsPage = lazy(() =>
  import("@/features/exports/my-exports-page").then((m) => ({ default: m.AllExportsPage })),
);
const MyExportsPage = lazy(() =>
  import("@/features/exports/my-exports-page").then((m) => ({ default: m.MyExportsPage })),
);
const NotificationPreferencesPage = lazy(() =>
  import("@/features/notifications/notification-preferences-page").then((m) => ({
    default: m.NotificationPreferencesPage,
  })),
);
const DataIssuesPage = lazy(() =>
  import("@/features/data-issues/data-issues-page").then((m) => ({ default: m.DataIssuesPage })),
);
const MigrationReportPage = lazy(() =>
  import("@/features/migration-report/migration-report-page").then((m) => ({ default: m.MigrationReportPage })),
);
const PersonMergePage = lazy(() =>
  import("@/features/person-merge/person-merge-page").then((m) => ({ default: m.PersonMergePage })),
);
const ReferenceListsPage = lazy(() =>
  import("@/features/reference-lists/reference-lists-page").then((m) => ({ default: m.ReferenceListsPage })),
);
const ProfileEditor = lazy(() =>
  import("@/features/profiles/profile-editor").then((m) => ({ default: m.ProfileEditor })),
);
const ProfilesPage = lazy(() => import("@/features/profiles/profiles-page").then((m) => ({ default: m.ProfilesPage })));
const WorkflowTemplatesPage = lazy(() =>
  import("@/features/workflow-templates/workflow-templates-page").then((m) => ({ default: m.WorkflowTemplatesPage })),
);
const SettingsPage = lazy(() =>
  import("@/features/tenant-settings/settings-page").then((m) => ({ default: m.SettingsPage })),
);
const MatterEditor = lazy(() => import("@/features/matters/matter-editor").then((m) => ({ default: m.MatterEditor })));
const MattersPage = lazy(() => import("@/features/matters/matters-page").then((m) => ({ default: m.MattersPage })));
const CategoriesPage = lazy(() =>
  import("@/features/professionals/categories-page").then((m) => ({ default: m.CategoriesPage })),
);
const ProfessionalEditor = lazy(() =>
  import("@/features/professionals/professional-editor").then((m) => ({ default: m.ProfessionalEditor })),
);
const ProfessionalsPage = lazy(() =>
  import("@/features/professionals/professionals-page").then((m) => ({ default: m.ProfessionalsPage })),
);
const CutoffExceptionsPage = lazy(() =>
  import("@/features/time-entries/cutoff-exceptions-page").then((m) => ({ default: m.CutoffExceptionsPage })),
);
const ActivityTypesPage = lazy(() =>
  import("@/features/time-entries/activity-types-page").then((m) => ({ default: m.ActivityTypesPage })),
);
const VacationsPage = lazy(() =>
  import("@/features/time-entries/vacations-page").then((m) => ({ default: m.VacationsPage })),
);
const NarrativeShortcutsPage = lazy(() =>
  import("@/features/time-entries/narrative-shortcuts-page").then((m) => ({ default: m.NarrativeShortcutsPage })),
);
const RejectionReasonsPage = lazy(() =>
  import("@/features/time-entries/rejection-reasons-page").then((m) => ({ default: m.RejectionReasonsPage })),
);
const SharedEntriesPage = lazy(() =>
  import("@/features/time-entries/shared-entries-page").then((m) => ({ default: m.SharedEntriesPage })),
);
const ReviewPage = lazy(() => import("@/features/time-entries/review-page").then((m) => ({ default: m.ReviewPage })));
const MatterReviewPage = lazy(() =>
  import("@/features/time-entries/matter-review-page").then((m) => ({ default: m.MatterReviewPage })),
);
const MatterReviewEntriesPage = lazy(() =>
  import("@/features/time-entries/matter-review-page").then((m) => ({ default: m.MatterReviewEntriesPage })),
);
const TimeEntriesPage = lazy(() =>
  import("@/features/time-entries/time-entries-page").then((m) => ({ default: m.TimeEntriesPage })),
);
const WorkGroupEditor = lazy(() =>
  import("@/features/work-groups/work-group-editor").then((m) => ({ default: m.WorkGroupEditor })),
);
const WorkGroupsPage = lazy(() =>
  import("@/features/work-groups/work-groups-page").then((m) => ({ default: m.WorkGroupsPage })),
);

/** What each page in the route table (routes.ts) renders. TypeScript rejects a page missing here or not in the table. */
const PAGE_ELEMENTS: Record<PagePath, ReactNode> = {
  "/": <HomePage />,
  "/clients": <ClientsPage />,
  "/clients/new": <ClientEditor />,
  "/clients/:id": <ClientEditor />,
  "/matters": <MattersPage />,
  "/matters/new": <MatterEditor />,
  "/matters/:id": <MatterEditor />,
  "/time-entries": <TimeEntriesPage key="list" />,
  "/time-entries/new": <TimeEntriesPage key="new" quickAdd />,
  "/time-entries/activity-types": <ActivityTypesPage />,
  "/time-entries/cutoff-exceptions": <CutoffExceptionsPage />,
  "/time-entries/review": <ReviewPage />,
  "/time-entries/matter-review": <MatterReviewPage />,
  "/time-entries/matter-review/:matterId": <MatterReviewEntriesPage />,
  "/time-entries/rejection-reasons": <RejectionReasonsPage />,
  "/time-entries/vacations": <VacationsPage />,
  "/time-entries/shared": <SharedEntriesPage />,
  "/time-entries/narrative-shortcuts": <NarrativeShortcutsPage />,
  "/professionals": <ProfessionalsPage />,
  "/professionals/new": <ProfessionalEditor />,
  "/professionals/categories": <CategoriesPage />,
  "/professionals/:id": <ProfessionalEditor />,
  "/billing-arrangements": <ArrangementsPage />,
  "/billing-arrangements/new": <ArrangementEditor key="new" />,
  "/billing-arrangements/fee-types": <FeeTypesPage />,
  "/ebilling/code-sets": <CodeSetsPage />,
  "/billing-arrangements/:id": <ArrangementEditor />,
  "/billing-issues": <BillingIssuesPage />,
  "/draft-invoices": <DraftInvoicesPage />,
  "/draft-invoices/:id": <DraftInvoicePage />,
  "/invoices": <InvoicesPage />,
  "/invoices/:id": <InvoicePage />,
  "/prebills": <PrebillsPage />,
  "/prebills/:id": <PrebillPage />,
  "/prebills/:id/matters/:matterId": <PrebillPage />,
  "/prebill-batches": <BatchesPage />,
  "/prebill-batches/:id": <BatchPage />,
  "/rates/tables": <RateTablesPage />,
  "/rates/tables/:id": <RateTablePage />,
  "/rates/rules": <RateRulesPage />,
  "/data-issues": <DataIssuesPage />,
  "/persons/merge": <PersonMergePage />,
  "/migration-report": <MigrationReportPage />,
  "/profiles": <ProfilesPage />,
  "/profiles/new": <ProfileEditor />,
  "/profiles/:id": <ProfileEditor />,
  "/settings": <SettingsPage />,
  "/admin/workflow-template": <WorkflowTemplatesPage />,
  "/firm-holidays": <FirmHolidaysPage />,
  "/invoice-series": <InvoiceSeriesPage />,
  "/billing-integrity": <BillingIntegrityPage />,
  "/indicators": <IndicatorsPage />,
  "/reference-lists": <ReferenceListsPage />,
  "/preferences/notifications": <NotificationPreferencesPage />,
  "/exports": <MyExportsPage />,
  "/administration/exports": <AllExportsPage />,
  "/work-groups": <WorkGroupsPage />,
  "/work-groups/new": <WorkGroupEditor key="new" />,
  "/work-groups/:id": <WorkGroupEditor />,
};

export default function App() {
  const auth = useAuth();
  const { m, format } = useI18n(appMessages);
  // Before any child renders or runs an effect: requests read it when sent, so a silent renewal reloads nothing.
  syncAccessToken(auth.user?.access_token);

  if (auth.isLoading) return <Centered>{m.loading}</Centered>;
  if (auth.error) return <Centered>{format(m.authError, { message: auth.error.message })}</Centered>;

  if (!auth.isAuthenticated) {
    return (
      <Centered>
        <div className="flex w-full flex-col items-center gap-6">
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
          {DemoUsersPanel && (
            <Suspense fallback={null}>
              <DemoUsersPanel />
            </Suspense>
          )}
        </div>
      </Centered>
    );
  }

  return (
    <AccessProvider>
      <AppShell onSignOut={() => void auth.signoutRedirect()}>
        <AppRoutes />
      </AppShell>
    </AccessProvider>
  );
}

/** The screens; remounted when the User switches Profile, so every page reloads with the new Permissions (ADR-0036). */
function AppRoutes() {
  const { access } = useAccess();
  const { m } = useI18n(appMessages);
  const { pathname } = useLocation();
  return (
    <Fragment key={access?.activeProfile?.id ?? "none"}>
      <RouteErrorBoundary resetKey={pathname}>
        <Suspense
          fallback={
            <p role="status" className="p-6 text-sm text-muted-foreground">
              {m.loading}
            </p>
          }
        >
          <Routes>
            {Object.entries(PAGE_ELEMENTS).map(([path, element]) => (
              <Route key={path} path={path} element={<PageGate path={path as PagePath}>{element}</PageGate>} />
            ))}
            <Route path="*" element={<HomePage />} />
          </Routes>
        </Suspense>
      </RouteErrorBoundary>
    </Fragment>
  );
}

/**
 * A page the Active Profile can't open (shell/page-access.ts) shows "Sem acesso" with the Permissions it needs and what to
 * do, instead of loading and failing with a 403; while access is still loading, nothing is decided yet.
 */
function PageGate({ path, children }: { path: PagePath; children: ReactNode }) {
  const { status, can } = useAccess();
  const { m } = useI18n(appMessages);
  if (status === "loading" && missingPermissions(path, () => false))
    return (
      <p role="status" className="p-6 text-sm text-muted-foreground">
        {m.loading}
      </p>
    );
  const missing = status === "ok" ? missingPermissions(path, can) : null;
  return missing ? <PageUnavailable reason="forbidden" permissions={missing} /> : children;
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
