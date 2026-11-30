using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.Legal.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class MatterSearchTerms : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<string>(
                name: "tax_id",
                table: "person",
                type: "character varying(14)",
                maxLength: 14,
                nullable: true,
                collation: "C",
                oldClrType: typeof(string),
                oldType: "character varying(14)",
                oldMaxLength: 14,
                oldNullable: true);

            migrationBuilder.AddColumn<string>(
                name: "number_sort",
                table: "matter",
                type: "character varying(50)",
                maxLength: 50,
                nullable: true,
                collation: "C");

            // The sortable number of the Matters already here (set-based); the application writes it from now on.
            migrationBuilder.Sql("UPDATE matter SET number_sort = CASE WHEN matter_number ~ '^[0-9]{1,20}$' THEN lpad(matter_number, 20, '0') ELSE upper(matter_number) END");
            migrationBuilder.Sql("ALTER TABLE matter ALTER COLUMN number_sort SET NOT NULL");

            migrationBuilder.CreateTable(
                name: "client_search_term",
                columns: table => new
                {
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    term = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false, collation: "C")
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_client_search_term", x => new { x.client_id, x.term });
                    table.ForeignKey(
                        name: "fk_client_search_term_client_client_id",
                        column: x => x.client_id,
                        principalTable: "client",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "matter_search_term",
                columns: table => new
                {
                    matter_id = table.Column<Guid>(type: "uuid", nullable: false),
                    term = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false, collation: "C"),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source = table.Column<string>(type: "character varying(10)", maxLength: 10, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_matter_search_term", x => new { x.matter_id, x.term });
                    table.CheckConstraint("CK_MATTER_SEARCH_TERM_SOURCE", "source IN ('title', 'code')");
                    table.ForeignKey(
                        name: "fk_matter_search_term_client_client_id",
                        column: x => x.client_id,
                        principalTable: "client",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "fk_matter_search_term_matter_matter_id",
                        column: x => x.matter_id,
                        principalTable: "matter",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_matter_client_id_number_sort",
                table: "matter",
                columns: new[] { "client_id", "number_sort" });

            migrationBuilder.CreateIndex(
                name: "ix_client_search_term_term_client_id",
                table: "client_search_term",
                columns: new[] { "term", "client_id" });

            migrationBuilder.CreateIndex(
                name: "ix_matter_search_term_client_id_term_matter_id",
                table: "matter_search_term",
                columns: new[] { "client_id", "term", "matter_id" });

            migrationBuilder.CreateIndex(
                name: "ix_matter_search_term_term_client_id_matter_id",
                table: "matter_search_term",
                columns: new[] { "term", "client_id", "matter_id" });
        
            // The terms of the Matters and Clients already here (set-based); the application keeps them from now on.
            foreach (var sql in LegalDesk.Modules.Legal.Infrastructure.SearchTermsBackfill.Sql(oracle: false))
            {
                migrationBuilder.Sql(sql);
            }
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "client_search_term");

            migrationBuilder.DropTable(
                name: "matter_search_term");

            migrationBuilder.DropIndex(
                name: "ix_matter_client_id_number_sort",
                table: "matter");

            migrationBuilder.DropColumn(
                name: "number_sort",
                table: "matter");

            migrationBuilder.AlterColumn<string>(
                name: "tax_id",
                table: "person",
                type: "character varying(14)",
                maxLength: 14,
                nullable: true,
                oldClrType: typeof(string),
                oldType: "character varying(14)",
                oldMaxLength: 14,
                oldNullable: true,
                oldCollation: "C");
        }
    }
}
