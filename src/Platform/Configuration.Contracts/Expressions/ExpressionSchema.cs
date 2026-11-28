namespace LegalDesk.Platform.Configuration.Contracts.Expressions;

/// <summary>The kind of value a field holds, as seen by a Condition or Formula.</summary>
public enum ExpressionType
{
    /// <summary>A string.</summary>
    Text,
    /// <summary>A number (CEL double).</summary>
    Number,
    /// <summary>An amount of money (CEL double; a Formula returning money must end in roundHalfUp or roundAbnt).</summary>
    Money,
    /// <summary>A date, as an ISO <c>yyyy-MM-dd</c> string.</summary>
    Date,
    /// <summary>A date and time, as an RFC 3339 string.</summary>
    DateTime,
    /// <summary>true or false.</summary>
    Boolean,
    /// <summary>A record with named fields.</summary>
    Record,
    /// <summary>A list of values or records.</summary>
    List,
}

/// <summary>A field a Condition or Formula may read. Records and lists of records describe their own fields.</summary>
public sealed record ExpressionField(string Name, ExpressionType Type, IReadOnlyList<ExpressionField>? Fields = null)
{
    /// <summary>A record, such as <c>matter</c> or <c>user</c>.</summary>
    public static ExpressionField Record(string name, params ExpressionField[] fields) => new(name, ExpressionType.Record, fields);

    /// <summary>A list of records, such as a Matter's parties.</summary>
    public static ExpressionField ListOf(string name, params ExpressionField[] fields) => new(name, ExpressionType.List, fields);
}

/// <summary>The variables available to a Condition or Formula, for example <c>matter</c>, <c>user</c> and <c>today</c>.</summary>
public sealed record ExpressionSchema(IReadOnlyList<ExpressionField> Variables)
{
    public ExpressionSchema(params ExpressionField[] variables) : this((IReadOnlyList<ExpressionField>)variables) { }
}
