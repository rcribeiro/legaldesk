using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class PrebillInstructions : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT");

        migrationBuilder.CreateTable(
            name: "PREBILL_INSTRUCTION",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                PREBILL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                INSTRUCTION_LEVEL = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                KIND = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                SECTION_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                LINE_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                SOURCE_ID = table.Column<Guid>(type: "RAW(16)", nullable: true),
                PAYOR_POSITION = table.Column<int>(type: "NUMBER(10)", nullable: true),
                INSTRUCTION_TEXT = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: false),
                TEXT_KEY = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                REQUEST_KEY = table.Column<string>(type: "NVARCHAR2(400)", maxLength: 400, nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                EDITED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: true),
                EDITED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: true),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_PREBILL_INSTRUCTION", x => x.ID);
                table.CheckConstraint("CK_PREBILL_INSTRUCTION_INSTRUCTION_LEVEL", "INSTRUCTION_LEVEL IN ('Prebill', 'Matter', 'Line', 'Payor', 'Instalment')");
                table.CheckConstraint("CK_PREBILL_INSTRUCTION_KIND", "KIND IN ('Instruction', 'InvoiceText', 'ServicePhrase')");
                table.ForeignKey(
                    name: "FK_PREBILL_INSTRUCTION_PREBILL_LINE_LINE_ID",
                    column: x => x.LINE_ID,
                    principalTable: "PREBILL_LINE",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_PREBILL_INSTRUCTION_PREBILL_MATTER_SECTION_ID",
                    column: x => x.SECTION_ID,
                    principalTable: "PREBILL_MATTER",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "FK_PREBILL_INSTRUCTION_PREBILL_PREBILL_ID",
                    column: x => x.PREBILL_ID,
                    principalTable: "PREBILL",
                    principalColumn: "ID",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT",
            sql: "KIND IN ('Generated', 'ValuesChanged', 'Canceled', 'Instruction')");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_INSTRUCTION_LINE_ID",
            table: "PREBILL_INSTRUCTION",
            column: "LINE_ID");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_INSTRUCTION_PREBILL_ID_CREATED_AT_ID",
            table: "PREBILL_INSTRUCTION",
            columns: new[] { "PREBILL_ID", "CREATED_AT", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_INSTRUCTION_REQUEST_KEY",
            table: "PREBILL_INSTRUCTION",
            column: "REQUEST_KEY",
            unique: true,
            filter: "\"REQUEST_KEY\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_INSTRUCTION_SECTION_ID_CREATED_AT_ID",
            table: "PREBILL_INSTRUCTION",
            columns: new[] { "SECTION_ID", "CREATED_AT", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_PREBILL_INSTRUCTION_TEXT_KEY",
            table: "PREBILL_INSTRUCTION",
            column: "TEXT_KEY",
            unique: true,
            filter: "\"TEXT_KEY\" IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "PREBILL_INSTRUCTION");

        migrationBuilder.DropCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT");

        migrationBuilder.AddCheckConstraint(
            name: "CK_PREBILL_EVENT_KIND",
            table: "PREBILL_EVENT",
            sql: "KIND IN ('Generated', 'ValuesChanged', 'Canceled')");
    }
}
