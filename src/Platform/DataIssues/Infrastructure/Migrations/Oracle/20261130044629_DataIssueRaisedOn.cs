using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.DataIssues.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class DataIssueRaisedOn : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "RAISED_ON",
            table: "DATA_ISSUE",
            type: "NVARCHAR2(10)",
            nullable: false,
            defaultValue: "");

        // Existing issues: the Tenant's day of raised_at (Brasília, the business-day calendar's time zone), as EF writes a DateOnly.
        migrationBuilder.Sql("UPDATE DATA_ISSUE SET RAISED_ON = TO_CHAR(RAISED_AT AT TIME ZONE 'America/Sao_Paulo', 'YYYY-MM-DD')");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "RAISED_ON",
            table: "DATA_ISSUE");
    }
}
