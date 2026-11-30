using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class FavoriteMatters : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "favorite_matter",
                columns: table => new
                {
                    professional_id = table.Column<Guid>(type: "uuid", nullable: false),
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    legacy_source = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: true),
                    legacy_id = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_favorite_matter", x => new { x.professional_id, x.matter_id });
                    table.ForeignKey(
                        name: "fk_favorite_matter_professional_professional_id",
                        column: x => x.professional_id,
                        principalTable: "professional",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "ix_favorite_matter_legacy_source_legacy_id",
                table: "favorite_matter",
                columns: new[] { "legacy_source", "legacy_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_favorite_matter_matter_id",
                table: "favorite_matter",
                column: "matter_id");
        
            // Legal's matter, registered earlier (ADR-0031).
            migrationBuilder.Sql("ALTER TABLE favorite_matter ADD CONSTRAINT fk_favorite_matter_matter FOREIGN KEY (matter_id) REFERENCES matter (id) ON DELETE RESTRICT");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("ALTER TABLE favorite_matter DROP CONSTRAINT fk_favorite_matter_matter");
            migrationBuilder.DropTable(
                name: "favorite_matter");
        }
    }
}
