using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <summary>
/// Leader and Member at once (ADR-0043 amendment): one current membership per Professional, group and role, instead of per
/// Professional and group (a function-based unique index, as in the WorkGroups migration).
/// </summary>
public partial class WorkGroupDualRole : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX UX_WORK_GROUP_MEMBER_CURRENT");
        migrationBuilder.Sql("CREATE UNIQUE INDEX UX_WORK_GROUP_MEMBER_CURRENT ON WORK_GROUP_MEMBER (CASE WHEN LEFT_ON IS NULL THEN WORK_GROUP_ID END, CASE WHEN LEFT_ON IS NULL THEN PROFESSIONAL_ID END, CASE WHEN LEFT_ON IS NULL THEN ROLE END)");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX UX_WORK_GROUP_MEMBER_CURRENT");
        migrationBuilder.Sql("CREATE UNIQUE INDEX UX_WORK_GROUP_MEMBER_CURRENT ON WORK_GROUP_MEMBER (CASE WHEN LEFT_ON IS NULL THEN WORK_GROUP_ID END, CASE WHEN LEFT_ON IS NULL THEN PROFESSIONAL_ID END)");
    }
}
