using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Configuration.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class WorkflowTemplates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "source",
                table: "tenant_setting_change",
                type: "character varying(100)",
                maxLength: 100,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "workflow_template_application",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    template_key = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    template_version = table.Column<int>(type: "integer", nullable: false),
                    applied_by = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    items_applied = table.Column<string>(type: "jsonb", nullable: false),
                    items_kept = table.Column<string>(type: "jsonb", nullable: false),
                    template_content = table.Column<string>(type: "jsonb", nullable: false),
                    resulting_state = table.Column<string>(type: "jsonb", nullable: false),
                    configuration_version = table.Column<int>(type: "integer", nullable: false),
                    interview_version = table.Column<int>(type: "integer", nullable: true),
                    interview_answers = table.Column<string>(type: "jsonb", nullable: true),
                    idempotency_key = table.Column<string>(type: "character varying(301)", maxLength: 301, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_workflow_template_application", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "workflow_template_baseline",
                columns: table => new
                {
                    subject = table.Column<string>(type: "character varying(40)", maxLength: 40, nullable: false),
                    item = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    baseline_value = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                    origin = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    application_id = table.Column<Guid>(type: "uuid", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_workflow_template_baseline", x => new { x.subject, x.item });
                    table.CheckConstraint("CK_WORKFLOW_TEMPLATE_BASELINE_ORIGIN", "origin IN ('Template', 'Interview', 'Preload')");
                });

            migrationBuilder.CreateIndex(
                name: "ix_tenant_setting_change_setting_key_version_number",
                table: "tenant_setting_change",
                columns: new[] { "setting_key", "version_number" });

            migrationBuilder.CreateIndex(
                name: "ix_workflow_template_application_applied_at_id",
                table: "workflow_template_application",
                columns: new[] { "applied_at", "id" });

            migrationBuilder.CreateIndex(
                name: "ix_workflow_template_application_idempotency_key",
                table: "workflow_template_application",
                column: "idempotency_key",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "workflow_template_application");

            migrationBuilder.DropTable(
                name: "workflow_template_baseline");

            migrationBuilder.DropIndex(
                name: "ix_tenant_setting_change_setting_key_version_number",
                table: "tenant_setting_change");

            migrationBuilder.DropColumn(
                name: "source",
                table: "tenant_setting_change");
        }
    }
}
