using System.Reflection;

namespace Mindweave.Architecture.Tests;

/// <summary>
/// View models reach application services through interfaces (course requirement C3; architecture review A6). Bounded
/// on purpose: records, options, child view models, Desktop UI ports and framework-neutral values such as
/// <see cref="TimeProvider"/> stay allowed.
/// </summary>
public class ViewModelBoundaryTests
{
    private static readonly Assembly Desktop = typeof(Mindweave.Desktop.ViewModels.ViewModelBase).Assembly;
    private static readonly Assembly Application = typeof(Mindweave.Application.Startup.StartupCoordinator).Assembly;
    private static readonly Assembly Infrastructure = typeof(Mindweave.Infrastructure.InfrastructureServices).Assembly;

    /// <summary>
    /// The view layer, which may use Avalonia and concrete services. Every other namespace under <c>Mindweave.Desktop.</c>
    /// is presentation logic and is checked, so a new folder is covered without editing this test. The project root
    /// (start-up and wiring) is not a presentation namespace either.
    /// </summary>
    private static readonly string[] ViewLayer =
    [
        "Mindweave.Desktop.Views",
        "Mindweave.Desktop.Controls",
        "Mindweave.Desktop.Markdown",
        "Mindweave.Desktop.Charts",
    ];

    /// <summary>
    /// The platform adapters in <c>Mindweave.Desktop.Services</c>, which may use Avalonia (health check C1-3). The rest of
    /// that namespace makes pages or decides what the window shows, so it is presentation logic and is checked: the
    /// exemption is by type, never by folder, so a new class there is checked unless it is added here.
    /// </summary>
    private static readonly string[] Adapters =
    [
        "Mindweave.Desktop.Services.DesktopLog",
        "Mindweave.Desktop.Services.FilePanels",
        "Mindweave.Desktop.Services.MacFilePanel",
        "Mindweave.Desktop.Services.ISystemShell",
        "Mindweave.Desktop.Services.SystemShell",
        "Mindweave.Desktop.Services.IUiDispatcher",
        "Mindweave.Desktop.Services.AvaloniaUiDispatcher",
        "Mindweave.Desktop.Services.IThemeApplier",
        "Mindweave.Desktop.Services.AvaloniaThemeApplier",
        "Mindweave.Desktop.Services.UiExceptionGuard",
    ];

    [Fact]
    public void Every_presentation_namespace_is_checked()
    {
        var checkedNamespaces = PresentationTypes().Select(t => t.Namespace).ToHashSet();
        Assert.Contains("Mindweave.Desktop.ViewModels", checkedNamespaces);
        Assert.Contains("Mindweave.Desktop.ViewModels.Pages", checkedNamespaces);
        Assert.Contains("Mindweave.Desktop.Navigation", checkedNamespaces);
        Assert.Contains("Mindweave.Desktop.SummaryNetwork", checkedNamespaces);
        Assert.Contains("Mindweave.Desktop.Services", checkedNamespaces);
        Assert.DoesNotContain(checkedNamespaces, ns => IsIn(ns!, "Mindweave.Desktop.Views"));
    }

    [Fact]
    public void Every_exempt_adapter_exists()
    {
        var names = Desktop.GetTypes().Select(t => t.FullName).ToHashSet();
        Assert.All(Adapters, a => Assert.Contains(a, names));
    }

    [Fact]
    public void View_models_take_no_concrete_application_or_infrastructure_service()
    {
        var offenders = PresentationTypes()
            .SelectMany(t => t.GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                .SelectMany(c => c.GetParameters())
                .Where(p => IsConcreteService(p.ParameterType))
                .Select(p => $"{t.Name}({p.ParameterType.Name} {p.Name})"))
            .ToArray();
        Assert.Empty(offenders);
    }

    /// <summary>
    /// View models stay free of the UI framework (architecture review L5): no public property, constructor or method of
    /// theirs takes or returns an Avalonia type. Margins, brushes and the like come from converters in the view layer.
    /// </summary>
    [Fact]
    public void View_models_expose_no_Avalonia_types()
    {
        const BindingFlags Public = BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
        var offenders = new List<string>();
        foreach (var type in PresentationTypes().Where(t => t.IsPublic || t.IsNestedPublic))
        {
            offenders.AddRange(type.GetProperties(Public).Where(p => IsAvalonia(p.PropertyType)).Select(p => $"{type.Name}.{p.Name}"));
            offenders.AddRange(type.GetConstructors(Public)
                .SelectMany(c => c.GetParameters()).Where(p => IsAvalonia(p.ParameterType)).Select(p => $"{type.Name}({p.Name})"));
            offenders.AddRange(type.GetMethods(Public).Where(m => !m.IsSpecialName)
                .Where(m => IsAvalonia(m.ReturnType) || m.GetParameters().Any(p => IsAvalonia(p.ParameterType)))
                .Select(m => $"{type.Name}.{m.Name}()"));
        }

        Assert.Empty(offenders);
    }

    /// <summary>The type, its element type or any of its generic arguments comes from an Avalonia assembly.</summary>
    private static bool IsAvalonia(Type type)
    {
        if (type.HasElementType)
        {
            return IsAvalonia(type.GetElementType()!);
        }

        return (type.Assembly.GetName().Name ?? string.Empty).StartsWith("Avalonia", StringComparison.Ordinal)
            || (type.IsGenericType && type.GetGenericArguments().Any(IsAvalonia));
    }

    private static IEnumerable<Type> PresentationTypes() =>
        Desktop.GetTypes().Where(t => t.Namespace is { } ns
            && ns.StartsWith("Mindweave.Desktop.", StringComparison.Ordinal)
            && !ViewLayer.Any(v => IsIn(ns, v))
            && !Adapters.Contains(OuterName(t)));

    private static string OuterName(Type type)
    {
        while (type.DeclaringType is { } outer)
        {
            type = outer;
        }

        return type.FullName!;
    }

    private static bool IsIn(string ns, string root) =>
        ns == root || ns.StartsWith(root + ".", StringComparison.Ordinal);

    /// <summary>
    /// Observable state a view model watches rather than a service it calls: an answer's live text while it streams,
    /// handed out by the conversation use case.
    /// </summary>
    private static readonly Type[] ObservedState = [typeof(Mindweave.Application.Conversations.LiveAnswer)];

    /// <summary>A class from Application or Infrastructure that is neither a record nor abstract: a service, not a value.</summary>
    private static bool IsConcreteService(Type type) =>
        (type.Assembly == Application || type.Assembly == Infrastructure)
        && !ObservedState.Contains(type)
        && type is { IsClass: true, IsAbstract: false }
        && type.GetMethod("<Clone>$") is null
        && !typeof(Delegate).IsAssignableFrom(type);
}
