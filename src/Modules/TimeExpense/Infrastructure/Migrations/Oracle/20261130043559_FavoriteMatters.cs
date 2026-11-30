using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle
{
    /// <inheritdoc />
    public partial class FavoriteMatters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "FAVORITE_MATTER",
                columns: table => new
                {
                    PROFESSIONAL_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    MATTER_ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                    CREATED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                    LEGACY_SOURCE = table.Column<string>(type: "NVARCHAR2(60)", maxLength: 60, nullable: true),
                    LEGACY_ID = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_FAVORITE_MATTER", x => new { x.PROFESSIONAL_ID, x.MATTER_ID });
                    table.ForeignKey(
                        name: "FK_FAVORITE_MATTER_PROFESSIONAL_PROFESSIONAL_ID",
                        column: x => x.PROFESSIONAL_ID,
                        principalTable: "PROFESSIONAL",
                        principalColumn: "ID",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_FAVORITE_MATTER_LEGACY_SOURCE_LEGACY_ID",
                table: "FAVORITE_MATTER",
                columns: new[] { "LEGACY_SOURCE", "LEGACY_ID" },
                unique: true,
                filter: "\"LEGACY_SOURCE\" IS NOT NULL AND \"LEGACY_ID\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_FAVORITE_MATTER_MATTER_ID",
                table: "FAVORITE_MATTER",
                column: "MATTER_ID");

            // Legal's matter, registered earlier (ADR-0031).
            migrationBuilder.Sql("ALTER TABLE FAVORITE_MATTER ADD CONSTRAINT FK_FAVORITE_MATTER_MATTER FOREIGN KEY (MATTER_ID) REFERENCES MATTER (ID)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE FAVORITE_MATTER DROP CONSTRAINT FK_FAVORITE_MATTER_MATTER");
            migrationBuilder.DropTable(
                name: "FAVORITE_MATTER");
        }
    }
}
