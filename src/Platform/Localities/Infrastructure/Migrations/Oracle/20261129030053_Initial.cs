using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Localities.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class Initial : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "COUNTRY",
            columns: table => new
            {
                ISO_CODE = table.Column<string>(type: "NVARCHAR2(2)", maxLength: 2, nullable: false),
                NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_COUNTRY", x => x.ISO_CODE);
            });

        migrationBuilder.CreateTable(
            name: "STATE",
            columns: table => new
            {
                UF = table.Column<string>(type: "NVARCHAR2(2)", maxLength: 2, nullable: false),
                IBGE_CODE = table.Column<string>(type: "NVARCHAR2(2)", maxLength: 2, nullable: false),
                NAME = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_STATE", x => x.UF);
            });

        migrationBuilder.CreateTable(
            name: "MUNICIPALITY",
            columns: table => new
            {
                IBGE_CODE = table.Column<string>(type: "NVARCHAR2(7)", maxLength: 7, nullable: false),
                NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                SEARCH_NAME = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                UF = table.Column<string>(type: "NVARCHAR2(2)", maxLength: 2, nullable: false),
                ACTIVE = table.Column<bool>(type: "NUMBER(1)", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_MUNICIPALITY", x => x.IBGE_CODE);
                table.ForeignKey(
                    name: "FK_MUNICIPALITY_STATE_UF",
                    column: x => x.UF,
                    principalTable: "STATE",
                    principalColumn: "UF",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "IX_MUNICIPALITY_SEARCH_NAME",
            table: "MUNICIPALITY",
            column: "SEARCH_NAME");

        migrationBuilder.CreateIndex(
            name: "IX_MUNICIPALITY_UF_SEARCH_NAME",
            table: "MUNICIPALITY",
            columns: new[] { "UF", "SEARCH_NAME" });

        migrationBuilder.CreateIndex(
            name: "IX_STATE_IBGE_CODE",
            table: "STATE",
            column: "IBGE_CODE",
            unique: true);

        // The IBGE release of 2026-11-28: countries, states and Municipalities (Data/README.md, ADR-0032).
        LocalitiesRelease.Load(migrationBuilder, "2026-11-28");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Other modules' foreign keys reference these tables (Legal's FK_PERSON_ADDRESS_MUNICIPALITY, ADR-0031), so roll
        // back in reverse registration order: those modules' migrations first, then this one.
        migrationBuilder.DropTable(
            name: "COUNTRY");

        migrationBuilder.DropTable(
            name: "MUNICIPALITY");

        migrationBuilder.DropTable(
            name: "STATE");
    }
}
