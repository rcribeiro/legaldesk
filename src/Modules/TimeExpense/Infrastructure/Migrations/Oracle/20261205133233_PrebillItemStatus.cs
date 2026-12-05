using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PrebillItemStatus : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AlterColumn<string>(
            name: "ACTION",
            table: "TIME_ENTRY_APPROVAL_HISTORY",
            type: "NVARCHAR2(32)",
            maxLength: 32,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "NVARCHAR2(20)",
            oldMaxLength: 20);

        migrationBuilder.AddColumn<Guid>(
            name: "INVOICE_REF",
            table: "TIME_ENTRY",
            type: "RAW(16)",
            nullable: true);

        migrationBuilder.CreateTable(
            name: "PREBILL_ITEM_SYNC",
            columns: table => new
            {
                PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                GENERATION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                TARGET = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                INVOICE_REF = table.Column<Guid>(type: "RAW(16)", nullable: true),
                AFTER_ENTRY_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                APPLIED = table.Column<int>(type: "NUMBER(10)", nullable: false),
                TOTAL = table.Column<int>(type: "NUMBER(10)", nullable: false),
                FINISHED = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_ITEM_SYNC", x => x.PREBILL_ID);
                table.CheckConstraint("CK_PREBILL_ITEM_SYNC_TARGET", "TARGET IN ('billed', 'on-prebill', 'released')");
            });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PREBILL_ITEM_SYNC");

        migrationBuilder.DropColumn(
            name: "INVOICE_REF",
            table: "TIME_ENTRY");

        migrationBuilder.AlterColumn<string>(
            name: "ACTION",
            table: "TIME_ENTRY_APPROVAL_HISTORY",
            type: "NVARCHAR2(20)",
            maxLength: 20,
            nullable: false,
            oldClrType: typeof(string),
            oldType: "NVARCHAR2(32)",
            oldMaxLength: 32);
    }
}
