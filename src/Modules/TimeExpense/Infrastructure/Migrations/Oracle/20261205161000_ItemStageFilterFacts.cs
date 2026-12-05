using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <summary>
/// The Item Stage carries each entry's Activity Type and Productive Time, which the Pre-bill line keeps as a read-only mirror for the
/// entries' filter (docs/specs/prebill-review-ux-v2.md §11, step 8b2a). PostgreSQL needs no migration: the unit creates its temporary
/// table with the columns. No model change, so no target model.
/// </summary>
[DbContext(typeof(OracleTimeExpenseDbContext))]
[Migration("20261205161000_ItemStageFilterFacts")]
public partial class ItemStageFilterFacts : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(Platform.Tenancy.Contracts.ItemStage.OracleAddFilterFacts);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("ALTER TABLE ITEM_STAGE DROP (ACTIVITY_TYPE_ID, PRODUCTIVE_MINUTES)");
}
