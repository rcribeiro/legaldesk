using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace LegalDesk.Modules.TimeExpense.Infrastructure.Migrations.Oracle;

/// <summary>
/// The Item Stage on Oracle (ADR-0057 §7, docs/specs/prebill-review.md §4): a global temporary table, rows private to the transaction
/// and gone at commit, created once per Tenant schema. PostgreSQL needs no migration: the unit creates a temporary table in its
/// transaction (<c>ItemStage.BeginAsync</c>). No model change (the stage is not an entity), so no target model.
/// </summary>
[DbContext(typeof(OracleTimeExpenseDbContext))]
[Migration("20261203010000_ItemStageTable")]
public partial class ItemStageTable : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql(Platform.Tenancy.Contracts.ItemStage.OracleDdl);

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("DROP TABLE ITEM_STAGE");
}
