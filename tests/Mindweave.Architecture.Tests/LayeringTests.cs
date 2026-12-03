using System.Reflection;

namespace Mindweave.Architecture.Tests;

/// <summary>Enforces the four-project dependency direction (architecture §2) by inspecting real references.</summary>
public class LayeringTests
{
    private static readonly Assembly Core = typeof(Mindweave.Core.Workspaces.Workspace).Assembly;
    private static readonly Assembly Application = typeof(Mindweave.Application.Startup.StartupCoordinator).Assembly;
    private static readonly Assembly Infrastructure = typeof(Mindweave.Infrastructure.InfrastructureServices).Assembly;

    [Fact]
    public void Core_depends_on_nothing_but_the_runtime()
    {
        Assert.DoesNotContain(References(Core), n => !IsRuntime(n));
    }

    [Fact]
    public void Application_depends_only_on_core_and_logging_abstractions()
    {
        var allowed = new[] { "Mindweave.Core", "Microsoft.Extensions.Logging.Abstractions" };
        Assert.DoesNotContain(References(Application), n => !IsRuntime(n) && !allowed.Contains(n));
    }

    [Fact]
    public void Infrastructure_does_not_reference_the_ui()
    {
        Assert.DoesNotContain(References(Infrastructure), n => n.StartsWith("Avalonia", StringComparison.Ordinal) || n == "Mindweave");
    }

    [Fact]
    public void The_mcp_library_is_used_only_in_infrastructure_behind_its_connector()
    {
        // Architecture §15.14, decision M1: Core and Application see only IMcpConnector and their own types.
        Assert.DoesNotContain(References(Core).Concat(References(Application)), n => n.StartsWith("ModelContextProtocol", StringComparison.Ordinal));
        Assert.Contains(References(Infrastructure), n => n == "ModelContextProtocol.Core");
        var desktop = Path.Combine(RepositoryRoot(), "src", "Mindweave.Desktop");
        Assert.DoesNotContain(
            Directory.EnumerateFiles(desktop, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)),
            f => File.ReadAllText(f).Contains("using ModelContextProtocol", StringComparison.Ordinal));
    }

    /// <summary>
    /// The composition types: the only Desktop types that may use Infrastructure (architecture §2, "references
    /// Infrastructure only at startup composition"). They are the types of <c>Program.cs</c>, <c>CompositionRoot.cs</c>
    /// and <c>AppHost.cs</c>.
    /// </summary>
    private static readonly HashSet<string> Composition = new(StringComparer.Ordinal)
    {
        "Mindweave.Desktop.Program",
        "Mindweave.Desktop.CompositionRoot",
        "Mindweave.Desktop.AppHost",
        "Mindweave.Desktop.AppSession",
        "Mindweave.Desktop.AppHostLog",
    };

    /// <summary>
    /// Checked on the compiled types (health check P6-1): a relative name such as <c>Infrastructure.Hosting.AppPaths</c>,
    /// a <c>global using</c> or a <c>var</c> is caught as well as the full name. Every Desktop type other than the
    /// composition types, with its nested and compiler-generated types, uses no Infrastructure type in a signature, a
    /// field, a local or a method body.
    /// </summary>
    [Fact]
    public void Desktop_uses_infrastructure_only_in_the_composition_types()
    {
        var desktop = typeof(Mindweave.Desktop.CompositionRoot).Assembly;
        var composition = desktop.GetTypes().Where(t => Composition.Contains(t.FullName!)).Select(t => t.FullName).ToHashSet();
        Assert.Equal(Composition.Order(StringComparer.Ordinal), composition.Order(StringComparer.Ordinal));

        var offenders = desktop.GetTypes()
            .Where(t => !Composition.Contains(TypeUse.Outermost(t).FullName!))
            .SelectMany(t => TypeUse.Of(t).Where(u => u.Assembly == Infrastructure).Select(u => $"{TypeUse.Outermost(t).FullName} uses {u.FullName}"))
            .Distinct()
            .Order(StringComparer.Ordinal)
            .ToArray();
        Assert.Empty(offenders);
    }

    /// <summary>The type check sees a use written with a relative name; a sample proves it is not blind.</summary>
    [Fact]
    public void The_infrastructure_check_sees_a_relative_name_in_a_method_body()
    {
        Assert.Contains(TypeUse.WithNested(typeof(Samples.UsesInfrastructureInABody)), u => u.Assembly == Infrastructure);
        Assert.Contains(TypeUse.WithNested(typeof(Samples.UsesInfrastructureInALambda)), u => u.Assembly == Infrastructure);
        Assert.DoesNotContain(TypeUse.WithNested(typeof(Samples.UsesNoInfrastructure)), u => u.Assembly == Infrastructure);
    }

    private static string[] References(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name!).ToArray();

    private static bool IsRuntime(string name) =>
        name is "System.Runtime" or "netstandard" or "mscorlib" || name.StartsWith("System.", StringComparison.Ordinal);

    internal static string RepositoryRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Mindweave.slnx")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
