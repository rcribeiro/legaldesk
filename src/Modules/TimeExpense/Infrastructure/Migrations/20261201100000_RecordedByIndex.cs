using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <summary>
    /// <c>time_entry (created_by, worked_on)</c>: what a User with <c>time-entries.record-for-others</c> recorded (ADR-0036 §11;
    /// docs/specs/access-by-permission.md §4). Built without blocking saves and safe to run again after any failure, as
    /// <c>UnbilledTimeIndexWithBillableTime</c>: an INVALID index a failed concurrent build left behind is dropped, the index is
    /// built CONCURRENTLY, and checked to be valid. Every statement runs outside a transaction.
    /// </summary>
    public partial class RecordedByIndex : Migration
    {
        internal const string Index = "ix_time_entry_created_by_worked_on";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql($"""
                DO $$
                BEGIN
                  IF EXISTS ({IndexQuery} AND NOT i.indisvalid) THEN
                    EXECUTE format('DROP INDEX %I.%I', current_schema(), '{Index}');
                  END IF;
                END $$;
                """, suppressTransaction: true);
            migrationBuilder.Sql($"CREATE INDEX CONCURRENTLY IF NOT EXISTS {Index} ON time_entry (created_by, worked_on)", suppressTransaction: true);
            migrationBuilder.Sql($"""
                DO $$
                BEGIN
                  IF NOT EXISTS ({IndexQuery} AND i.indisvalid) THEN
                    RAISE EXCEPTION 'Index {Index} is not valid after its concurrent build: run the migration again.';
                  END IF;
                END $$;
                """, suppressTransaction: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            migrationBuilder.Sql($"DROP INDEX CONCURRENTLY IF EXISTS {Index}", suppressTransaction: true);

        private static string IndexQuery =>
            $"SELECT 1 FROM pg_index i JOIN pg_class c ON c.oid = i.indexrelid JOIN pg_namespace n ON n.oid = c.relnamespace WHERE c.relname = '{Index}' AND n.nspname = current_schema()";
    }
}
