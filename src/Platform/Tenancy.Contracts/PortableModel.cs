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
    /// A CHECK constraint that a text column holds one of an enum's names (enums are stored as text). Integrity only, not
    /// business logic (ADR-0003): it stops a bad migration or a manual SQL fix from writing a value the code cannot read.
    /// <paramref name="name"/> overrides the default <c>CK_{TABLE}_{COLUMN}</c> when that would equal another table's constraint
    /// (Oracle's constraint names are unique per schema, PostgreSQL's per table, so both databases keep the same names).
    /// </summary>
    public static void HasAllowedValues<TEnum>(this TableBuilder table, DbContext context, string column, string? name = null)
        where TEnum : struct, Enum =>
        table.HasCheckConstraint(
            name ?? CheckName(table.Metadata.GetTableName()!, column),
            $"{Name(context, column)} IN ({string.Join(", ", Enum.GetNames<TEnum>().Select(n => $"'{n}'"))})");

    /// <summary>A CHECK constraint that a numeric column stays within a range (integrity only, ADR-0003).</summary>
    public static void HasRange(this TableBuilder table, DbContext context, string column, decimal min, decimal max) =>
        table.HasCheckConstraint(
            CheckName(table.Metadata.GetTableName()!, column),
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Name(context, column)} BETWEEN {min} AND {max}"));

    /// <summary>Same as <see cref="HasAllowedValues{TEnum}(TableBuilder, DbContext, string)"/>, for owned tables.</summary>
    public static void HasAllowedValues<TEnum, TOwner, TOwned>(this OwnedNavigationTableBuilder<TOwner, TOwned> table, DbContext context, string column)
        where TEnum : struct, Enum where TOwner : class where TOwned : class =>
        table.HasCheckConstraint(
            CheckName(table.Metadata.GetTableName()!, column),
            $"{Name(context, column)} IN ({string.Join(", ", Enum.GetNames<TEnum>().Select(n => $"'{n}'"))})");

    /// <summary>Same as <see cref="HasRange(TableBuilder, DbContext, string, decimal, decimal)"/>, for owned tables.</summary>
    public static void HasRange<TOwner, TOwned>(this OwnedNavigationTableBuilder<TOwner, TOwned> table, DbContext context, string column, decimal min, decimal max)
        where TOwner : class where TOwned : class =>
        table.HasCheckConstraint(
            CheckName(table.Metadata.GetTableName()!, column),
            string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{Name(context, column)} BETWEEN {min} AND {max}"));

    private static string CheckName(string table, string column) => $"CK_{table}_{column}".ToUpperInvariant();

    /// <summary>
    /// A table name in the provider's convention: snake_case on PostgreSQL, UPPER_SNAKE_CASE on Oracle, so Oracle tables
    /// are ordinary unquoted names (PERSON, not "person") that DBAs and raw SQL can use.
    /// </summary>
    public static string PortableTable(this DbContext context, string table) => Name(context, table);

    private static string Name(DbContext context, string column) => context.IsOracle() ? column.ToUpperInvariant() : column;
}
