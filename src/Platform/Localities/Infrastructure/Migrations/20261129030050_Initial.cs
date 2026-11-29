using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Localities.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "country",
                columns: table => new
                {
                    iso_code = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_country", x => x.iso_code);
                });

            migrationBuilder.CreateTable(
                name: "state",
                columns: table => new
                {
                    uf = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    ibge_code = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    name = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_state", x => x.uf);
                });

            migrationBuilder.CreateTable(
                name: "municipality",
                columns: table => new
                {
                    ibge_code = table.Column<string>(type: "character varying(7)", maxLength: 7, nullable: false),
                    name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    search_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    uf = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: false),
                    active = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_municipality", x => x.ibge_code);
                    table.ForeignKey(
                        name: "fk_municipality_state_uf",
                        column: x => x.uf,
                        principalTable: "state",
                        principalColumn: "uf",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_municipality_search_name",
                table: "municipality",
                column: "search_name");

            migrationBuilder.CreateIndex(
                name: "ix_municipality_uf_search_name",
                table: "municipality",
                columns: new[] { "uf", "search_name" });

            migrationBuilder.CreateIndex(
                name: "ix_state_ibge_code",
                table: "state",
                column: "ibge_code",
                unique: true);

            // The IBGE release of 2026-11-28: countries, states and Municipalities (Data/README.md, ADR-0032).
            LocalitiesRelease.Load(migrationBuilder, "2026-11-28");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Other modules' foreign keys reference these tables (Legal's fk_person_address_municipality, ADR-0031), so roll
            // back in reverse registration order: those modules' migrations first, then this one.
            migrationBuilder.DropTable(
                name: "country");

            migrationBuilder.DropTable(
                name: "municipality");

            migrationBuilder.DropTable(
                name: "state");
        }
    }
}
