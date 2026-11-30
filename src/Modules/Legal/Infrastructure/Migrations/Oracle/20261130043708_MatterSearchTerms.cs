using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class MatterSearchTerms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "CLIENT_SEARCH_TERM",
                columns: table => new
                {
                    CLIENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    TERM = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CLIENT_SEARCH_TERM", x => new { x.CLIENT_ID, x.TERM });
                    table.ForeignKey(
                        name: "FK_CLIENT_SEARCH_TERM_CLIENT_CLIENT_ID",
                        column: x => x.CLIENT_ID,
                        principalTable: "CLIENT",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "MATTER_SEARCH_TERM",
                columns: table => new
                {
                    MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    TERM = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false),
                    CLIENT_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    SOURCE = table.Column<string>(type: "NVARCHAR2(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MATTER_SEARCH_TERM", x => new { x.MATTER_ID, x.TERM });
                    table.CheckConstraint("CK_MATTER_SEARCH_TERM_SOURCE", "SOURCE IN ('title', 'code')");
                    table.ForeignKey(
                        name: "FK_MATTER_SEARCH_TERM_CLIENT_CLIENT_ID",
                        column: x => x.CLIENT_ID,
                        principalTable: "CLIENT",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_MATTER_SEARCH_TERM_MATTER_MATTER_ID",
                        column: x => x.MATTER_ID,
                        principalTable: "MATTER",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CLIENT_SEARCH_TERM_TERM_CLIENT_ID",
                table: "CLIENT_SEARCH_TERM",
                columns: new[] { "TERM", "CLIENT_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_MATTER_SEARCH_TERM_CLIENT_ID_TERM_MATTER_ID",
                table: "MATTER_SEARCH_TERM",
                columns: new[] { "CLIENT_ID", "TERM", "MATTER_ID" });

            migrationBuilder.CreateIndex(
                name: "IX_MATTER_SEARCH_TERM_TERM_CLIENT_ID_MATTER_ID",
                table: "MATTER_SEARCH_TERM",
                columns: new[] { "TERM", "CLIENT_ID", "MATTER_ID" });

            // The terms of the Matters and Clients already here (set-based); the application keeps them from now on.
            foreach (var sql in LegalDesk.Modules.Legal.Infrastructure.SearchTermsBackfill.Sql(oracle: true))
            {
                migrationBuilder.Sql(sql);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CLIENT_SEARCH_TERM");

            migrationBuilder.DropTable(
                name: "MATTER_SEARCH_TERM");
        }
    }
}
