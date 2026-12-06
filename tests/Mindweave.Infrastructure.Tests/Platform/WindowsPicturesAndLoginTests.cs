using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application.Quotes;
using Mindweave.Infrastructure.Platform;

namespace Mindweave.Infrastructure.Tests.Platform;

/// <summary>
/// The Windows trial's text recognition and starting at sign-in (requirements §10.11.1): the rules that need no system run
/// everywhere; the system's own recognition runs on Windows only.
/// </summary>
public sealed class WindowsPicturesAndLoginTests
{
    [Theory]
    [InlineData("轨 距 的 历 史", "轨距的历史")]
    [InlineData("Gauge history", "Gauge history")]
    [InlineData("Mindweave 的 引 用", "Mindweave 的引用")]
    [InlineData("1825 年 通 车 。", "1825 年通车。")]
    [InlineData("  标准轨距   1435 mm  ", "标准轨距   1435 mm")]
    [InlineData("カ タ カ ナ", "カタカナ")]
    [InlineData("한국어 문장", "한국어 문장")]
    public void Windows_spaces_between_chinese_characters_go_and_those_between_words_stay(string line, string expected) =>
        Assert.Equal(expected, OcrText.Line(line));

    [Fact]
    public void Lines_are_joined_by_line_breaks_without_empty_ones() =>
        Assert.Equal("Gauge history\n轨距的历史", OcrText.Join(["Gauge history", "  ", "轨 距 的 历 史"]));

    [Theory]
    [InlineData(800, 600, 2600, 800, 600)]
    [InlineData(5200, 1300, 2600, 2600, 650)]
    [InlineData(1000, 4000, 2000, 500, 2000)]
    [InlineData(3000, 3000, 0, 3000, 3000)]
    [InlineData(9000, 1, 3000, 3000, 1)]
    public void A_picture_larger_than_the_engine_takes_is_made_smaller_in_proportion(int width, int height, int max, int expectedWidth, int expectedHeight) =>
        Assert.Equal((expectedWidth, expectedHeight), OcrText.FitWithin(width, height, max));

    [Fact]
    public async Task Windows_recognizes_english_text_when_it_has_a_recognition_language()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only");
        var log = new ListLogger();
        var recognizer = ScreenPictures.RecognizerForPlatform(log);
        Assert.True(recognizer.IsAvailable);

        var text = await recognizer.RecognizeAsync(ScreenPictureTests.Picture("Gauge history"), TestContext.Current.CancellationToken);

        Assert.SkipWhen(text.Length == 0 && log.Messages.Any(m => m.Contains("no text recognition", StringComparison.Ordinal)), "This Windows has no text recognition language.");
        Assert.Equal("Gauge history", text);
        Assert.Equal(string.Empty, await recognizer.RecognizeAsync([1, 2, 3], TestContext.Current.CancellationToken));
    }

    [Fact]
    public void Only_mindweave_exe_can_start_at_sign_in()
    {
        Assert.Equal("\"C:\\Program Files\\Mindweave\\Mindweave.exe\"", WindowsLoginItem.Command(@"C:\Program Files\Mindweave\Mindweave.exe"));
        Assert.Null(WindowsLoginItem.Command(@"C:\Program Files\dotnet\dotnet.exe"));
        Assert.Null(WindowsLoginItem.Command(null));
        Assert.Equal(LoginItemState.NotAvailable, Item(new FakeRunKey(), @"C:\Program Files\dotnet\dotnet.exe").State);
        Assert.Equal(LoginItemState.NotAvailable, Item(new FakeRunKey(), null).Turn(true));
    }

    [Fact]
    public void Turning_it_on_writes_this_executable_and_off_removes_it()
    {
        var key = new FakeRunKey();
        var item = Item(key, @"D:\Apps\Mindweave\Mindweave.exe");
        Assert.Equal(LoginItemState.Off, item.State);

        Assert.Equal(LoginItemState.On, item.Turn(true));
        Assert.Equal("\"D:\\Apps\\Mindweave\\Mindweave.exe\"", key.Values["Mindweave"]);

        Assert.Equal(LoginItemState.Off, item.Turn(false));
        Assert.Empty(key.Values);
    }

    [Fact]
    public void An_entry_for_another_copy_is_off_and_the_users_own_switch_is_respected()
    {
        var key = new FakeRunKey();
        key.Values["Mindweave"] = "\"C:\\Old\\Mindweave.exe\"";
        var item = Item(key, @"D:\Apps\Mindweave\Mindweave.exe");
        Assert.Equal(LoginItemState.Off, item.State);

        key.Values["Mindweave"] = @"d:\apps\mindweave\Mindweave.exe";
        Assert.Equal(LoginItemState.On, item.State);

        key.Off.Add("Mindweave");
        Assert.Equal(LoginItemState.NeedsApproval, item.State);
    }

    [Fact]
    public void Each_channel_has_its_own_entry()
    {
        Assert.Equal("Mindweave", Item(new FakeRunKey(), null, "release").Name);
        Assert.Equal("Mindweave (claude-auto)", Item(new FakeRunKey(), null, "claude-auto").Name);
        Assert.Equal("Mindweave (dev)", Item(new FakeRunKey(), null, "dev").Name);
    }

    [Fact]
    public void A_key_windows_refuses_leaves_the_state_as_it_is()
    {
        var key = new FakeRunKey { Refuse = true };
        Assert.Equal(LoginItemState.Off, Item(key, @"D:\Mindweave.exe").Turn(true));
    }

    private static WindowsLoginItem Item(FakeRunKey key, string? executable, string channel = "release") =>
        new(NullLogger.Instance, key, executable, channel);

    private sealed class FakeRunKey : IRunKey
    {
        public Dictionary<string, string> Values { get; } = [];

        public HashSet<string> Off { get; } = [];

        public bool Refuse { get; init; }

        public string? Command(string name) => Values.GetValueOrDefault(name);

        public void SetCommand(string name, string command)
        {
            if (Refuse)
            {
                throw new UnauthorizedAccessException();
            }

            Values[name] = command;
        }

        public void Delete(string name) => Values.Remove(name);

        public bool TurnedOff(string name) => Off.Contains(name);
    }

    private sealed class ListLogger : ILogger
    {
        public List<string> Messages { get; } = [];

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            ArgumentNullException.ThrowIfNull(formatter);
            lock (Messages)
            {
                Messages.Add(formatter(state, exception));
            }
        }
    }
}
