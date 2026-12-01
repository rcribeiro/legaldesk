using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <summary>
    /// Revaluation reads time billed as a Professional by month (ADR-0041): the billed-as index gains <c>worked_on</c>. Built without
    /// blocking saves and safe to run again after any failure, like <see cref="UnbilledTimeIndexWithBillableTime"/>: an INVALID
    /// index left by a failed concurrent build is dropped, the new one is built CONCURRENTLY, checked to be valid, and only then
    /// is the old one dropped CONCURRENTLY. Every statement runs outside a transaction.
    /// </summary>
    public partial class BilledAsIndex : Migration
    {
        private const string OldIndex = "ix_time_entry_billed_as_professional_id";
        private const string NewIndex = "ix_time_entry_billed_as_professional_id_worked_on";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder) =>
            Rebuild(migrationBuilder, from: OldIndex, to: NewIndex, "billed_as_professional_id, worked_on");

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            Rebuild(migrationBuilder, from: NewIndex, to: OldIndex, "billed_as_professional_id");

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
