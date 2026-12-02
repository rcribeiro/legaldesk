using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Exports.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class ExportLanguage : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "LANGUAGE",
            table: "EXPORT",
            type: "NVARCHAR2(5)",
            maxLength: 5,
            nullable: true);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "LANGUAGE",
            table: "EXPORT");
    }
}
