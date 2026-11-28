using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.DataIssues.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "data_issue",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    entity = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    record_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(60)", maxLength: 60, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    origin = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    legacy_id = table.Column<string>(type: "character varying(400)", maxLength: 400, nullable: true),
                    legacy_value = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    raised_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    closed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    closed_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    note = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_data_issue", x => x.id);
                    table.CheckConstraint("CK_DATA_ISSUE_STATUS", "status IN ('Open', 'Resolved', 'Accepted')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_data_issue_entity_record_id_code",
                table: "data_issue",
                columns: new[] { "entity", "record_id", "code" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_data_issue_status_entity_code",
                table: "data_issue",
                columns: new[] { "status", "entity", "code" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "data_issue");
        }
    }
}
