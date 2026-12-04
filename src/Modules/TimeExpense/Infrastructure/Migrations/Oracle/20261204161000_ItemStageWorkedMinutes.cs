using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <summary>
/// The Item Stage carries each entry's Worked Time, which the Pre-bill line keeps for the per-Professional summary
/// (docs/specs/prebill-review-ux-v2.md §3.1). PostgreSQL needs no migration: the unit creates its temporary table with the column.
/// No model change, so no target model.
/// </summary>
[DbContext(typeof(OracleTimeExpenseDbContext))]
[Migration("20261204161000_ItemStageWorkedMinutes")]
public partial class ItemStageWorkedMinutes : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(Platform.Tenancy.Contracts.ItemStage.OracleAddWorkedMinutes);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("ALTER TABLE ITEM_STAGE DROP COLUMN WORKED_MINUTES");
}
