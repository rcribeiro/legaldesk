using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.DataIssues.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class DashboardIndexes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateIndex(
            name: "IX_DATA_ISSUE_STATUS_CODE",
            table: "DATA_ISSUE",
            columns: new[] { "STATUS", "CODE" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_DATA_ISSUE_STATUS_CODE",
            table: "DATA_ISSUE");
    }
}
