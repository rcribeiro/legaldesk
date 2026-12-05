using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Identity.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class AccessChangeSource : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "SOURCE",
            table: "ACCESS_CHANGE",
            type: "NVARCHAR2(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_ACCESS_CHANGE_PROFILE_ID_OCCURRED_AT",
            table: "ACCESS_CHANGE",
            columns: new[] { "PROFILE_ID", "OCCURRED_AT" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_ACCESS_CHANGE_PROFILE_ID_OCCURRED_AT",
            table: "ACCESS_CHANGE");

        migrationBuilder.DropColumn(
            name: "SOURCE",
            table: "ACCESS_CHANGE");
    }
}
