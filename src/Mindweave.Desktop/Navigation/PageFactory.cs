using Microsoft.Extensions.DependencyInjection;
using Mindweave.Desktop.ViewModels;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.ViewModels.Pages;

namespace Mindweave.Desktop.Navigation;

/// <summary>
/// Builds the page of each route (health check C1-2). The switch names the page; the view's services give it what its
/// constructor asks for, beside the route, the <see cref="PageContext"/> and the parts each page has its own of. A
/// service a page needs is a parameter of that page only.
/// </summary>
internal sealed class PageFactory(IServiceProvider services, DiagnosticPackageViewModel diagnosticPackage) : IPageFactory
{
    public PageViewModel Create(ContentRoute route, PageContext context) => route switch
    {
        ExploreHomeRoute => Make<ExploreHomeViewModel>(context.Workspace, context.Navigator),
        SummaryNetworkHomeRoute => Make<SummaryNetworkHomeViewModel>(context),
        SummaryRoute summary => Make<SummaryViewModel>(summary, context),
        ConversationRoute conversation => Make<ConversationViewModel>(conversation, context, Make<WebSearchSwitch>()),
        NewConversationRoute fresh => Make<NewConversationViewModel>(fresh, context, Make<WebSearchSwitch>()),
        ArchivedRoute => Make<ArchivedViewModel>(context.Workspace, context.Navigator),
        SettingsHomeRoute => SettingsHome(context),
        StorageDetailsRoute => Make<StorageDetailsViewModel>(),
        DiagnosticsRoute => Make<DiagnosticsViewModel>((Action)(() => diagnosticPackage.Open(dataAvailable: true))),
        UsageStatisticsRoute => Make<UsageStatisticsViewModel>(context.Workspace, context.Navigator),
        WorkspacesRoute => Make<WorkspacesViewModel>(context),
        _ => throw new ArgumentOutOfRangeException(nameof(route), route, "No page is registered for this route."),
    };

    /// <summary>设置: the model form with the list of connections above it (requirements §10.11.2).</summary>
    private SettingsHomeViewModel SettingsHome(PageContext context)
    {
        var model = Make<ModelSettingsViewModel>();
        var tools = Make<ToolSettingsPanel>(Make<WebSearchSettingsPanel>(), Make<McpServersPanel>());
        return Make<SettingsHomeViewModel>(model, context, tools, Make<PersonalNotePanel>(), Make<ModelConnectionsViewModel>(model), Make<QuotingSettingsPanel>(), Make<ViewSizesPanel>());
    }

    /// <summary>A page, or a part of one, with <paramref name="given"/> for the parameters of their types.</summary>
    private T Make<T>(params object[] given)
        where T : notnull => ActivatorUtilities.CreateInstance<T>(services, given);
}
