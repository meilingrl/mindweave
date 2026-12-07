using System.Reflection;
using Avalonia.Headless.XUnit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Core.Conversations;
using Mindweave.Core.Summaries;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.ViewModels;
using Mindweave.Infrastructure.Hosting;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// The composition as the application builds it (health check architecture-4, D-042). The container fills an optional
/// constructor parameter with its default when nothing is registered for it, and build-time validation says nothing:
/// a forgotten registration would then change behaviour silently. So every type the container builds takes only
/// required parameters, and every registered service resolves.
/// </summary>
public class CompositionTests
{
    [AvaloniaFact]
    public async Task Types_the_container_builds_take_only_required_parameters()
    {
        var directory = Path.Combine(Path.GetTempPath(), "mindweave-desktop-tests", Guid.NewGuid().ToString("N"));
        try
        {
            // Built, not resolved: the descriptors are the application's own, with nothing replaced by a test.
            await using var root = CompositionRoot.BuildRoot(new AppPaths("test", directory), new DesktopHarness.RecordingShell(), NullLoggerProvider.Instance);
            var descriptors = root.GetRequiredService<CompositionRoot.RootRegistrations>().Descriptors.Concat(CompositionRoot.ViewRegistrations());

            var problems = descriptors
                .Select(d => d.IsKeyedService ? d.KeyedImplementationType : d.ImplementationType)
                .OfType<Type>()
                .Where(t => t.Assembly.GetName().Name!.StartsWith("Mindweave", StringComparison.Ordinal))
                .Distinct()
                .SelectMany(Problems)
                .Order(StringComparer.Ordinal)
                .ToList();

            Assert.True(problems.Count == 0, "Container-built types with optional or ambiguous constructors:\n" + string.Join('\n', problems));
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    /// <summary>
    /// architecture-7: the file log and the HTTP clients a session makes end with it. Handed to the container as ready
    /// instances, they outlived every in-app restore (an open log file, a connection pool each).
    /// </summary>
    [AvaloniaFact]
    public async Task The_end_of_a_session_disposes_its_file_log_and_http_clients()
    {
        var directory = Path.Combine(Path.GetTempPath(), "mindweave-desktop-tests", Guid.NewGuid().ToString("N"));
        try
        {
            var root = CompositionRoot.BuildRoot(new AppPaths("test", directory), new DesktopHarness.RecordingShell());
            var log = Assert.Single(root.GetServices<Microsoft.Extensions.Logging.ILoggerProvider>().OfType<Infrastructure.Logging.FileLoggerProvider>());
            root.GetRequiredService<Application.Ai.IChatClient>();
            root.GetRequiredService<Application.Tools.IWebPageFetcher>();
            var clients = root.GetRequiredService<SessionHttpClients>();
            Assert.Equal(3, clients.Count);

            await root.DisposeAsync();

            Assert.True(log.IsDisposed);
            Assert.Equal(0, clients.Count);
        }
        finally
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
    }

    [AvaloniaFact]
    public async Task Every_registered_service_resolves()
    {
        await using var app = DesktopHarness.Create();
        var root = app.Session.Root;
        var view = app.Session.View;

        Resolve(root, root.GetRequiredService<CompositionRoot.RootRegistrations>().Descriptors);
        Resolve(view, CompositionRoot.ViewRegistrations());
    }

    /// <summary>
    /// Pages are built by type (<c>PageFactory</c>, health check C1-2): a page with an optional parameter would be given its
    /// default without a word when nothing is registered for it, so pages take only required parameters too (C3-8).
    /// </summary>
    [Fact]
    public void Pages_take_only_required_parameters()
    {
        var problems = typeof(PageViewModel).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(PageViewModel)) && !t.IsAbstract)
            .SelectMany(Problems)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(problems.Count == 0, "Pages with optional or ambiguous constructors:\n" + string.Join('\n', problems));
    }

