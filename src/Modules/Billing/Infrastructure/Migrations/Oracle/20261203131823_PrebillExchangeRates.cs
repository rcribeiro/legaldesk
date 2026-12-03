using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class PrebillExchangeRates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PAYOR_CURRENCY",
                table: "PREBILL_PAYOR_TOTAL",
                type: "NVARCHAR2(3)",
                maxLength: 3,
                nullable: true);

            migrationBuilder.AddColumn<decimal>(
                name: "PAYOR_RATE",
                table: "PREBILL_PAYOR_TOTAL",
                type: "DECIMAL(18,10)",
                precision: 18,
                scale: 10,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PREBILL_EXCHANGE_RATE",
                columns: table => new
                {
                    ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    FROM_CURRENCY = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                    TO_CURRENCY = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                    RATE = table.Column<decimal>(type: "DECIMAL(18,10)", precision: 18, scale: 10, nullable: false),
                    REFERENCE_DATE = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                    RATE_DATE = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                    SOURCE = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                    BULLETIN = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: true),
                    INVERTED = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                    LOOKBACK_DAYS = table.Column<int>(type: "NUMBER(10)", nullable: false),
                    EXCHANGE_RATE_ID = table.Column<Guid>(type: "RAW(16)", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PREBILL_EXCHANGE_RATE", x => x.ID);
                    table.CheckConstraint("CK_PREBILL_EXCHANGE_RATE_RATE", "RATE BETWEEN 0.0000000001 AND 99999999.9999999999");
                    table.CheckConstraint("CK_PREBILL_EXCHANGE_RATE_SOURCE", "SOURCE IN ('Ptax', 'Tenant', 'Legacy')");
                    table.ForeignKey(
                        name: "FK_PREBILL_EXCHANGE_RATE_PREBILL_PREBILL_ID",
                        column: x => x.PREBILL_ID,
                        principalTable: "PREBILL",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PREBILL_EXCHANGE_RATE_PREBILL_ID_FROM_CURRENCY_TO_CURRENCY",
                table: "PREBILL_EXCHANGE_RATE",
                columns: new[] { "PREBILL_ID", "FROM_CURRENCY", "TO_CURRENCY" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PREBILL_EXCHANGE_RATE");

            migrationBuilder.DropColumn(
                name: "PAYOR_CURRENCY",
                table: "PREBILL_PAYOR_TOTAL");

            migrationBuilder.DropColumn(
                name: "PAYOR_RATE",
                table: "PREBILL_PAYOR_TOTAL");
        }
    }
}
