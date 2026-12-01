using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <summary>
    /// Billable Time (ADR-0053 §1): the nullable column and its CHECK. Safe to run again after a partial apply: the column is
    /// added IF NOT EXISTS and the constraint only when missing. The constraint is added NOT VALID (no scan under the
    /// ACCESS EXCLUSIVE lock) and validated in a statement of its own, outside the migration's transaction, which scans
    /// with a lock that lets saves go on (docs/specs/time-review-by-matter.md §4). The unbilled-time index follows in
    /// <see cref="UnbilledTimeIndexWithBillableTime"/>.
    /// </summary>
    public partial class BillableMinutes : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE time_entry ADD COLUMN IF NOT EXISTS billable_minutes integer");
            migrationBuilder.Sql("""
                DO $$
                BEGIN
                  IF NOT EXISTS (
                    SELECT 1 FROM pg_constraint c
                    JOIN pg_class t ON t.oid = c.conrelid
                    JOIN pg_namespace n ON n.oid = t.relnamespace
                    WHERE c.conname = 'CK_TIME_ENTRY_BILLABLE_MINUTES' AND t.relname = 'time_entry' AND n.nspname = current_schema()) THEN
                    ALTER TABLE time_entry ADD CONSTRAINT "CK_TIME_ENTRY_BILLABLE_MINUTES" CHECK (billable_minutes BETWEEN 0 AND 1440) NOT VALID;
                  END IF;
                END $$;
                """);
            migrationBuilder.Sql("""ALTER TABLE time_entry VALIDATE CONSTRAINT "CK_TIME_ENTRY_BILLABLE_MINUTES" """, suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""ALTER TABLE time_entry DROP CONSTRAINT IF EXISTS "CK_TIME_ENTRY_BILLABLE_MINUTES" """);
            migrationBuilder.Sql("ALTER TABLE time_entry DROP COLUMN IF EXISTS billable_minutes");
        }
    }
}
