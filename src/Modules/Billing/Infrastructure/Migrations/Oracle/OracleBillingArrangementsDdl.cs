using Microsoft.EntityFrameworkCore.Migrations;

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <summary>
/// The Oracle <c>BillingArrangements</c> schema, as EF generated it (<c>dotnet ef migrations script FeeTypes BillingArrangements</c>),
/// each statement guarded so it can run again: Oracle commits DDL, so a migration that failed part-way is retried from the start
/// and must skip what already exists (ORA-00955 name in use, ORA-02260/02261 key exists, ORA-02264 constraint name in use,
/// ORA-02275 such a key exists, ORA-01408 such an index exists). <b>Frozen:</b> never edit once released.
/// </summary>
internal static class OracleBillingArrangementsDdl
{
    public static readonly string[] Statements =
    [
        """
        CREATE TABLE
        "BILLING_ARRANGEMENT" (
            "ID" RAW(16) NOT NULL,
            "CODE" NVARCHAR2(20) NOT NULL,
            "NAME" NVARCHAR2(200) NOT NULL,
            "NAME_KEY" NVARCHAR2(200) NOT NULL,
            "NAME_SEARCH" NVARCHAR2(200),
            "CLIENT_ID" RAW(16) NOT NULL,
            "FEE_TYPE_ID" RAW(16),
            "CURRENCY" NVARCHAR2(3) NOT NULL,
            "INVOICE_LANGUAGE" NVARCHAR2(5) NOT NULL,
            "COVER_LETTER_LANGUAGE" NVARCHAR2(5),
            "NARRATIVE" NCLOB,
            "NOTES" NCLOB,
            "ACTIVE" NUMBER(1) NOT NULL,
            "INACTIVE_REASON" NVARCHAR2(2000),
            "STATUS" NVARCHAR2(20) NOT NULL,
            "STATUS_MONTH" NVARCHAR2(10) NOT NULL,
            "PAYORS_CHANGED_BY_USER" NUMBER(1) NOT NULL,
            "LEGACY_SOURCE" NVARCHAR2(60),
            "LEGACY_ID" NVARCHAR2(100),
            "CREATED_BY" NVARCHAR2(200) NOT NULL,
            "CREATED_AT" TIMESTAMP(7) WITH TIME ZONE NOT NULL,
            "UPDATED_BY" NVARCHAR2(200) NOT NULL,
            "UPDATED_AT" TIMESTAMP(7) WITH TIME ZONE NOT NULL,
            "VERSION" NUMBER(10) NOT NULL,
            CONSTRAINT "PK_BILLING_ARRANGEMENT" PRIMARY KEY ("ID"),
            CONSTRAINT "FK_BILLING_ARRANGEMENT_FEE_TYPE_FEE_TYPE_ID" FOREIGN KEY ("FEE_TYPE_ID") REFERENCES "FEE_TYPE" ("ID")
        )
        """,
        """
        ALTER TABLE "BILLING_ARRANGEMENT" ADD CONSTRAINT "CK_BILLING_ARRANGEMENT_STATUS" CHECK (STATUS IN ('Ready', 'Incomplete', 'Inactive'))
        """,
        """
        CREATE TABLE
        "BILLING_COUNTER" (
            "COUNTER_KEY" NVARCHAR2(100) NOT NULL,
            "COUNTER_VALUE" NUMBER(19) NOT NULL,
            CONSTRAINT "PK_BILLING_COUNTER" PRIMARY KEY ("COUNTER_KEY")
        )
        """,
        """
        CREATE TABLE
        "BILLING_COVERAGE_CHECK_REQUEST" (
            "ID" RAW(16) NOT NULL,
            "REQUESTED_BY" NVARCHAR2(200) NOT NULL,
            "REQUESTED_AT" TIMESTAMP(7) WITH TIME ZONE NOT NULL,
            "STARTED_AT" TIMESTAMP(7) WITH TIME ZONE,
            "FINISHED_AT" TIMESTAMP(7) WITH TIME ZONE,
            "OPEN_ISSUES" NUMBER(10),
            "FAILURE" NVARCHAR2(2000),
            CONSTRAINT "PK_BILLING_COVERAGE_CHECK_REQUEST" PRIMARY KEY ("ID")
        )
        """,
        """
        CREATE TABLE
        "BILLING_ISSUE" (
            "ID" RAW(16) NOT NULL,
            "CODE" NVARCHAR2(60) NOT NULL,
            "MATTER_ID" RAW(16) NOT NULL,
            "ITEM_KIND" NVARCHAR2(20) NOT NULL,
            "MONTH" NVARCHAR2(10) NOT NULL,
            "ITEMS" NUMBER(10) NOT NULL,
            "STATE" NVARCHAR2(20) NOT NULL,
            "OPENED_BY" NVARCHAR2(200) NOT NULL,
            "OPENED_AT" TIMESTAMP(7) WITH TIME ZONE NOT NULL,
            "CHECKED_AT" TIMESTAMP(7) WITH TIME ZONE NOT NULL,
            "CLOSED_AT" TIMESTAMP(7) WITH TIME ZONE,
            "CLOSED_BY" NVARCHAR2(200),
            CONSTRAINT "PK_BILLING_ISSUE" PRIMARY KEY ("ID")
        )
        """,
        """
        ALTER TABLE "BILLING_ISSUE" ADD CONSTRAINT "CK_BILLING_ISSUE_ITEM_KIND" CHECK (ITEM_KIND IN ('Fees', 'Services', 'Expenses', 'SuccessFees'))
        """,
        """
        ALTER TABLE "BILLING_ISSUE" ADD CONSTRAINT "CK_BILLING_ISSUE_STATE" CHECK (STATE IN ('Open', 'Resolved', 'Dismissed'))
        """,
        """
        CREATE TABLE
        "BILLING_ARRANGEMENT_CHANGE" (
            "ID" RAW(16) NOT NULL,
            "ARRANGEMENT_ID" RAW(16) NOT NULL,
            "KIND" NVARCHAR2(30) NOT NULL,
            "REASON" NVARCHAR2(2000),
            "DETAIL" NCLOB,
            "CHANGED_BY" NVARCHAR2(200) NOT NULL,
            "CHANGED_AT" TIMESTAMP(7) WITH TIME ZONE NOT NULL,
            CONSTRAINT "PK_BILLING_ARRANGEMENT_CHANGE" PRIMARY KEY ("ID"),
            CONSTRAINT "FK_BILLING_ARRANGEMENT_CHANGE_BILLING_ARRANGEMENT_ARRANGEMENT_ID" FOREIGN KEY ("ARRANGEMENT_ID") REFERENCES "BILLING_ARRANGEMENT" ("ID") ON DELETE CASCADE
        )
        """,
        """
        ALTER TABLE "BILLING_ARRANGEMENT_CHANGE" ADD CONSTRAINT "CK_BILLING_ARRANGEMENT_CHANGE_KIND" CHECK (KIND IN ('Created', 'Updated', 'CoverageChanged', 'CoverageMovedIn', 'CoverageMovedOut', 'Deactivated', 'Activated', 'PayorsMerged'))
        """,
        """
        CREATE TABLE
        "BILLING_ARRANGEMENT_PAYOR" (
            "ID" RAW(16) NOT NULL,
            "PERSON_ID" RAW(16) NOT NULL,
            "ADDRESS_ID" RAW(16),
            "SHARE_PERCENT" DECIMAL(5,2) NOT NULL,
            "PO_NUMBER" NVARCHAR2(50),
            "ARRANGEMENT_ID" RAW(16) NOT NULL,
            CONSTRAINT "PK_BILLING_ARRANGEMENT_PAYOR" PRIMARY KEY ("ID"),
            CONSTRAINT "FK_BILLING_ARRANGEMENT_PAYOR_BILLING_ARRANGEMENT_ARRANGEMENT_ID" FOREIGN KEY ("ARRANGEMENT_ID") REFERENCES "BILLING_ARRANGEMENT" ("ID") ON DELETE CASCADE
        )
        """,
        """
        ALTER TABLE "BILLING_ARRANGEMENT_PAYOR" ADD CONSTRAINT "CK_BILLING_ARRANGEMENT_PAYOR_SHARE_PERCENT" CHECK (SHARE_PERCENT BETWEEN 0.01 AND 100)
        """,
        """
        CREATE TABLE
        "BILLING_COVERAGE" (
            "ID" RAW(16) NOT NULL,
            "ARRANGEMENT_ID" RAW(16) NOT NULL,
            "MATTER_ID" RAW(16) NOT NULL,
            "ITEM_KIND" NVARCHAR2(20) NOT NULL,
            "FROM_MONTH" NVARCHAR2(10) NOT NULL,
            "TO_MONTH" NVARCHAR2(10),
            "CREATED_BY" NVARCHAR2(200) NOT NULL,
            "CREATED_AT" TIMESTAMP(7) WITH TIME ZONE NOT NULL,
            CONSTRAINT "PK_BILLING_COVERAGE" PRIMARY KEY ("ID"),
            CONSTRAINT "FK_BILLING_COVERAGE_BILLING_ARRANGEMENT_ARRANGEMENT_ID" FOREIGN KEY ("ARRANGEMENT_ID") REFERENCES "BILLING_ARRANGEMENT" ("ID") ON DELETE CASCADE
        )
        """,
        """
        ALTER TABLE "BILLING_COVERAGE" ADD CONSTRAINT "CK_BILLING_COVERAGE_ITEM_KIND" CHECK (ITEM_KIND IN ('Fees', 'Services', 'Expenses', 'SuccessFees'))
        """,
        """
        CREATE INDEX "IX_BILLING_ARRANGEMENT_CLIENT_ID" ON "BILLING_ARRANGEMENT" ("CLIENT_ID")
        """,
        """
        CREATE UNIQUE INDEX "IX_BILLING_ARRANGEMENT_CLIENT_ID_NAME_KEY" ON "BILLING_ARRANGEMENT" ("CLIENT_ID", "NAME_KEY")
        """,
        """
        CREATE UNIQUE INDEX "IX_BILLING_ARRANGEMENT_CODE" ON "BILLING_ARRANGEMENT" ("CODE")
        """,
        """
        CREATE INDEX "IX_BILLING_ARRANGEMENT_FEE_TYPE_ID" ON "BILLING_ARRANGEMENT" ("FEE_TYPE_ID")
        """,
        """
        CREATE UNIQUE INDEX "IX_BILLING_ARRANGEMENT_LEGACY_SOURCE_LEGACY_ID" ON "BILLING_ARRANGEMENT" ("LEGACY_SOURCE", "LEGACY_ID")
        """,
        """
        CREATE INDEX "IX_BILLING_ARRANGEMENT_NAME_SEARCH" ON "BILLING_ARRANGEMENT" ("NAME_SEARCH")
        """,
        """
        CREATE INDEX "IX_BILLING_ARRANGEMENT_STATUS" ON "BILLING_ARRANGEMENT" ("STATUS")
        """,
        """
        CREATE INDEX "IX_BILLING_ARRANGEMENT_STATUS_MONTH" ON "BILLING_ARRANGEMENT" ("STATUS_MONTH")
        """,
        """
        CREATE INDEX "IX_BILLING_ARRANGEMENT_CHANGE_ARRANGEMENT_ID_CHANGED_AT" ON "BILLING_ARRANGEMENT_CHANGE" ("ARRANGEMENT_ID", "CHANGED_AT")
        """,
        """
        CREATE INDEX "IX_BILLING_ARRANGEMENT_PAYOR_ADDRESS_ID" ON "BILLING_ARRANGEMENT_PAYOR" ("ADDRESS_ID")
        """,
        """
        CREATE INDEX "IX_BILLING_ARRANGEMENT_PAYOR_ARRANGEMENT_ID_PERSON_ID" ON "BILLING_ARRANGEMENT_PAYOR" ("ARRANGEMENT_ID", "PERSON_ID")
        """,
        """
        CREATE INDEX "IX_BILLING_ARRANGEMENT_PAYOR_PERSON_ID" ON "BILLING_ARRANGEMENT_PAYOR" ("PERSON_ID")
        """,
        """
        CREATE INDEX "IX_BILLING_COVERAGE_ARRANGEMENT_ID" ON "BILLING_COVERAGE" ("ARRANGEMENT_ID")
        """,
        """
        CREATE UNIQUE INDEX "IX_BILLING_COVERAGE_MATTER_ID_ITEM_KIND_FROM_MONTH" ON "BILLING_COVERAGE" ("MATTER_ID", "ITEM_KIND", "FROM_MONTH")
        """,
        """
        CREATE INDEX "IX_BILLING_COVERAGE_CHECK_REQUEST_FINISHED_AT" ON "BILLING_COVERAGE_CHECK_REQUEST" ("FINISHED_AT")
        """,
        """
        CREATE UNIQUE INDEX "IX_BILLING_ISSUE_CODE_MATTER_ID_ITEM_KIND_MONTH" ON "BILLING_ISSUE" ("CODE", "MATTER_ID", "ITEM_KIND", "MONTH")
        """,
        """
        CREATE INDEX "IX_BILLING_ISSUE_STATE_MATTER_ID" ON "BILLING_ISSUE" ("STATE", "MATTER_ID")
        """,
    ];

    public static void Up(MigrationBuilder migrationBuilder)
    {
        foreach (var statement in Statements)
        {
            migrationBuilder.Sql(PayorsToArrangementsSql.Guarded(statement, -955, -2260, -2261, -2264, -2275, -1408));
        }
    }
}
