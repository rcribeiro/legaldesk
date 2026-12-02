using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class NarrativeShortcuts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "NARRATIVE_SHORTCUT",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                ABBREVIATION = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: false),
                ABBREVIATION_KEY = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: false),
                EXPANSION = table.Column<string>(type: "NCLOB", maxLength: 4000, nullable: false),
                ACTIVE = table.Column<bool>(type: "NUMBER(1)", nullable: false),
                ACTIVE_KEY = table.Column<string>(type: "NVARCHAR2(50)", maxLength: 50, nullable: true),
                LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true),
                CREATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                UPDATED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                UPDATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_NARRATIVE_SHORTCUT", x => x.ID);
            });

        migrationBuilder.CreateIndex(
            name: "IX_NARRATIVE_SHORTCUT_ABBREVIATION_KEY_ID",
            table: "NARRATIVE_SHORTCUT",
            columns: new[] { "ABBREVIATION_KEY", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_NARRATIVE_SHORTCUT_ACTIVE_KEY",
            table: "NARRATIVE_SHORTCUT",
            column: "ACTIVE_KEY",
            unique: true,
            filter: "\"ACTIVE_KEY\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_NARRATIVE_SHORTCUT_LEGACY_SOURCE_LEGACY_ID",
            table: "NARRATIVE_SHORTCUT",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "NARRATIVE_SHORTCUT");
    }
}
