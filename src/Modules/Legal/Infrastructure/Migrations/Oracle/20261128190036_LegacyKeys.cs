using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class LegacyKeys : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "LEGACY_ID",
            table: "PERSON_ADDRESS",
            type: "NVARCHAR2(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LEGACY_ID",
            table: "PERSON",
            type: "NVARCHAR2(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LEGACY_SOURCE",
            table: "PERSON",
            type: "NVARCHAR2(60)",
            maxLength: 60,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LEGACY_ID",
            table: "MATTER",
            type: "NVARCHAR2(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LEGACY_SOURCE",
            table: "MATTER",
            type: "NVARCHAR2(60)",
            maxLength: 60,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LEGACY_ID",
            table: "CLIENT",
            type: "NVARCHAR2(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.AddColumn<string>(
            name: "LEGACY_SOURCE",
            table: "CLIENT",
            type: "NVARCHAR2(60)",
            maxLength: 60,
            nullable: true);

        migrationBuilder.CreateIndex(
            name: "IX_PERSON_LEGACY_SOURCE_LEGACY_ID",
            table: "PERSON",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_MATTER_LEGACY_SOURCE_LEGACY_ID",
            table: "MATTER",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

        migrationBuilder.CreateIndex(
            name: "IX_CLIENT_LEGACY_SOURCE_LEGACY_ID",
            table: "CLIENT",
            columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
            unique: true,
            filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_PERSON_LEGACY_SOURCE_LEGACY_ID",
            table: "PERSON");

        migrationBuilder.DropIndex(
            name: "IX_MATTER_LEGACY_SOURCE_LEGACY_ID",
            table: "MATTER");

        migrationBuilder.DropIndex(
            name: "IX_CLIENT_LEGACY_SOURCE_LEGACY_ID",
            table: "CLIENT");

        migrationBuilder.DropColumn(
            name: "LEGACY_ID",
            table: "PERSON_ADDRESS");

        migrationBuilder.DropColumn(
            name: "LEGACY_ID",
            table: "PERSON");

        migrationBuilder.DropColumn(
            name: "LEGACY_SOURCE",
            table: "PERSON");

        migrationBuilder.DropColumn(
            name: "LEGACY_ID",
            table: "MATTER");

        migrationBuilder.DropColumn(
            name: "LEGACY_SOURCE",
            table: "MATTER");

        migrationBuilder.DropColumn(
            name: "LEGACY_ID",
            table: "CLIENT");

        migrationBuilder.DropColumn(
            name: "LEGACY_SOURCE",
            table: "CLIENT");
    }
}
