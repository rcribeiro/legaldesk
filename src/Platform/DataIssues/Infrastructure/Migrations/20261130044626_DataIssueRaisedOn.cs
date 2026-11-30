using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.DataIssues.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class DataIssueRaisedOn : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "raised_on",
                table: "data_issue",
                type: "date",
                nullable: false,
                defaultValue: new DateOnly(1, 1, 1));

            // Existing issues: the Tenant's day of raised_at (Brasília, the business-day calendar's time zone).
            migrationBuilder.Sql("UPDATE data_issue SET raised_on = (raised_at AT TIME ZONE 'America/Sao_Paulo')::date");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "raised_on",
                table: "data_issue");
        }
    }
}
