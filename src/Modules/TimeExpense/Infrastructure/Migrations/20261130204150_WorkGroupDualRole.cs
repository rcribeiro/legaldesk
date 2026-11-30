using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations;

/// <summary>
/// Leader and Member at once (ADR-0043 amendment): one current membership per Professional, group and role, instead of per
/// Professional and group (a partial unique index, written as SQL as in the WorkGroups migration).
/// </summary>
public partial class WorkGroupDualRole : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX IF EXISTS ux_work_group_member_current");
        migrationBuilder.Sql("CREATE UNIQUE INDEX ux_work_group_member_current ON work_group_member (work_group_id, professional_id, role) WHERE left_on IS NULL");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP INDEX IF EXISTS ux_work_group_member_current");
        migrationBuilder.Sql("CREATE UNIQUE INDEX ux_work_group_member_current ON work_group_member (work_group_id, professional_id) WHERE left_on IS NULL");
    }
}
