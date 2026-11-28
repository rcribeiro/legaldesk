using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LegalDesk.Platform.Tenancy.Contracts;

/// <summary>The few model mappings that differ between PostgreSQL and Oracle (ADR-0026). Use them instead of provider SQL.</summary>
public static class PortableModel
{
    /// <summary>
    /// A JSON document column: <c>jsonb</c> on PostgreSQL; <c>CLOB</c> with an <c>IS JSON</c> check on Oracle (19c and 23ai).
    /// Never query inside it with provider operators; read it in the application.
    /// </summary>
    public static PropertyBuilder<TProperty> JsonColumn<TEntity, TProperty>(
        this EntityTypeBuilder<TEntity> entity, Expression<Func<TEntity, TProperty>> property, DbContext context, string column)
        where TEntity : class
    {
        var builder = entity.Property(property).HasColumnName(Name(context, column));
        if (!context.IsOracle())
        {
            return builder.HasColumnType("jsonb");
        }

        entity.ToTable(t => t.HasCheckConstraint($"CK_{entity.Metadata.GetTableName()}_{column}".ToUpperInvariant(), $"{Name(context, column)} IS JSON"));
        return builder.HasColumnType("CLOB");
    }

    /// <summary>
    /// An explicit column name in the provider's convention: snake_case on PostgreSQL, UPPER_SNAKE_CASE on Oracle. Use it to
    /// avoid words Oracle reserves (NUMBER, COMMENT, SHARE, KEY, VALUE...).
    /// </summary>
    public static PropertyBuilder<T> HasPortableName<T>(this PropertyBuilder<T> property, DbContext context, string column) =>
        property.HasColumnName(Name(context, column));

    /// <summary>
    /// A table name in the provider's convention: snake_case on PostgreSQL, UPPER_SNAKE_CASE on Oracle, so Oracle tables
    /// are ordinary unquoted names (PERSON, not "person") that DBAs and raw SQL can use.
    /// </summary>
    public static string PortableTable(this DbContext context, string table) => Name(context, table);

    private static string Name(DbContext context, string column) => context.IsOracle() ? column.ToUpperInvariant() : column;
}
