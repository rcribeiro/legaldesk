using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class BillingReview : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Safe to run again after a partial apply (docs/specs/time-review-by-matter.md §4): columns IF NOT EXISTS (NOT NULL with a
            // constant default is metadata-only on PostgreSQL 11+); CHECKs added NOT VALID (no scan under the ACCESS EXCLUSIVE lock)
            // and validated outside the transaction, which lets saves go on; the index built CONCURRENTLY.
            migrationBuilder.Sql("ALTER TABLE time_entry_approval_history ADD COLUMN IF NOT EXISTS changes jsonb");
            migrationBuilder.Sql("ALTER TABLE time_entry_approval_history ADD COLUMN IF NOT EXISTS kind character varying(10) NOT NULL DEFAULT 'Quality'");
            migrationBuilder.Sql("ALTER TABLE time_entry ADD COLUMN IF NOT EXISTS billing_review_status character varying(10) NOT NULL DEFAULT 'Pending'");
            migrationBuilder.Sql("ALTER TABLE time_entry ADD COLUMN IF NOT EXISTS billing_reviewed_at timestamp with time zone");
            migrationBuilder.Sql("ALTER TABLE time_entry ADD COLUMN IF NOT EXISTS billing_reviewed_by character varying(200)");
            AddCheck(migrationBuilder, "time_entry_approval_history", "CK_TIME_ENTRY_APPROVAL_HISTORY_KIND", "kind IN ('Quality', 'Billing')");
            AddCheck(migrationBuilder, "time_entry", "CK_TIME_ENTRY_BILLING_REVIEW_STATUS", "billing_review_status IN ('Pending', 'Reviewed')");

            // Revisão por caso's level 2: built without blocking saves; a failed concurrent build leaves an INVALID index, dropped
            // first so a rerun builds it again.
            migrationBuilder.Sql("""
                DO $$ BEGIN
                  IF EXISTS (SELECT 1 FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid
                             WHERE c.relname = 'ix_time_entry_matter_id_billing_review_status_worked_on_create'
                               AND c.relnamespace = current_schema()::regnamespace AND NOT i.indisvalid) THEN
                    EXECUTE 'DROP INDEX ix_time_entry_matter_id_billing_review_status_worked_on_create';
                  END IF;
                END $$;
                """, suppressTransaction: true);
            migrationBuilder.Sql(
                "CREATE INDEX CONCURRENTLY IF NOT EXISTS ix_time_entry_matter_id_billing_review_status_worked_on_create ON time_entry (matter_id, billing_review_status, worked_on, created_at, id)",
                suppressTransaction: true);
        }

        /// <summary>Adds a CHECK NOT VALID when missing, then validates it in a statement of its own, outside the transaction.</summary>
        private static void AddCheck(MigrationBuilder migrationBuilder, string table, string name, string condition)
        {
            migrationBuilder.Sql($"""
                DO $$
                BEGIN
                  IF NOT EXISTS (
                    SELECT 1 FROM pg_constraint c
                    JOIN pg_class t ON t.oid = c.conrelid
                    JOIN pg_namespace n ON n.oid = t.relnamespace
                    WHERE c.conname = '{name}' AND t.relname = '{table}' AND n.nspname = current_schema()) THEN
                    ALTER TABLE {table} ADD CONSTRAINT "{name}" CHECK ({condition}) NOT VALID;
                  END IF;
                END $$;
                """);
            migrationBuilder.Sql($"""ALTER TABLE {table} VALIDATE CONSTRAINT "{name}" """, suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("DROP INDEX IF EXISTS ix_time_entry_matter_id_billing_review_status_worked_on_create");
            migrationBuilder.Sql("""ALTER TABLE time_entry DROP CONSTRAINT IF EXISTS "CK_TIME_ENTRY_BILLING_REVIEW_STATUS" """);
            migrationBuilder.Sql("""ALTER TABLE time_entry_approval_history DROP CONSTRAINT IF EXISTS "CK_TIME_ENTRY_APPROVAL_HISTORY_KIND" """);
            migrationBuilder.Sql("ALTER TABLE time_entry DROP COLUMN IF EXISTS billing_reviewed_by");
            migrationBuilder.Sql("ALTER TABLE time_entry DROP COLUMN IF EXISTS billing_reviewed_at");
            migrationBuilder.Sql("ALTER TABLE time_entry DROP COLUMN IF EXISTS billing_review_status");
            migrationBuilder.Sql("ALTER TABLE time_entry_approval_history DROP COLUMN IF EXISTS kind");
            migrationBuilder.Sql("ALTER TABLE time_entry_approval_history DROP COLUMN IF EXISTS changes");
        }
    }
}
