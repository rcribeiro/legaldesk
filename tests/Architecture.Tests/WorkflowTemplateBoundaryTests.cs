namespace LegalDesk.Architecture.Tests;

/// <summary>
/// No code branches on the Workflow Template a Tenant applied (ADR-0059 §1; docs/specs/workflow-templates.md §4): only the Workflow
/// Templates Feature (<c>src/Platform/Configuration/WorkflowTemplates</c>) names its tables, its service or the applied template's key.
/// Every behaviour comes from Permissions and Tenant Settings, so a Tenant that ticks the same boxes by hand behaves the same.
/// </summary>
public sealed class WorkflowTemplateBoundaryTests
{
    private static readonly string[] Forbidden =
        ["WorkflowTemplateApplication", "WorkflowTemplateBaseline", "WorkflowTemplateService", "AppliedState", "TemplateKey", "workflow_template_application", "workflow_template_baseline"];

    [Fact]
    public void Only_the_Workflow_Templates_Feature_reads_the_applied_template()
    {
        var root = RepositoryRoot();
        var feature = Path.Combine(root, "src", "Platform", "Configuration", "WorkflowTemplates") + Path.DirectorySeparatorChar;
        var offenders =
            from file in Directory.EnumerateFiles(Path.Combine(root, "src"), "*.cs", SearchOption.AllDirectories)
            where !file.StartsWith(feature, StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            let text = File.ReadAllText(file)
            from token in Forbidden
            where text.Contains(token, StringComparison.Ordinal)
            select $"{Path.GetRelativePath(root, file)}: {token}";
        Assert.Empty(offenders);
    }

    [Fact]
    public void No_contract_exposes_Workflow_Templates()
    {
        var root = RepositoryRoot();
        var offenders = Directory.EnumerateDirectories(Path.Combine(root, "src"), "*.Contracts", SearchOption.AllDirectories)
            .SelectMany(d => Directory.EnumerateFiles(d, "*.cs", SearchOption.AllDirectories))
            .Where(f => File.ReadAllText(f).Contains("WorkflowTemplate", StringComparison.Ordinal))
            .Select(f => Path.GetRelativePath(root, f));
        Assert.Empty(offenders);
    }

    private static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "LegalDesk.sln")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("LegalDesk.sln not found above the test output folder.");
    }
}
