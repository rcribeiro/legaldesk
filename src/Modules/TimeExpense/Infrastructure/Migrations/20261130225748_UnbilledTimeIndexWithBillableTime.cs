using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <summary>
    /// The unbilled-time index gains <c>billable_minutes</c>, so <c>time.unbilled</c> keeps reading the index only
    /// (docs/specs/time-review-by-matter.md §4). Built without blocking saves and safe to run again after any failure: an
    /// INVALID index a failed concurrent build left behind is dropped, the new index is built CONCURRENTLY under its own
    /// name, checked to be valid, and only then is the old one dropped CONCURRENTLY. Every statement runs outside a
    /// transaction (CONCURRENTLY can't run inside one).
    /// </summary>
    public partial class UnbilledTimeIndexWithBillableTime : Migration
    {
        internal const string OldIndex = "ix_time_entry_billing_status_billable_on_pre_bill_matter_id_mi";
        internal const string NewIndex = "ix_time_entry_billing_status_billable_on_pre_bill_matter_id_wo";
        private const string OldColumns = "billing_status, billable, on_pre_bill, matter_id, duration_minutes";
        private const string NewColumns = OldColumns + ", billable_minutes";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) => Rebuild(migrationBuilder, from: OldIndex, to: NewIndex, NewColumns);

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) => Rebuild(migrationBuilder, from: NewIndex, to: OldIndex, OldColumns);

        private static void Rebuild(MigrationBuilder migrationBuilder, string from, string to, string columns)
        {
            migrationBuilder.Sql($"""
                DO $$
                BEGIN
                  IF EXISTS ({IndexQuery(to)} AND NOT i.indisvalid) THEN
                    EXECUTE format('DROP INDEX %I.%I', current_schema(), '{to}');
                  END IF;
                END $$;
                """, suppressTransaction: true);
            migrationBuilder.Sql($"CREATE INDEX CONCURRENTLY IF NOT EXISTS {to} ON time_entry ({columns})", suppressTransaction: true);
            migrationBuilder.Sql($"""
                DO $$
                BEGIN
                  IF NOT EXISTS ({IndexQuery(to)} AND i.indisvalid) THEN
                    RAISE EXCEPTION 'Index {to} is not valid after its concurrent build: run the migration again.';
                  END IF;
                END $$;
                """, suppressTransaction: true);
            migrationBuilder.Sql($"DROP INDEX CONCURRENTLY IF EXISTS {from}", suppressTransaction: true);
        }

        private static string IndexQuery(string name) =>
            $"SELECT 1 FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid JOIN pg_namespace n ON n.oid = c.relnamespace WHERE c.relname = '{name}' AND n.nspname = current_schema()";
    }
}
