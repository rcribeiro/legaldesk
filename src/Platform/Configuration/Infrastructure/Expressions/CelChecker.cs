using Antlr4.Runtime;
using Antlr4.Runtime.Tree;
using Cel.Internal;
using LegalDesk.Platform.Configuration.Contracts.Expressions;

namespace LegalDesk.Platform.Configuration.Infrastructure.Expressions;

/// <summary>
/// Checks a CEL expression before it is saved: syntax, every field path against the schema, and every function name.
/// cel-net has no public type checker, so this walks the parse tree of its ANTLR parser (<c>Cel.Internal.CelParser</c>).
/// That parser is public but not a stable API: the Cel package version is pinned, and CelCheckerTests cover the shapes used here.
/// </summary>
internal static class CelChecker
{
    /// <summary>List macros that bind an element variable: <c>list.exists(x, x.field == 1)</c>.</summary>
    private static readonly HashSet<string> BindingMacros = ["all", "exists", "exists_one", "map", "filter"];

    /// <summary>CEL standard functions and macros allowed in Conditions and Formulas.</summary>
    private static readonly HashSet<string> StandardFunctions =
    [
        "size", "contains", "startsWith", "endsWith", "matches", "has",
        "int", "uint", "double", "string", "bool", "timestamp", "duration", "dyn", "type",
        "getFullYear", "getMonth", "getDate", "getDayOfMonth", "getDayOfWeek", "getDayOfYear", "getHours", "getMinutes", "getSeconds",
        .. BindingMacros,
    ];

    public static IReadOnlyList<ExpressionProblem> Check(string expression, ExpressionSchema schema)
    {
        var problems = new List<ExpressionProblem>();
        var errors = new SyntaxErrors(problems);
        var lexer = new CelLexer(new AntlrInputStream(expression));
        lexer.RemoveErrorListeners();
        lexer.AddErrorListener(errors);
        var parser = new CelParser(new CommonTokenStream(lexer));
        parser.RemoveErrorListeners();
        parser.AddErrorListener(errors);
        var tree = parser.start();
        if (problems.Count > 0)
        {
            return problems;
        }

        var scope = schema.Variables.ToDictionary(v => v.Name, v => (ExpressionField?)v, StringComparer.Ordinal);
        new Walker(problems).Visit(tree, scope);
        return problems.DistinctBy(p => (p.Code, p.Path)).ToList();
    }

    private sealed class Walker(List<ExpressionProblem> problems)
    {
        public void Visit(IParseTree node, IReadOnlyDictionary<string, ExpressionField?> scope)
        {
            switch (node)
            {
                case CelParser.SelectContext or CelParser.IndexContext or CelParser.PrimaryExprContext when IsPath(node):
                    Resolve((ParserRuleContext)node, scope);
                    VisitIndexes(node, scope);
                    return;
                case CelParser.MemberCallContext call:
                    VisitMemberCall(call, scope);
                    return;
                case CelParser.IdentOrGlobalCallContext global when global.op is not null:
                    CheckFunction(global.id.Text);
                    if (global.args is not null)
                    {
                        Visit(global.args, scope);
                    }

                    return;
            }
            for (var i = 0; i < node.ChildCount; i++)
            {
                Visit(node.GetChild(i), scope);
            }
        }

        private void VisitMemberCall(CelParser.MemberCallContext call, IReadOnlyDictionary<string, ExpressionField?> scope)
        {
            var name = call.id.Text;
            CheckFunction(name);
            Visit(call.member(), scope);
            var args = call.args?.expr() ?? [];
            if (BindingMacros.Contains(name) && args.Length >= 2 && AsIdentifier(args[0]) is { } variable)
            {
                // The element variable has the fields of the list's records (unknown if the list is not a known path).
                var list = IsPath(call.member()) ? Resolve(call.member(), scope, report: false) : null;
                var element = list is { Type: ExpressionType.List, Fields: not null } ? ExpressionField.Record(variable, [.. list.Fields]) : null;
                var inner = new Dictionary<string, ExpressionField?>(scope, StringComparer.Ordinal) { [variable] = element };
                foreach (var arg in args.Skip(1))
                {
                    Visit(arg, inner);
                }

                return;
            }
            foreach (var arg in args)
            {
                Visit(arg, scope);
            }
        }

