using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Mindweave.Application;
using Mindweave.Desktop.Navigation;
using Mindweave.Desktop.Services;
using Mindweave.Desktop.ViewModels;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Infrastructure;
using Mindweave.Infrastructure.Hosting;
using Mindweave.Infrastructure.Logging;
using Mindweave.Infrastructure.Platform;
using Mindweave.Infrastructure.Sqlite.Migrations;

namespace Mindweave.Desktop;

/// <summary>
/// The only place where Desktop references Infrastructure: wires contracts to implementations. Composition has two
/// parts (bilingual-ui.md §6.2): a root provider with every service, which lives as long as the open database, and a
/// view provider built on it, which a language switch replaces while answers, runs and MCP servers go on.
/// </summary>
public static class CompositionRoot
{
    private static readonly ServiceProviderOptions Validated = new() { ValidateOnBuild = true, ValidateScopes = true };

    /// <summary>The service types the view provider registers itself; every other type belongs to the root.</summary>
    private static readonly Lazy<HashSet<Type>> ViewTypes = new(() => [.. ViewRegistrations().Select(d => d.ServiceType)]);

    /// <summary>
    /// Builds the root provider: logging, Infrastructure, Application, the platform services, the request bridges and the
    /// summary network sessions.
    /// </summary>
    /// <param name="overrides">
    /// Registrations applied first; infrastructure defaults are only added where nothing is registered (tests). Only
    /// those of root types are kept here; <see cref="BuildView"/> keeps those of view types.
    /// </param>
    public static ServiceProvider BuildRoot(AppPaths paths, ISystemShell? shell = null, ILoggerProvider? logging = null, Action<IServiceCollection>? overrides = null)
    {
        ArgumentNullException.ThrowIfNull(paths);
        var services = new ServiceCollection();
        var secrets = new Application.Diagnostics.KnownSecrets(); // Keys read or written this session, scrubbed from the log.
        services.AddSingleton(secrets);
        services.AddLogging(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Information);
            if (logging is not null)
            {
                builder.AddProvider(logging); // The caller's: it outlives this session.
            }
        });
        if (logging is null)
        {
            // Made by the container, so the session's end closes the file (architecture-7); an instance handed in is not.
            services.AddSingleton<ILoggerProvider>(_ => new FileLoggerProvider(paths.LogDirectory, TimeProvider.System, secrets));
        }

        AddOverrides(services, overrides, view: false);
        services.AddMindweaveInfrastructure(paths);
        var stamp = BuildStamp.Read(typeof(CompositionRoot).Assembly);
        services.AddSingleton(sp => new AppEnvironment(
            paths.Channel,
            stamp.Version,
            paths.DataDirectory,
            paths.DatabasePath,
            paths.BackupDirectory,
            paths.LogDirectory,
            sp.GetRequiredService<MigrationCatalog>().LatestVersion,
            stamp.Commit,
            stamp.CommitDate));

        services.AddMindweaveApplication();
        services.TryAddSingleton<IThemeApplier, AvaloniaThemeApplier>();
        services.TryAddSingleton<IUiDispatcher, AvaloniaUiDispatcher>();
        services.AddSingleton<SummaryNetwork.SummaryNetworkDetails>();
        services.AddSingleton<TextWidth>();
        services.AddSingleton<ViewModels.Pages.AccentPanel>();
        services.AddSingleton<Zoom>(); // Zoom and text size are read from their files when made, before the first window (architecture §3.6).
        services.AddSingleton<TextSize>();
        services.AddSingleton(shell ?? new SystemShell());
        services.TryAddSingleton(SystemAlertSound.ForPlatform()); // Tests count calls with their own.
        // Quoting from outside (architecture §18.1): one of each per root, so a restore unregisters the old shortcut; tests give fakes.
        services.TryAddSingleton<Application.Quotes.IGlobalShortcut>(sp => GlobalShortcuts.ForPlatform(sp.GetRequiredService<ILoggerFactory>().CreateLogger("Mindweave.GlobalShortcut")));
        services.TryAddSingleton<Application.Quotes.ISelectionReader>(sp => SelectionReaders.ForPlatform(sp.GetRequiredService<ILoggerFactory>().CreateLogger("Mindweave.SelectionReader")));
        // On Windows the rectangle is Mindweave's own overlay (Views/Quotes/OverlayScreenCapture), which needs the UI.
        services.TryAddSingleton<Application.Quotes.IScreenCapture>(sp => OperatingSystem.IsWindows()
            ? Views.Quotes.OverlayScreenCapture.ForWindows()
            : ScreenPictures.CaptureForPlatform(sp.GetRequiredService<ILoggerFactory>().CreateLogger("Mindweave.ScreenCapture")));
        services.TryAddSingleton<Application.Quotes.ITextRecognizer>(sp => ScreenPictures.RecognizerForPlatform(sp.GetRequiredService<ILoggerFactory>().CreateLogger("Mindweave.TextRecognizer")));
        services.TryAddSingleton<Application.Quotes.ILoginItem>(sp => LoginItems.ForPlatform(sp.GetRequiredService<ILoggerFactory>().CreateLogger("Mindweave.LoginItem"), paths.Channel));
        services.AddSingleton<QuotingShortcut>(); // The menu-bar item and Settings share the one shortcut.
        services.TryAddSingleton<IInAppRestore, UnavailableInAppRestore>(); // The application session registers itself first.
        services.TryAddSingleton<IInAppReset, UnavailableInAppReset>(); // So does it for a reset.
        services.TryAddSingleton<IViewSession, UnavailableViewSession>(); // So does it here.

        // A language switch replaces the view it is called from, so it lives here, with the services (§6).
        services.AddSingleton<LanguageSwitch>();

        // The bridges between pages and the window's dialogs: a page a view made reaches the dialogs of the view shown.
        services.AddSingleton<WorkspaceDeletionRequests>();
        services.AddSingleton<WorkspaceSwitchRequests>();
        services.AddSingleton<ConversationDeletionRequests>();
        services.AddSingleton<Application.Share.IShareMarkdown, Markdown.ShareMarkdown>();
        services.AddSingleton<ShareRequests>();
        services.AddSingleton<BackupRequests>();

        // The network's view, viewport and selection outlive a view.
        services.AddSingleton<SummaryNetwork.SummaryNetworkSessions>();
        services.TryAddSingleton(new ExitOptions());
        services.TryAddSingleton(new WorkspaceNewsOptions());
        services.TryAddSingleton(EraseAllOptions.Read(typeof(CompositionRoot).Assembly)); // Tests give their own.

        // The view providers built on this root take every registration made here (see AddRootServices).
        var registrations = new RootRegistrations();
        services.AddSingleton(registrations);
        registrations.Descriptors = [.. services];
        return services.BuildServiceProvider(Validated);
    }

    /// <summary>
    /// Builds a view provider on <paramref name="root"/>: the window's view models, the dialogs, the workbench and its
    /// pages' factory, the exit coordinator and the startup. Each root service is in it as the root's own instance, so
    /// views share them and disposing a view disposes only what the view made.
    /// </summary>
    /// <param name="root">A provider made by <see cref="BuildRoot"/>.</param>
    /// <param name="overrides">The same registrations as given to the root; only those of view types are kept here.</param>
    public static ServiceProvider BuildView(IServiceProvider root, Action<IServiceCollection>? overrides = null)
    {
        ArgumentNullException.ThrowIfNull(root);
        var services = new ServiceCollection();
        AddRootServices(services, root);
        AddOverrides(services, overrides, view: true);
        AddView(services);
        return services.BuildServiceProvider(Validated);
    }

    /// <summary>What a view provider registers itself (for tests that look at every view service).</summary>
    /// <summary>
    /// The dialogs over the window, each also registered as an <see cref="IWindowDialog"/> (health check C1-5). A dialog the
    /// root holds and this list misses fails <c>CompositionTests</c>.
    /// </summary>
    internal static readonly IReadOnlyList<Type> WindowDialogs =
    [
        typeof(WorkspaceDeletionViewModel),
        typeof(ConversationDeletionViewModel),
        typeof(BackupRestoreViewModel),
        typeof(BackupDeletionViewModel),
        typeof(EraseViewModel),
        typeof(EraseAllViewModel),
        typeof(ShareViewModel),
        typeof(ImportViewModel),
        typeof(ManualBackupViewModel),
        typeof(DiagnosticPackageViewModel),
    ];

    internal static IReadOnlyList<ServiceDescriptor> ViewRegistrations()
    {
        var services = new ServiceCollection();
        AddView(services);
        return [.. services];
    }

    private static void AddView(IServiceCollection services)
    {
        services.TryAddSingleton<IPageFactory, PageFactory>(); // Tests wrap it.
        services.AddSingleton<Workbench>();
        services.AddSingleton<IMenuNavigator>(sp => sp.GetRequiredService<Workbench>());
        services.AddSingleton<IContentNavigator>(sp => sp.GetRequiredService<Workbench>());
        services.AddSingleton<ExitCoordinator>();
        services.AddTransient<BackupProgressViewModel>();
        services.AddSingleton<WorkspaceDeletionViewModel>();
        services.TryAddSingleton<ConversationDeletionViewModel>(); // Tests give it their own clock.
        services.AddSingleton<BackupRestoreViewModel>();
        services.AddSingleton<BackupDeletionViewModel>();
        services.AddSingleton<EraseViewModel>();
        services.AddSingleton<EraseAllViewModel>();
        services.AddSingleton<ShareViewModel>();
        services.AddSingleton<ImportViewModel>();
        services.AddSingleton<ManualBackupViewModel>();
        services.AddSingleton<DiagnosticPackageViewModel>();
        foreach (var dialog in WindowDialogs)
        {
            services.AddSingleton(typeof(IWindowDialog), sp => sp.GetRequiredService(dialog));
        }

        services.AddSingleton<ConversationListViewModel>();
        services.AddSingleton<RootViewModel>();
        services.AddSingleton<IRootNavigator>(sp => sp.GetRequiredService<RootViewModel>());
        services.AddSingleton<WorkspaceNewsViewModel>();
        services.AddSingleton<ShellViewModel>();
        services.AddSingleton<AppStartup>();
    }

    /// <summary>Applies the overrides of one side: those of view types to a view provider, all others to the root.</summary>
    private static void AddOverrides(IServiceCollection services, Action<IServiceCollection>? overrides, bool view)
    {
        if (overrides is null)
        {
            return;
        }

        var given = new ServiceCollection();
        overrides(given);
        foreach (var descriptor in given.Where(d => ViewTypes.Value.Contains(d.ServiceType) == view))
        {
            services.Add(descriptor);
        }
    }

    /// <summary>
    /// Registers every root service in a view. A singleton goes in as the root's own instance, never through a factory:
    /// the container disposes what a factory returns, and a view must never dispose a root service. Instances keep the
    /// root's order, so a service with several registrations resolves the same. Open generics (<see cref="ILogger{T}"/>)
    /// and services made per request are registered as in the root; a view makes, and disposes, its own of those.
    /// </summary>
    /// <remarks>
    /// Every root singleton is made here, when the first view is built, rather than on first use. Then no view class
    /// can miss one, and every owner of kept writes has registered with storage health before startup begins.
    /// </remarks>
    private static void AddRootServices(IServiceCollection services, IServiceProvider root)
    {
        var registrations = root.GetRequiredService<RootRegistrations>();
        foreach (var group in registrations.Descriptors.GroupBy(d => (d.ServiceType, d.ServiceKey)))
        {
            var (type, key) = group.Key;
            if (type == typeof(RootRegistrations))
            {
                continue;
            }

            if (type.IsGenericTypeDefinition || group.Any(d => d.Lifetime != ServiceLifetime.Singleton))
            {
                foreach (var descriptor in group)
                {
                    services.Add(descriptor);
                }

                continue;
            }

            var instances = key is null ? root.GetServices(type) : root.GetKeyedServices(type, key);
            foreach (var instance in instances)
            {
                services.Add(key is null
                    ? ServiceDescriptor.Singleton(type, instance!)
                    : ServiceDescriptor.KeyedSingleton(type, key, instance!));
            }
        }
    }

    /// <summary>What a root provider registers, for the view providers built on it (and for tests that look at every root service).</summary>
    internal sealed class RootRegistrations
    {
        public IReadOnlyList<ServiceDescriptor> Descriptors { get; set; } = [];
    }
}
