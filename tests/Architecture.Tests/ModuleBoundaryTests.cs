using System.Reflection;
using System.Xml.Linq;

namespace LegalDesk.Architecture.Tests;

public sealed class ModuleBoundaryTests
{
    [Fact]
    public void Project_references_respect_module_boundaries()
    {
        var root = RepositoryRoot();
        var projects = Directory
            .EnumerateFiles(Path.Combine(root, "src"), "*.csproj", SearchOption.AllDirectories)
            .ToDictionary(Path.GetFullPath, AssemblyNameOf);

        var references =
            from project in projects.Keys
            from include in XDocument.Load(project).Descendants("ProjectReference").Select(e => (string)e.Attribute("Include")!)
            let target = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(project)!, include))
            select (projects[project], projects[target]);

        Assert.Empty(ModuleBoundaryRule.Violations(references));
    }

    [Fact]
    public void Compiled_assemblies_respect_module_boundaries()
    {
        var modules = Directory
            .EnumerateFiles(AppContext.BaseDirectory, "LegalDesk.*.dll")
            .Select(path => AssemblyName.GetAssemblyName(path).Name!)
            .Where(ModuleBoundaryRule.IsModule)
            .ToList();
        Assert.NotEmpty(modules);

        var references =
            from module in modules
            from referenced in Assembly.Load(module).GetReferencedAssemblies()
            select (module, referenced.Name!);

        Assert.Empty(ModuleBoundaryRule.Violations(references));
    }

    [Fact]
    public void Every_module_has_a_Contracts_project()
    {
        var root = RepositoryRoot();
        var names = Directory
            .EnumerateFiles(Path.Combine(root, "src"), "*.csproj", SearchOption.AllDirectories)
            .Select(AssemblyNameOf)
            .Where(ModuleBoundaryRule.IsModule)
            .ToHashSet();

        var missing = names.Where(n => !ModuleBoundaryRule.IsContracts(n) && !names.Contains(n + ".Contracts"));

        Assert.Empty(missing);
    }

    [Theory]
    [InlineData("LegalDesk.Modules.Billing", "LegalDesk.Modules.Legal", false)]
    [InlineData("LegalDesk.Modules.Billing", "LegalDesk.Platform.Tenancy", false)]
    [InlineData("LegalDesk.Modules.Billing.Contracts", "LegalDesk.Modules.Billing", false)]
    [InlineData("LegalDesk.Modules.Billing", "LegalDesk.Modules.Legal.Contracts", true)]
    [InlineData("LegalDesk.Modules.Billing", "LegalDesk.Modules.Billing.Contracts", true)]
    [InlineData("LegalDesk.Modules.Billing.Contracts", "LegalDesk.Platform.Tenancy.Contracts", true)]
    [InlineData("LegalDesk.Modules.Billing", "Microsoft.EntityFrameworkCore", true)]
    [InlineData("LegalDesk.Host.Api", "LegalDesk.Modules.Billing", true)]
    public void The_rule_flags_cross_module_references(string from, string to, bool allowed) =>
        Assert.Equal(allowed, ModuleBoundaryRule.IsAllowed(from, to));

    private static string AssemblyNameOf(string csproj) =>
        XDocument.Load(csproj).Descendants("AssemblyName").FirstOrDefault()?.Value
        ?? Path.GetFileNameWithoutExtension(csproj);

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
