using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using Oracle.EntityFrameworkCore.Infrastructure.Internal;
using Oracle.EntityFrameworkCore.Migrations;

namespace LegalDesk.Platform.Tenancy.Contracts;

/// <summary>
/// Works around Oracle.EntityFrameworkCore 10.23.26400 wrapping CREATE TABLE in <c>EXECUTE IMMEDIATE '...'</c> without
/// doubling the quotes of a CHECK constraint's text literals (e.g. <c>STATUS IN ('Open', 'Closed')</c> → PLS-00103).
/// A new table's check constraints are created right after it with ALTER TABLE, which the provider writes correctly.
/// </summary>
#pragma warning disable EF1001 // the provider's options type is internal API; pinned with the provider version
internal sealed class OracleCheckConstraintsSqlGenerator(MigrationsSqlGeneratorDependencies dependencies, IOracleOptions options)
    : OracleMigrationsSqlGenerator(dependencies, options)
#pragma warning restore EF1001
{
    protected override void Generate(CreateTableOperation operation, IModel? model, MigrationCommandListBuilder builder, bool terminate = true)
    {
        var checks = operation.CheckConstraints.ToList();
        operation.CheckConstraints.Clear();
        base.Generate(operation, model, builder, terminate);
        foreach (var check in checks)
        {
            check.Schema ??= operation.Schema;
            check.Table = operation.Name;
            Generate(check, model, builder);
        }
    }
}