    /// <summary>Every route has a page, and the view's services build it: what a page asks for is registered (C1-2).</summary>
    [AvaloniaFact]
    public async Task Every_route_builds_its_page()
    {
        await using var app = DesktopHarness.Create();
        var workspace = await app.StartWithWorkspaceAsync("火车");
        var workbench = app.Workbench;

        // In place of a page a language switch replaced: nothing that opening a page does is wanted here.
        var context = new PageContext(workspace, workbench.CurrentSlot, workbench, workbench, Replayed: true);
        ContentRoute[] routes =
        [
            ExploreHomeRoute.Instance, SummaryNetworkHomeRoute.Instance, new SummaryRoute(SummaryNodeId.New()), new ConversationRoute(ConversationId.New()),
            NewConversationRoute.Instance, ArchivedRoute.Instance, SettingsHomeRoute.Instance, StorageDetailsRoute.Instance, DiagnosticsRoute.Instance,
            UsageStatisticsRoute.Instance, WorkspacesRoute.Instance,
        ];
        var all = typeof(ContentRoute).Assembly.GetTypes().Where(t => t.IsSubclassOf(typeof(ContentRoute)) && !t.IsAbstract);
        Assert.Equal(all.Select(t => t.Name).Order(StringComparer.Ordinal), routes.Select(r => r.GetType().Name).Order(StringComparer.Ordinal));

        var pages = app.Services.GetRequiredService<IPageFactory>();
        foreach (var route in routes)
        {
            var page = pages.Create(route, context);
            Assert.Equal(route, page.Route);
            (page as IDisposable)?.Dispose();
        }
    }

    private static void Resolve(IServiceProvider provider, IEnumerable<ServiceDescriptor> descriptors)
    {
        foreach (var (type, key) in descriptors.Select(d => (d.ServiceType, d.ServiceKey)).Distinct())
        {
            if (type.IsGenericTypeDefinition)
            {
                continue;
            }

            var instances = key is null ? provider.GetServices(type) : provider.GetKeyedServices(type, key);
            Assert.All(instances, i => Assert.NotNull(i));
            Assert.NotEmpty(instances);
        }
    }

    /// <summary>
    /// Every dialog of the window is in the one list the language switch asks before it rebuilds the view (health check
    /// C1-5): a dialog the root holds implements <see cref="IWindowDialog"/> and is registered as one, so a new dialog
    /// cannot be left out of the busy check by a missed name, as the diagnostic package was.
    /// </summary>
    [Fact]
    public void Every_dialog_the_root_holds_is_a_window_dialog_in_the_list()
    {
        var held = typeof(RootViewModel).GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => p.PropertyType)
            .Where(t => t.GetProperty("IsOpen", BindingFlags.Public | BindingFlags.Instance)?.PropertyType == typeof(bool))
            .ToList();
        var listed = CompositionRoot.ViewRegistrations().Count(d => d.ServiceType == typeof(IWindowDialog));

        Assert.Equal(10, held.Count);
        Assert.All(held, t => Assert.True(typeof(IWindowDialog).IsAssignableFrom(t), $"{t.Name} is not an IWindowDialog"));
        Assert.Equal(held.ToHashSet(), CompositionRoot.WindowDialogs.ToHashSet());
        Assert.Equal(held.Count, listed);
    }

    /// <summary>
    /// One public constructor, so the container never falls back to a shorter one when a registration is missing, and no
    /// optional parameter, which it would fill with the default.
    /// </summary>
    private static IEnumerable<string> Problems(Type type)
    {
        var constructors = type.GetConstructors(BindingFlags.Public | BindingFlags.Instance);
        if (constructors.Length != 1)
        {
            yield return $"{type.FullName}: {constructors.Length} public constructors";
            yield break;
        }

        foreach (var parameter in constructors[0].GetParameters().Where(p => p.IsOptional || p.HasDefaultValue))
        {
            yield return $"{type.FullName}: optional {parameter.ParameterType.Name} {parameter.Name}";
        }
    }
}
