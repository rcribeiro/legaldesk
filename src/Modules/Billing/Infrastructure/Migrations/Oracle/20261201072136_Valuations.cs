using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class Valuations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "TIME_ENTRY_VALUATION",
                columns: table => new
                {
                    TIME_ENTRY_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    RATE_VALUE = table.Column<decimal>(type: "DECIMAL(24,10)", precision: 24, scale: 10, nullable: false),
                    CURRENCY = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: true),
                    MINUTES = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    ENTRY_VALUE = table.Column<decimal>(type: "DECIMAL(24,10)", precision: 24, scale: 10, nullable: false),
                    CATEGORY_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                    INVOICE_CATEGORY_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                    TRACE = table.Column<string>(type: "NCLOB", nullable: false),
                    FINGERPRINT = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    ENGINE_VERSION = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    PROBLEM = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                    STATE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                    VALUED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    CAUSE = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                    FROZEN_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                    VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TIME_ENTRY_VALUATION", x => x.TIME_ENTRY_ID);
                    table.CheckConstraint("CK_TIME_ENTRY_VALUATION_STATE", "STATE IN ('Current', 'Frozen')");
                });

            migrationBuilder.CreateTable(
                name: "TIME_ENTRY_VALUATION_HISTORY",
                columns: table => new
                {
                    ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    TIME_ENTRY_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    RATE_VALUE = table.Column<decimal>(type: "DECIMAL(24,10)", precision: 24, scale: 10, nullable: false),
                    CURRENCY = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: true),
                    MINUTES = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    ENTRY_VALUE = table.Column<decimal>(type: "DECIMAL(24,10)", precision: 24, scale: 10, nullable: false),
                    FINGERPRINT = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                    VALUED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    CAUSE = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                    SUPERSEDED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    NEW_CAUSE = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TIME_ENTRY_VALUATION_HISTORY", x => x.ID);
                });

            migrationBuilder.CreateTable(
                name: "VALUATION_CHECK_RUN",
                columns: table => new
                {
                    ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    CHECKED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    REASON = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                    STALE_OUTBOX = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    BILLED_CHANGED = table.Column<int>(type: "NUMBER(10)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VALUATION_CHECK_RUN", x => x.ID);
                });

            migrationBuilder.CreateIndex(
                name: "IX_TIME_ENTRY_VALUATION_STATE_ENGINE_VERSION",
                table: "TIME_ENTRY_VALUATION",
                columns: new[] { "STATE", "ENGINE_VERSION" });

            migrationBuilder.CreateIndex(
                name: "IX_TIME_ENTRY_VALUATION_HISTORY_TIME_ENTRY_ID_SUPERSEDED_AT",
                table: "TIME_ENTRY_VALUATION_HISTORY",
                columns: new[] { "TIME_ENTRY_ID", "SUPERSEDED_AT" });

            migrationBuilder.CreateIndex(
                name: "IX_VALUATION_CHECK_RUN_CHECKED_AT",
                table: "VALUATION_CHECK_RUN",
                column: "CHECKED_AT");

            // Time & Expense's time_entry (ADR-0031), migrated before Billing: a deleted entry takes its current valuation.
            migrationBuilder.Sql("ALTER TABLE TIME_ENTRY_VALUATION ADD CONSTRAINT FK_TIME_ENTRY_VALUATION_TIME_ENTRY FOREIGN KEY (TIME_ENTRY_ID) REFERENCES TIME_ENTRY (ID) ON DELETE CASCADE");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "TIME_ENTRY_VALUATION");

            migrationBuilder.DropTable(
                name: "TIME_ENTRY_VALUATION_HISTORY");

            migrationBuilder.DropTable(
                name: "VALUATION_CHECK_RUN");
        }
    }
}
