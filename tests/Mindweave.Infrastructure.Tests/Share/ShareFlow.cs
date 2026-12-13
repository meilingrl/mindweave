using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application;
using Mindweave.Application.Export;
using Mindweave.Application.Import;
using Mindweave.Application.Share;
using Mindweave.Infrastructure.Export;
using Mindweave.Infrastructure.Share;
using Mindweave.Infrastructure.Sqlite;
using Mindweave.Infrastructure.Tests.Chat;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Share;

/// <summary>The share and import services on a <see cref="ChatHarness"/>, for the tests that make a share and read it back.</summary>
internal static class ShareFlow
{
    /// <summary>The share service over the harness's stores, writing pages through a real file writer unless one is given.</summary>
    public static ShareService Shares(ChatHarness h, IExportFileWriter? writer = null) =>
        new(h.Store, h.SummaryNodes, new SqliteSummaryNetworkStore(h.Database), new SqliteSummaryLinkStore(h.Database), new SharePageWriter(new PlainMarkdown()), writer ?? new AtomicFileWriter(NullLogger<AtomicFileWriter>.Instance), NullLogger<ShareService>.Instance);

    /// <summary>The app's share contents, as the harness wires them.</summary>
    public static ShareContentService Contents(ChatHarness h) => (ShareContentService)h.Get<IShareContents>();

    /// <summary>The import service over the harness's stores.</summary>
    public static ImportService Imports(ChatHarness h) =>
        new(new SqliteImportStore(h.Database), h.Conversations, h.Reading, h.Health, new SystemClock(), NullLogger<ImportService>.Instance, h.SummaryService, h.Links);
}
