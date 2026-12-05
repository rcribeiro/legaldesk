using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Billing.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class IssueRunFence : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<int>(
            name: "ATTEMPTS",
            table: "ISSUE_REQUEST_UNIT",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 0);

        migrationBuilder.AddColumn<DateTimeOffset>(
            name: "REDATED_AT",
            table: "ISSUANCE",
            type: "TIMESTAMP(7) WITH TIME ZONE",
            nullable: true);

        migrationBuilder.AddColumn<int>(
            name: "RUN_ATTEMPT",
            table: "ISSUANCE",
            type: "NUMBER(10)",
            nullable: false,
            defaultValue: 0);
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "ATTEMPTS",
            table: "ISSUE_REQUEST_UNIT");

        migrationBuilder.DropColumn(
            name: "REDATED_AT",
            table: "ISSUANCE");

        migrationBuilder.DropColumn(
            name: "RUN_ATTEMPT",
            table: "ISSUANCE");
    }
}
