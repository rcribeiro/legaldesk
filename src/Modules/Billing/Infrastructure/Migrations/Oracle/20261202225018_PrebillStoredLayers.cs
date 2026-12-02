using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PrebillStoredLayers : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "AMOUNTS_VERSION",
            table: "PREBILL_MATTER",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.AddColumn<int>(
            name: "CONTENT_VERSION",
            table: "PREBILL_MATTER",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 1);

        migrationBuilder.AddColumn<bool>(
            name: "SPREAD_PENDING",
            table: "PREBILL_MATTER",
            type: "NUMBER(1)",
            nullable: false,
            defaultValue: false);

        migrationBuilder.AlterColumn<decimal>(
            name: "LINE_VALUE",
            table: "PREBILL_LINE",
            type: "DECIMAL(24,10)",
            precision: 24,
            scale: 10,
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "DECIMAL(18,6)",
            oldPrecision: 18,
            oldScale: 6);

        migrationBuilder.AlterColumn<decimal>(
            name: "RATE",
            table: "PREBILL_LINE",
            type: "DECIMAL(24,10)",
            precision: 24,
            scale: 10,
            nullable: true,
            oldClrType: typeof(decimal),
            oldType: "DECIMAL(18,6)",
            oldPrecision: 18,
            oldScale: 6,
            oldNullable: true);

        migrationBuilder.AddColumn<string>(
            name: "MATH_TERMS",
            table: "PREBILL",
            type: "CLOB",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "PREBILL_GROUP",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                MATTER_POSITION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                BILLED_AS_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                RATE = table.Column<decimal>(type: "DECIMAL(24,10)", precision: 24, scale: 10, nullable: false),
                INVOICE_CATEGORY_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                RATE_CURRENCY = table.Column<string>(type: "NVARCHAR2(3)", maxLength: 3, nullable: false),
                FACTOR = table.Column<decimal>(type: "DECIMAL(18,10)", precision: 18, scale: 10, nullable: false),
                GROUP_MONTH = table.Column<string>(type: "NVARCHAR2(10)", nullable: false),
                ROUNDING_PERIOD = table.Column<string>(type: "NVARCHAR2(10)", nullable: true),
                GROUP_KEY = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                LINE_COUNT = table.Column<int>(type: "NUMBER(10)", nullable: false),
                MINUTES = table.Column<int>(type: "NUMBER(10)", nullable: false),
                VALUE_SUM = table.Column<decimal>(type: "DECIMAL(38,10)", precision: 38, scale: 10, nullable: false),
                AMOUNT = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_GROUP", x => x.ID);
                table.ForeignKey(
                    name: "FK_PREBILL_GROUP_PREBILL_PREBILL_ID",
                    column: x => x.PREBILL_ID,
                    principalTable: "PREBILL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PREBILL_REVIEW_REQUEST",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                IDEMPOTENCY_KEY = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                BODY_HASH = table.Column<string>(type: "NVARCHAR2(64)", maxLength: 64, nullable: false),
                HTTP_STATUS = table.Column<int>(type: "NUMBER(10)", nullable: false),
                OUTCOME = table.Column<string>(type: "CLOB", nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_REVIEW_REQUEST", x => x.ID);
                table.CheckConstraint("CK_PREBILL_REVIEW_REQUEST_OUTCOME", "OUTCOME IS JSON");
                table.ForeignKey(
                    name: "FK_PREBILL_REVIEW_REQUEST_PREBILL_PREBILL_ID",
                    column: x => x.PREBILL_ID,
                    principalTable: "PREBILL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "PREBILL_TOTALS",
            columns: table => new
            {
                PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                FEES_GROSS = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                DISCOUNTS = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                FEES_NET = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                EXPENSES = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                TOTAL = table.Column<decimal>(type: "DECIMAL(18,2)", precision: 18, scale: 2, nullable: false),
                LINE_COUNT = table.Column<int>(type: "NUMBER(10)", nullable: false),
                MINUTES = table.Column<int>(type: "NUMBER(10)", nullable: false),
                RESPREAD_GENERATION = table.Column<long>(type: "NUMBER(19)", nullable: false),
                CLEAN_GENERATION = table.Column<long>(type: "NUMBER(19)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_TOTALS", x => x.PREBILL_ID);
                table.ForeignKey(
                    name: "FK_PREBILL_TOTALS_PREBILL_PREBILL_ID",
                    column: x => x.PREBILL_ID,
                    principalTable: "PREBILL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_MATH_TERMS",
            table: "PREBILL",
            sql: "MATH_TERMS IS JSON");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_GROUP_PREBILL_ID_BILLED_AS_ID",
            table: "PREBILL_GROUP",
            columns: new[] { "PREBILL_ID", "BILLED_AS_ID" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_GROUP_PREBILL_ID_MATTER_POSITION_GROUP_KEY",
            table: "PREBILL_GROUP",
            columns: new[] { "PREBILL_ID", "MATTER_POSITION", "GROUP_KEY" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_REVIEW_REQUEST_CREATED_AT",
            table: "PREBILL_REVIEW_REQUEST",
            column: "CREATED_AT");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_REVIEW_REQUEST_PREBILL_ID_IDEMPOTENCY_KEY",
            table: "PREBILL_REVIEW_REQUEST",
            columns: new[] { "PREBILL_ID", "IDEMPOTENCY_KEY" },
            unique: true);

        // Every Pre-bill's totals, as its header has them (prebill-review §3.1): the header keeps state, the totals row the amounts.
        // Groups are not backfilled here: their key's hash is computed by one function (PrebillGroupKey.Hash), so the nightly layer
        // check builds them from the lines of Pre-bills in review generated before them (which have no terms and are never recomputed).
        migrationBuilder.Sql("INSERT INTO PREBILL_TOTALS (PREBILL_ID, FEES_GROSS, DISCOUNTS, FEES_NET, EXPENSES, TOTAL, LINE_COUNT, MINUTES, RESPREAD_GENERATION, CLEAN_GENERATION) SELECT ID, FEES_GROSS, DISCOUNTS, FEES_NET, EXPENSES, TOTAL, LINE_COUNT, MINUTES, 0, 0 FROM PREBILL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<decimal>(
            name: "RATE",
            table: "PREBILL_LINE",
            type: "DECIMAL(18,6)",
            precision: 18,
            scale: 6,
            nullable: true,
            oldClrType: typeof(decimal),
            oldType: "DECIMAL(24,10)",
            oldPrecision: 24,
            oldScale: 10,
            oldNullable: true);

        migrationBuilder.DropTable(
            name: "PREBILL_GROUP");

        migrationBuilder.DropTable(
            name: "PREBILL_REVIEW_REQUEST");

        migrationBuilder.DropTable(
            name: "PREBILL_TOTALS");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_MATH_TERMS",
            table: "PREBILL");

        migrationBuilder.DropColumn(
            name: "AMOUNTS_VERSION",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "CONTENT_VERSION",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "SPREAD_PENDING",
            table: "PREBILL_MATTER");

        migrationBuilder.DropColumn(
            name: "MATH_TERMS",
            table: "PREBILL");

        migrationBuilder.AlterColumn<decimal>(
            name: "LINE_VALUE",
            table: "PREBILL_LINE",
            type: "DECIMAL(18,6)",
            precision: 18,
            scale: 6,
            nullable: false,
            oldClrType: typeof(decimal),
            oldType: "DECIMAL(24,10)",
            oldPrecision: 24,
            oldScale: 10);
    }
}
