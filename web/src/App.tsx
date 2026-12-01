import { Fragment, type ReactNode } from "react";
import { useAuth } from "react-oidc-context";
import { Route, Routes } from "react-router";

import { Button } from "@/components/ui/button";
import { Card, CardContent, CardDescription, CardHeader, CardTitle } from "@/components/ui/card";
import { appMessages } from "@/app-messages";
import { useAccess } from "@/auth/access";
import { AccessProvider } from "@/auth/access-provider";
import { Icon } from "@/components/ui/icon";
import { HomePage } from "@/features/home-dashboard/home-dashboard-page";
import { type PagePath } from "@/routes";
import { AppShell } from "@/shell/app-shell";
import { ArrangementEditor } from "@/features/billing-arrangements/arrangement-editor";
import { ArrangementsPage } from "@/features/billing-arrangements/arrangements-page";
import { FeeTypesPage } from "@/features/billing-arrangements/fee-types-page";
import { RateTablePage } from "@/features/rates/rate-table-page";
import { RateTablesPage } from "@/features/rates/rate-tables-page";
import { CodeSetsPage } from "@/features/ebilling/code-sets-page";
import { BillingIssuesPage } from "@/features/billing-issues/billing-issues-page";
import { ClientEditor } from "@/features/clients/client-editor";
import { ClientsPage } from "@/features/clients/clients-page";
import { FirmHolidaysPage } from "@/features/firm-holidays/firm-holidays-page";
import { AllExportsPage, MyExportsPage } from "@/features/exports/my-exports-page";
import { NotificationPreferencesPage } from "@/features/notifications/notification-preferences-page";
import { DataIssuesPage } from "@/features/data-issues/data-issues-page";
import { MigrationReportPage } from "@/features/migration-report/migration-report-page";
import { PersonMergePage } from "@/features/person-merge/person-merge-page";
import { ReferenceListsPage } from "@/features/reference-lists/reference-lists-page";
import { ProfileEditor } from "@/features/profiles/profile-editor";
import { ProfilesPage } from "@/features/profiles/profiles-page";
import { SettingsPage } from "@/features/tenant-settings/settings-page";
import { MatterEditor } from "@/features/matters/matter-editor";
import { MattersPage } from "@/features/matters/matters-page";
import { CategoriesPage } from "@/features/professionals/categories-page";
import { ProfessionalEditor } from "@/features/professionals/professional-editor";
import { ProfessionalsPage } from "@/features/professionals/professionals-page";
import { CutoffExceptionsPage } from "@/features/time-entries/cutoff-exceptions-page";
import { ActivityTypesPage } from "@/features/time-entries/activity-types-page";
import { RejectionReasonsPage } from "@/features/time-entries/rejection-reasons-page";
import { ReviewPage } from "@/features/time-entries/review-page";
import { MatterReviewEntriesPage, MatterReviewPage } from "@/features/time-entries/matter-review-page";
import { TimeEntriesPage } from "@/features/time-entries/time-entries-page";
import { WorkGroupEditor } from "@/features/work-groups/work-group-editor";
import { WorkGroupsPage } from "@/features/work-groups/work-groups-page";
import { useI18n } from "@/i18n/i18n";
import { LanguageSelect } from "@/i18n/language-select";
import { ThemeToggle } from "@/theme/theme-toggle";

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
  "/rates/tables": <RateTablesPage />,
  "/rates/tables/:id": <RateTablePage />,
  "/data-issues": <DataIssuesPage />,
  "/persons/merge": <PersonMergePage />,
  "/migration-report": <MigrationReportPage />,
  "/profiles": <ProfilesPage />,
  "/profiles/new": <ProfileEditor />,
  "/profiles/:id": <ProfileEditor />,
  "/settings": <SettingsPage />,
  "/firm-holidays": <FirmHolidaysPage />,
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
      <AppShell onSignOut={() => void auth.signoutRedirect()}>
        <AppRoutes />
      </AppShell>
    </AccessProvider>
  );
}

/** The screens; remounted when the User switches Profile, so every page reloads with the new Permissions (ADR-0036). */
function AppRoutes() {
  const { access } = useAccess();
  return (
    <Fragment key={access?.activeProfile?.id ?? "none"}>
      <Routes>
        {Object.entries(PAGE_ELEMENTS).map(([path, element]) => (
          <Route key={path} path={path} element={element} />
        ))}
        <Route path="*" element={<HomePage />} />
      </Routes>
    </Fragment>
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
