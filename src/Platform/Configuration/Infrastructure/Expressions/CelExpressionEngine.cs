using System.Collections;
using System.Collections.Concurrent;
using Cel;
using LegalDesk.Platform.Configuration.Contracts.Expressions;

namespace LegalDesk.Platform.Configuration.Infrastructure.Expressions;

/// <summary>Server-side CEL engine (cel-net, ADR-0023). Thread-safe; register as a singleton.</summary>
internal sealed class CelExpressionEngine : IExpressionEngine
{
    private const int MaxCachedPrograms = 10_000;

    private readonly CelEnvironment _cel = CreateEnvironment();
    private readonly ConcurrentDictionary<string, CelProgramDelegate> _programs = new(StringComparer.Ordinal);

    public IReadOnlyList<ExpressionProblem> Check(string expression, ExpressionSchema schema) =>
        CelChecker.Check(expression, schema);

    public object? Evaluate(string expression, IReadOnlyDictionary<string, object?> variables)
    {
        var program = Compile(expression);
        var values = variables.ToDictionary(v => v.Key, v => ExpressionValues.From(v.Value));
        try
        {
            return program.Invoke(values);
        }
        catch (Exception e) when (e is CelException or ArgumentException or InvalidCastException or FormatException or IndexOutOfRangeException)
        {
            throw new ExpressionException($"{expression}: {FirstLine(e.Message)}", e);
        }
    }

    private CelProgramDelegate Compile(string expression)
    {
        if (_programs.TryGetValue(expression, out var program))
        {
            return program;
        }

        try
        {
            program = _cel.Compile(expression);
        }
        catch (CelException e)
        {
            throw new ExpressionException($"{expression}: {FirstLine(e.Message)}", e);
        }
        if (_programs.Count >= MaxCachedPrograms)
        {
            _programs.Clear();
        }

        return _programs.GetOrAdd(expression, program);
    }

    private static CelEnvironment CreateEnvironment()
    {
        var cel = new CelEnvironment([], null);
        cel.RegisterFunction("roundHalfUp", [typeof(double), typeof(long)], a => HostFunctions.RoundHalfUp((double)a[0]!, (long)a[1]!));
        cel.RegisterFunction("roundAbnt", [typeof(double), typeof(long)], a => HostFunctions.RoundAbnt((double)a[0]!, (long)a[1]!));
        cel.RegisterFunction("addBusinessDays", [typeof(string), typeof(long), typeof(object)], a => HostFunctions.AddBusinessDays((string)a[0]!, (long)a[1]!, (IEnumerable)a[2]!));
        cel.RegisterFunction("monthsBetween", [typeof(string), typeof(string)], a => HostFunctions.MonthsBetween((string)a[0]!, (string)a[1]!));
        cel.RegisterFunction("daysBetween", [typeof(string), typeof(string)], a => HostFunctions.DaysBetween((string)a[0]!, (string)a[1]!));
        cel.RegisterFunction("substring", [typeof(string), typeof(long), typeof(long)], a => HostFunctions.Substring((string)a[0]!, (long)a[1]!, (long)a[2]!));
        cel.RegisterFunction("lowerAscii", [typeof(string)], a => HostFunctions.LowerAscii((string)a[0]!));
        cel.RegisterFunction("upperAscii", [typeof(string)], a => HostFunctions.UpperAscii((string)a[0]!));
        return cel;
    }

    private static string FirstLine(string message) => message.Split('\n')[0].Trim();
}