        private void CheckFunction(string name)
        {
            if (!StandardFunctions.Contains(name) && !HostFunctions.Names.Contains(name))
            {
                problems.Add(new("unknown-function", $"Unknown function '{name}'.", name));
            }
        }

        /// <summary>Resolves a field path such as <c>matter.client.name</c> and reports the first unknown segment.</summary>
        private ExpressionField? Resolve(ParserRuleContext node, IReadOnlyDictionary<string, ExpressionField?> scope, bool report = true)
        {
            var segments = new List<string>();
            var root = PathRoot(node, segments);
            if (!scope.TryGetValue(root, out var field))
            {
                if (report)
                {
                    problems.Add(new("unknown-field", $"Unknown field '{root}'.", root));
                }

                return null;
            }
            var path = root;
            foreach (var segment in segments)
            {
                if (field is null)
                {
                    return null; // a macro variable over a list the schema does not describe
                }

                if (segment == "[]")
                {
                    path += "[]";
                    field = field.Type == ExpressionType.List && field.Fields is not null ? ExpressionField.Record(field.Name, [.. field.Fields]) : null;
                    continue;
                }
                path += "." + segment;
                field = field.Fields?.FirstOrDefault(f => f.Name == segment);
                if (field is null)
                {
                    if (report)
                    {
                        problems.Add(new("unknown-field", $"Unknown field '{path}'.", path));
                    }

                    return null;
                }
            }
            return field;
        }

        private void VisitIndexes(IParseTree node, IReadOnlyDictionary<string, ExpressionField?> scope)
        {
            for (var current = node; current is not null;)
            {
                switch (current)
                {
                    case CelParser.IndexContext index:
                        Visit(index.index, scope);
                        current = index.member();
                        break;
                    case CelParser.SelectContext select:
                        current = select.member();
                        break;
                    default:
                        return;
                }
            }
        }

        private static string PathRoot(IParseTree node, List<string> segments)
        {
            switch (node)
            {
                case CelParser.SelectContext select:
                    var root = PathRoot(select.member(), segments);
                    segments.Add(select.id.Text);
                    return root;
                case CelParser.IndexContext index:
                    var r = PathRoot(index.member(), segments);
                    segments.Add("[]");
                    return r;
                case CelParser.PrimaryExprContext primary:
                    return ((CelParser.IdentOrGlobalCallContext)primary.primary()).id.Text;
                default:
                    throw new InvalidOperationException("Not a field path.");
            }
        }

        /// <summary>True for identifier chains: <c>a</c>, <c>a.b.c</c>, <c>a[0].b</c>.</summary>
        private static bool IsPath(IParseTree node) => node switch
        {
            CelParser.SelectContext select => IsPath(select.member()),
            CelParser.IndexContext index => IsPath(index.member()),
            CelParser.PrimaryExprContext primary => primary.primary() is CelParser.IdentOrGlobalCallContext { op: null },
            _ => false,
        };

        private static string? AsIdentifier(CelParser.ExprContext expr) =>
            expr.GetText() is var text && text.All(c => char.IsLetterOrDigit(c) || c == '_') && text.Length > 0 && !char.IsDigit(text[0]) ? text : null;
    }

    private sealed class SyntaxErrors(List<ExpressionProblem> problems) : IAntlrErrorListener<IToken>, IAntlrErrorListener<int>
    {
        public void SyntaxError(TextWriter output, IRecognizer recognizer, IToken offendingSymbol, int line, int charPositionInLine, string msg, RecognitionException e) =>
            Add(charPositionInLine, msg);

        public void SyntaxError(TextWriter output, IRecognizer recognizer, int offendingSymbol, int line, int charPositionInLine, string msg, RecognitionException e) =>
            Add(charPositionInLine, msg);

        // Only the first syntax error: the ones after it are usually consequences of it.
        private void Add(int column, string message)
        {
            if (!problems.Any(p => p.Code == "syntax"))
            {
                problems.Add(new("syntax", $"Syntax error at column {column + 1}: {message}"));
            }
        }
    }
}
