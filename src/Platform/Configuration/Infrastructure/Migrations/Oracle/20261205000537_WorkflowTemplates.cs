using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Platform.Configuration.Infrastructure.Migrations.Oracle;

/// <inheritdoc />
public partial class WorkflowTemplates : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "SOURCE",
            table: "TENANT_SETTING_CHANGE",
            type: "NVARCHAR2(100)",
            maxLength: 100,
            nullable: true);

        migrationBuilder.CreateTable(
            name: "WORKFLOW_TEMPLATE_APPLICATION",
            columns: table => new
            {
                ID = table.Column<Guid>(type: "RAW(16)", nullable: false),
                TEMPLATE_KEY = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false),
                TEMPLATE_VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                APPLIED_BY = table.Column<string>(type: "NVARCHAR2(200)", maxLength: 200, nullable: false),
                APPLIED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                ITEMS_APPLIED = table.Column<string>(type: "CLOB", nullable: false),
                ITEMS_KEPT = table.Column<string>(type: "CLOB", nullable: false),
                TEMPLATE_CONTENT = table.Column<string>(type: "CLOB", nullable: false),
                RESULTING_STATE = table.Column<string>(type: "CLOB", nullable: false),
                CONFIGURATION_VERSION = table.Column<int>(type: "NUMBER(10)", nullable: false),
                INTERVIEW_VERSION = table.Column<int>(type: "NUMBER(10)", nullable: true),
                INTERVIEW_ANSWERS = table.Column<string>(type: "CLOB", nullable: true),
                IDEMPOTENCY_KEY = table.Column<string>(type: "NVARCHAR2(301)", maxLength: 301, nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WORKFLOW_TEMPLATE_APPLICATION", x => x.ID);
                table.CheckConstraint("CK_WORKFLOW_TEMPLATE_APPLICATION_INTERVIEW_ANSWERS", "INTERVIEW_ANSWERS IS JSON");
                table.CheckConstraint("CK_WORKFLOW_TEMPLATE_APPLICATION_ITEMS_APPLIED", "ITEMS_APPLIED IS JSON");
                table.CheckConstraint("CK_WORKFLOW_TEMPLATE_APPLICATION_ITEMS_KEPT", "ITEMS_KEPT IS JSON");
                table.CheckConstraint("CK_WORKFLOW_TEMPLATE_APPLICATION_RESULTING_STATE", "RESULTING_STATE IS JSON");
                table.CheckConstraint("CK_WORKFLOW_TEMPLATE_APPLICATION_TEMPLATE_CONTENT", "TEMPLATE_CONTENT IS JSON");
            });

        migrationBuilder.CreateTable(
            name: "WORKFLOW_TEMPLATE_BASELINE",
            columns: table => new
            {
                SUBJECT = table.Column<string>(type: "NVARCHAR2(40)", maxLength: 40, nullable: false),
                ITEM = table.Column<string>(type: "NVARCHAR2(100)", maxLength: 100, nullable: false),
                BASELINE_VALUE = table.Column<string>(type: "NVARCHAR2(2000)", maxLength: 2000, nullable: false),
                ORIGIN = table.Column<string>(type: "NVARCHAR2(20)", maxLength: 20, nullable: false),
                RECORDED_AT = table.Column<DateTimeOffset>(type: "TIMESTAMP(7) WITH TIME ZONE", nullable: false),
                APPLICATION_ID = table.Column<Guid>(type: "RAW(16)", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_WORKFLOW_TEMPLATE_BASELINE", x => new { x.SUBJECT, x.ITEM });
                table.CheckConstraint("CK_WORKFLOW_TEMPLATE_BASELINE_ORIGIN", "ORIGIN IN ('Template', 'Interview', 'Preload')");
            });

        migrationBuilder.CreateIndex(
            name: "IX_TENANT_SETTING_CHANGE_SETTING_KEY_VERSION_NUMBER",
            table: "TENANT_SETTING_CHANGE",
            columns: new[] { "SETTING_KEY", "VERSION_NUMBER" });

        migrationBuilder.CreateIndex(
            name: "IX_WORKFLOW_TEMPLATE_APPLICATION_APPLIED_AT_ID",
            table: "WORKFLOW_TEMPLATE_APPLICATION",
            columns: new[] { "APPLIED_AT", "ID" });

        migrationBuilder.CreateIndex(
            name: "IX_WORKFLOW_TEMPLATE_APPLICATION_IDEMPOTENCY_KEY",
            table: "WORKFLOW_TEMPLATE_APPLICATION",
            column: "IDEMPOTENCY_KEY",
            unique: true,
            filter: "\"IDEMPOTENCY_KEY\" IS NOT NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "WORKFLOW_TEMPLATE_APPLICATION");

        migrationBuilder.DropTable(
            name: "WORKFLOW_TEMPLATE_BASELINE");

        migrationBuilder.DropIndex(
            name: "IX_TENANT_SETTING_CHANGE_SETTING_KEY_VERSION_NUMBER",
            table: "TENANT_SETTING_CHANGE");

        migrationBuilder.DropColumn(
            name: "SOURCE",
            table: "TENANT_SETTING_CHANGE");
    }
}
