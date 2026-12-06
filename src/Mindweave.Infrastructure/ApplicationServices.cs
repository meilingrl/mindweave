using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Mindweave.Application.Conversations;
using Mindweave.Application.Export;
using Mindweave.Application.Models;
using Mindweave.Application.SummaryNetwork;
using Mindweave.Application.Preferences;
using Mindweave.Application.Reading;
using Mindweave.Application.Recaps;
using Mindweave.Application.Recommendations;
using Mindweave.Application.Resources;
using Mindweave.Application.Share;
using Mindweave.Application.Startup;
using Mindweave.Application.Statistics;
using Mindweave.Application.Storage;
using Mindweave.Application.Summaries;
using Mindweave.Application.SummaryLinks;
using Mindweave.Application.Workspaces;

namespace Mindweave.Infrastructure;

/// <summary>
/// The application services and the interfaces they are reached through. Lives here rather than in Application, which
/// may depend only on Core and the logging abstractions; the app's composition root and the test harnesses share it.
/// </summary>
public static class ApplicationServices
{
    /// <summary>
    /// Registers the application layer on top of <see cref="InfrastructureServices.AddMindweaveInfrastructure"/>. Options
    /// and the conversations interface are only added where nothing is registered yet, so a caller can supply its own first.
    /// </summary>
    public static IServiceCollection AddMindweaveApplication(this IServiceCollection services)
    {
        services.AddSingleton<StartupCoordinator>();
        services.AddSingleton<IStartup>(sp => sp.GetRequiredService<StartupCoordinator>());
        services.TryAddSingleton(new StorageHealthOptions());
        services.AddSingleton<StorageHealth>();
        services.AddSingleton<IStorageStatus>(sp => sp.GetRequiredService<StorageHealth>());
        services.AddSingleton<WorkspaceService>();
        services.AddSingleton<WorkspaceDeletionService>();
        services.AddSingleton<ConversationDeletionService>();
        services.AddSingleton<ErasureService>();
        services.TryAddSingleton(new GenerationOptions());
        services.AddSingleton<ContextBudgets>();
        services.AddSingleton<ContextCompressor>();
        services.AddSingleton<GenerationRequests>();
        services.AddSingleton<Application.Credentials.RetiredCredentials>();
        services.AddSingleton<Application.Credentials.KeySweep>();
        services.AddSingleton<Application.Credentials.KeyRemovalService>();
        services.AddSingleton<Application.Credentials.IKeyRemoval>(sp => sp.GetRequiredService<Application.Credentials.KeyRemovalService>());
        services.AddSingleton<IEraseAll, EraseAllService>();
        services.AddSingleton<GenerationCoordinator>();
        services.TryAddSingleton(new ModelSettingsOptions()); // Tests that budget against a small context lower the minimum.
        services.AddSingleton<ModelSettingsService>();
        services.AddSingleton<ConversationService>();
        services.AddSingleton<ConversationMarksService>();
        services.TryAddSingleton(new SummaryDraftOptions()); // Tests shorten the autosave.
        services.AddSingleton<SummaryDrafts>();
        services.AddSingleton<SummaryService>();
        services.AddSingleton<SummaryNetworkService>();
        services.AddSingleton<SummaryExportService>();
        services.AddSingleton<ShareService>();
        services.AddSingleton<IShareContents, ShareContentService>(); // Takes the IShareMarkdown of the Desktop or a test.
        services.AddSingleton<Application.ManualBackup.IManualBackups, Application.ManualBackup.ManualBackupService>();
        services.TryAddSingleton(new SaveBeforeCloseOptions()); // Tests shorten the file wait.
        services.TryAddSingleton<ISaveBeforeClose, SaveBeforeClose>(); // Tests replace it.
        services.AddSingleton<Application.Import.ImportService>();
        services.AddSingleton<Application.Import.IImports>(sp => sp.GetRequiredService<Application.Import.ImportService>());
        services.AddSingleton<Application.ManualBackup.ManualBackupImportService>();
        services.AddSingleton<Application.ManualBackup.IManualBackupImports>(sp => sp.GetRequiredService<Application.ManualBackup.ManualBackupImportService>());
        services.TryAddSingleton(new ReadingStateOptions()); // Tests shorten the save delay.
        services.AddSingleton<ReadingStateService>();
        services.AddSingleton<Application.Quotes.PendingQuotes>();
        services.TryAddSingleton<Application.Quotes.IPendingQuotes>(sp => sp.GetRequiredService<Application.Quotes.PendingQuotes>());
        services.AddSingleton<AppearanceService>();
        services.AddSingleton<SidebarLayoutService>();
        services.AddSingleton<SummaryNetworkDetailsLayoutService>();
        services.AddSingleton<TextWidthService>();
        services.AddSingleton<NewsAlertsService>();
        services.AddSingleton<QuoteSettings>();
        services.AddSingleton<OnboardingProgressService>();
        services.AddSingleton<WorkspaceNameSuggester>();
        services.AddSingleton<WorkspaceNameCache>();
        services.TryAddSingleton<IWorkspaceNameCache>(sp => sp.GetRequiredService<WorkspaceNameCache>());
        services.TryAddSingleton(new WorkspaceNamePreparationOptions());
        services.AddSingleton<WorkspaceNamePreparer>();
        services.TryAddSingleton(new UsageStatisticsOptions()); // Tests give their own clock and zone.
        services.AddSingleton<UsageStatisticsService>();
        services.AddSingleton<UsagePricesService>();
        services.AddSingleton<RecommendationSettingsService>();
        services.AddSingleton<PersonalNoteService>();
        services.AddSingleton<MatchingSummaries>();
        services.TryAddSingleton(new RecommendationOptions()); // Tests stand its clock still.
        services.AddSingleton<RecommendationService>();
        services.AddSingleton<RecapSettingsService>();
        services.TryAddSingleton(new RecapOptions()); // Tests stand its clock still and check by hand.
        services.AddSingleton<RecapService>();
        services.AddSingleton<SummaryLinkService>();
        services.AddSingleton<LinkSuggestionService>();
        services.AddSingleton<ITextExtractor, PlainTextExtractor>(); // PDF and Word extractors are registered in InfrastructureServices.
        services.AddSingleton<ResourceService>();
        services.AddSingleton<ResourceContext>();
        services.AddSingleton<Application.Runs.RunServices>();
        services.AddSingleton<Application.MeaningSearch.EmbeddingRequests>();
        services.TryAddSingleton(new Application.MeaningSearch.MeaningIndexOptions()); // Tests build by hand.
        services.AddSingleton<Application.MeaningSearch.MeaningIndex>();
        services.AddSingleton<Application.MeaningSearch.IMeaningIndex>(sp => sp.GetRequiredService<Application.MeaningSearch.MeaningIndex>());
        services.TryAddSingleton(new Application.MeaningSearch.MeaningSearchOptions());
        services.AddSingleton<Application.MeaningSearch.MeaningSearchService>();
        services.AddSingleton<Application.MeaningSearch.PassageSearch>();
        services.AddSingleton<Application.MeaningSearch.IPassageSearch>(sp => sp.GetRequiredService<Application.MeaningSearch.PassageSearch>());
        services.AddSingleton<Application.Tools.ITool, Application.Tools.SearchAttachmentsTool>();
        services.AddSingleton<Application.Tools.ITool, Application.Tools.SearchSummariesTool>();
        services.AddSingleton<Application.Tools.ITool, Application.Tools.SearchConversationsTool>();
        services.AddSingleton<Application.Tools.ITool, Application.Tools.WebSearchTool>(sp => new Application.Tools.WebSearchTool(sp.GetRequiredService<IWebSearchSettings>()));
        services.AddSingleton<Application.Tools.ITool, Application.Tools.FetchPageTool>(sp => new Application.Tools.FetchPageTool(sp.GetRequiredService<Application.Tools.IWebPageFetcher>()));
        services.AddSingleton<WebSearchSettingsService>();
        services.AddSingleton<Application.Credentials.KeyHolders>();
        services.AddSingleton<Application.Credentials.StoredKeys>();
        services.AddSingleton<Application.Diagnostics.DiagnosticPackageService>();
        services.AddSingleton<Application.Diagnostics.IDiagnosticPackage>(sp => sp.GetRequiredService<Application.Diagnostics.DiagnosticPackageService>());
        services.AddSingleton<IWebSearchSettings>(sp => sp.GetRequiredService<WebSearchSettingsService>());
        services.TryAddSingleton(new Application.Tools.Mcp.McpOptions()); // Tests shorten the timings.
        services.AddSingleton<Application.Tools.Mcp.McpServerSettings>();
        services.AddSingleton<Application.Tools.Mcp.IMcpServers>(sp => sp.GetRequiredService<Application.Tools.Mcp.McpServerSettings>());
        services.AddSingleton<Application.Tools.Mcp.McpServerManager>();
        services.AddSingleton<Application.Tools.Mcp.IMcpConnections>(sp => sp.GetRequiredService<Application.Tools.Mcp.McpServerManager>());
        services.AddSingleton<Application.Tools.IToolSource, Application.Tools.Mcp.McpToolSource>();
        services.AddSingleton<Application.Tools.ToolRegistry>();
        services.AddSingleton<ToolSettingsService>();
        services.AddSingleton<IToolSettings>(sp => sp.GetRequiredService<ToolSettingsService>());
        services.AddSingleton<IResources>(sp => sp.GetRequiredService<ResourceService>());

        // View models depend on these interfaces, not the concrete services (course requirement C3); each resolves to the
        // one singleton above, so a page and the rest of the application share state.
        // A test may wrap the conversations interface (to hold a page reload) or the exit entry (to make a stop throw);
        // the application registers nothing else for them.
        services.TryAddSingleton<IConversations>(sp => sp.GetRequiredService<ConversationService>());
        services.AddSingleton<IConversationMarks>(sp => sp.GetRequiredService<ConversationMarksService>());
        services.TryAddSingleton<IGenerationExit>(sp => sp.GetRequiredService<GenerationCoordinator>());
        services.AddSingleton<ISummaries>(sp => sp.GetRequiredService<SummaryService>());
        services.AddSingleton<IReadingState>(sp => sp.GetRequiredService<ReadingStateService>());
        services.AddSingleton<ISummaryExport>(sp => sp.GetRequiredService<SummaryExportService>());
        services.AddSingleton<IShares>(sp => sp.GetRequiredService<ShareService>());
        services.AddSingleton<IModelSettings>(sp => sp.GetRequiredService<ModelSettingsService>());
        services.AddSingleton<IWorkspaces>(sp => sp.GetRequiredService<WorkspaceService>());
        // A test may stand in for the model's suggestions (to hold or reorder them), as for the conversations interface.
        services.TryAddSingleton<IWorkspaceNameSuggestions>(sp => sp.GetRequiredService<WorkspaceNameSuggester>());
        services.AddSingleton<IWorkspaceDeletion>(sp => sp.GetRequiredService<WorkspaceDeletionService>());
        services.AddSingleton<IConversationDeletion>(sp => sp.GetRequiredService<ConversationDeletionService>());
        services.AddSingleton<IErasure>(sp => sp.GetRequiredService<ErasureService>());
        services.AddSingleton<IAppearance>(sp => sp.GetRequiredService<AppearanceService>());
        services.AddSingleton<ISidebarLayout>(sp => sp.GetRequiredService<SidebarLayoutService>());
        services.AddSingleton<ISidebarFolds, SidebarFoldsService>();
        services.AddSingleton<ITextWidth>(sp => sp.GetRequiredService<TextWidthService>());
        services.AddSingleton<ISummaryNetworkDetailsLayout>(sp => sp.GetRequiredService<SummaryNetworkDetailsLayoutService>());
        services.AddSingleton<INewsAlerts>(sp => sp.GetRequiredService<NewsAlertsService>());
        services.AddSingleton<IQuoteSettings>(sp => sp.GetRequiredService<QuoteSettings>());
        services.AddSingleton<IOnboardingProgress>(sp => sp.GetRequiredService<OnboardingProgressService>());
        services.AddSingleton<ISummaryNetworkLayout>(sp => sp.GetRequiredService<SummaryNetworkService>());
        // A test may hold the statistics (to see the page while they load), as for the conversations interface.
        services.TryAddSingleton<IUsageStatistics>(sp => sp.GetRequiredService<UsageStatisticsService>());
        services.AddSingleton<IUsagePrices>(sp => sp.GetRequiredService<UsagePricesService>());
        services.AddSingleton<IRecommendationSettings>(sp => sp.GetRequiredService<RecommendationSettingsService>());
        services.AddSingleton<IRecapSettings>(sp => sp.GetRequiredService<RecapSettingsService>());
        services.AddSingleton<IPersonalNote>(sp => sp.GetRequiredService<PersonalNoteService>());
        // A test may hold the recommendations (to see the page while they load), as for the conversations interface.
        services.TryAddSingleton<IRecommendations>(sp => sp.GetRequiredService<RecommendationService>());
        services.TryAddSingleton<IRecaps>(sp => sp.GetRequiredService<RecapService>());
        services.TryAddSingleton<IRecapChecks>(sp => sp.GetRequiredService<RecapService>());
        services.AddSingleton<ISummaryLinks>(sp => sp.GetRequiredService<SummaryLinkService>());
        services.AddSingleton<ILinkSuggestions>(sp => sp.GetRequiredService<LinkSuggestionService>());
        return services;
    }
}
