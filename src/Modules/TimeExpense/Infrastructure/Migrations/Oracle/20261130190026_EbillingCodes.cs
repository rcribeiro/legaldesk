using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class EbillingCodes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "EBILLING_ACTIVITY",
            table: "TIME_ENTRY",
            type: "NVARCHAR2(10)",
            maxLength: 10,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "EBILLING_CODE_SET",
            table: "TIME_ENTRY",
            type: "NVARCHAR2(30)",
            maxLength: 30,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "EBILLING_PHASE",
            table: "TIME_ENTRY",
            type: "NVARCHAR2(10)",
            maxLength: 10,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "EBILLING_TASK",
            table: "TIME_ENTRY",
            type: "NVARCHAR2(10)",
            maxLength: 10,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "EBILLING_CODE_SET",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                SET_KEY = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: false),
                NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                DESCRIPTION = table.Column<string>(type: "NVARCHAR2(1000)", maxLength: 1000, nullable: true),
                ACTIVE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                SOURCE = table.Column<string>(type: "NVARCHAR2(500)", maxLength: 500, nullable: true),
                SOURCE_VERSION = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                NOTICE = table.Column<string>(type: "NVARCHAR2(1000)", maxLength: 1000, nullable: true),
                SEED_KEY = table.Column<string>(type: "NVARCHAR2(30)", maxLength: 30, nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EBILLING_CODE_SET", x => x.ID);
            });

        migrationBuilder.CreateTable(
            name: "EBILLING_CODE",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CODE_SET_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                CODE_TYPE = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                CODE_TEXT = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false),
                NAME = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                PHASE_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                ACTIVE = table.Column<bool>(type: "NUMBER(1)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_EBILLING_CODE", x => x.ID);
                table.CheckConstraint("CK_EBILLING_CODE_CODE_TYPE", "CODE_TYPE IN ('Phase', 'Task', 'Activity', 'Expense')");
                table.ForeignKey(
                    name: "FK_EBILLING_CODE_EBILLING_CODE_PHASE_ID",
                    column: x => x.PHASE_ID,
                    principalTable: "EBILLING_CODE",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "FK_EBILLING_CODE_EBILLING_CODE_SET_CODE_SET_ID",
                    column: x => x.CODE_SET_ID,
                    principalTable: "EBILLING_CODE_SET",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_EBILLING_CODE_CODE_SET_ID_CODE_TYPE_CODE_TEXT",
            table: "EBILLING_CODE",
            columns: new[] { "CODE_SET_ID", "CODE_TYPE", "CODE_TEXT" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "IX_EBILLING_CODE_PHASE_ID",
            table: "EBILLING_CODE",
            column: "PHASE_ID");

        migrationBuilder.CreateIndex(
            name: "IX_EBILLING_CODE_SET_SET_KEY",
            table: "EBILLING_CODE_SET",
            column: "SET_KEY",
            unique: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "EBILLING_CODE");

        migrationBuilder.DropTable(
            name: "EBILLING_CODE_SET");

        migrationBuilder.DropColumn(
            name: "EBILLING_ACTIVITY",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "EBILLING_CODE_SET",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "EBILLING_PHASE",
            table: "TIME_ENTRY");

        migrationBuilder.DropColumn(
            name: "EBILLING_TASK",
            table: "TIME_ENTRY");
    }
}
