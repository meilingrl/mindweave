using Mindweave.Application.Preferences;
using Mindweave.Infrastructure.Hosting;

namespace Mindweave.Infrastructure.Tests.Hosting;

/// <summary>Zoom and text size are kept in the files <c>zoom</c> and <c>text-size</c> of the data folder (architecture §3.6).</summary>
public sealed class FileViewSizeChoiceTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "mw-sizes-" + Guid.NewGuid().ToString("N"));

    public FileViewSizeChoiceTests() => Directory.CreateDirectory(_folder);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void Missing_files_mean_the_defaults()
    {
        var choice = new FileViewSizeChoice(Path.Combine(_folder, "not-yet"));

        Assert.Equal(100, choice.ReadZoom());
        Assert.Equal(14, choice.ReadTextSize());
    }

    [Theory]
    [InlineData("")]
    [InlineData("big")]
    [InlineData("-125")]
    [InlineData("1.25")]
    [InlineData("130")]
    [InlineData("99999999999999")]
    public async Task Garbage_or_a_value_off_the_steps_means_the_default(string content)
    {
        await File.WriteAllTextAsync(Path.Combine(_folder, "zoom"), content, Ct);
        await File.WriteAllTextAsync(Path.Combine(_folder, "text-size"), content, Ct);

        var choice = new FileViewSizeChoice(_folder);
        Assert.Equal(100, choice.ReadZoom());
        Assert.Equal(14, choice.ReadTextSize());
    }

    [Fact]
    public async Task Round_trip_with_whitespace_allowed()
    {
        var choice = new FileViewSizeChoice(_folder);

        Assert.True(await choice.WriteZoomAsync(150));
        Assert.True(await choice.WriteTextSizeAsync(20));

        Assert.Equal(150, new FileViewSizeChoice(_folder).ReadZoom());
        Assert.Equal(20, new FileViewSizeChoice(_folder).ReadTextSize());
        Assert.Equal("150", await File.ReadAllTextAsync(Path.Combine(_folder, "zoom"), Ct));

        await File.WriteAllTextAsync(Path.Combine(_folder, "text-size"), " 18\n", Ct);
        Assert.Equal(18, choice.ReadTextSize());

        // Written through a temporary file and a move: nothing else is left in the folder.
        Assert.Equal(["text-size", "zoom"], Directory.EnumerateFileSystemEntries(_folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
    }

    [Fact]
    public async Task A_folder_in_the_files_place_means_the_default_and_write_returns_false()
    {
        Directory.CreateDirectory(Path.Combine(_folder, "zoom"));
        var choice = new FileViewSizeChoice(_folder);

        Assert.Equal(100, choice.ReadZoom());
        Assert.False(await choice.WriteZoomAsync(125));
        Assert.Equal(100, choice.ReadZoom());
    }

    [Fact]
    public void Steps_go_one_at_a_time_and_stop_at_the_ends()
    {
        Assert.Equal(110, ZoomLevel.In(100));
        Assert.Equal(90, ZoomLevel.Out(100));
        Assert.Equal(200, ZoomLevel.In(200));
        Assert.Equal(80, ZoomLevel.Out(80));
        Assert.Equal(125, ZoomLevel.In(110));
        Assert.Equal(150, ZoomLevel.Out(175));
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
        }
    }
}
