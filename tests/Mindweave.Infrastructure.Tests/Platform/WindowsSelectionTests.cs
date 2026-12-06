using System.Reflection;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Application.Quotes;
using Mindweave.Core.Conversations;
using Mindweave.Infrastructure.Platform;

namespace Mindweave.Infrastructure.Tests.Platform;

/// <summary>
/// Reading the selection on Windows (requirements §10.11.1, Windows trial): which application a quote comes from, the
/// application run as administrator, waiting for UI Automation, and giving the focus back. Windows and UI Automation are
/// faked; which real applications answer is the hand test's.
/// </summary>
public sealed class WindowsSelectionTests
{
    private const int Medium = 0x2000;
    private const int High = 0x3000;
    private const int Edge = 4242;
    private static readonly nint EdgeWindow = 0x1234;

    [Fact]
    public void The_selection_comes_with_the_application_and_window_it_came_from()
    {
        var desktop = new FakeDesktop();
        var text = new FakeText(new TextSelection(SelectionStep.Read, "轨距是两条钢轨之间的距离。", Edge));
        var reader = Reader(desktop, text);

        var reading = reader.Read();

        Assert.Null(reading.Failure);
        Assert.Equal("轨距是两条钢轨之间的距离。", reading.Text);
        Assert.Equal(new QuoteSource("Microsoft Edge", "Track gauge - Wikipedia"), reading.From);
    }

    [Fact]
    public void Nothing_in_front_or_mindweave_itself_or_an_application_without_a_name_is_no_application()
    {
        var text = new FakeText(new TextSelection(SelectionStep.Read, "x", 1));
        Assert.Equal(SelectionFailure.NoApplication, Reader(new FakeDesktop { Front = null }, text).Read().Failure);
        Assert.Equal(SelectionFailure.NoApplication, Reader(new FakeDesktop { Front = new(1, Environment.ProcessId, "Mindweave") }, text).Read().Failure);
        Assert.Equal(SelectionFailure.NoApplication, Reader(new FakeDesktop { Name = null }, text).Read().Failure);
        Assert.Equal(0, text.Reads);
    }

    [Fact]
    public void An_application_run_as_administrator_is_not_asked_and_the_rectangle_takes_over()
    {
        var desktop = new FakeDesktop { Theirs = High };
        var text = new FakeText(new TextSelection(SelectionStep.Read, "secret", Edge));

        var reading = Reader(desktop, text).Read();

        Assert.Equal(SelectionFailure.NothingGiven, reading.Failure);
        Assert.Equal("Microsoft Edge", reading.From!.Application);
        Assert.Equal(0, text.Reads);
    }

    [Fact]
    public void An_application_whose_level_windows_refuses_counts_as_above_and_one_it_cannot_read_does_not()
    {
        Assert.True(WindowsApplications.RunsAbove(Medium, High));
        Assert.True(WindowsApplications.RunsAbove(Medium, WindowsApplications.Denied));
        Assert.False(WindowsApplications.RunsAbove(High, WindowsApplications.Denied));
        Assert.False(WindowsApplications.RunsAbove(Medium, Medium));
        Assert.False(WindowsApplications.RunsAbove(High, Medium));
        Assert.False(WindowsApplications.RunsAbove(Medium, WindowsApplications.Unknown));
        Assert.False(WindowsApplications.RunsAbove(WindowsApplications.Unknown, High));
    }

    [Fact]
    public void An_application_that_gives_nothing_is_nothing_given()
    {
        foreach (var step in new[] { SelectionStep.NoFocus, SelectionStep.NoTextPattern, SelectionStep.Empty, SelectionStep.Failed })
        {
            var reading = Reader(new FakeDesktop(), new FakeText(new TextSelection(step, null))).Read();
            Assert.Equal(SelectionFailure.NothingGiven, reading.Failure);
            Assert.NotNull(reading.From);
        }

        Assert.Equal(SelectionFailure.NothingGiven, Reader(new FakeDesktop(), new FakeText(new TextSelection(SelectionStep.Read, "  \n "))).Read().Failure);
    }

    [Fact]
    public void An_application_seen_for_the_first_time_is_asked_again_for_a_moment_and_later_once()
    {
        var text = new FakeText(new TextSelection(SelectionStep.NoTextPattern, null), new TextSelection(SelectionStep.Read, "ready now", Edge));
        var reader = Reader(new FakeDesktop(), text);

        Assert.Equal("ready now", reader.Read().Text);
        Assert.Equal(2, text.Reads);

        text.Answer(new TextSelection(SelectionStep.Empty, null), new TextSelection(SelectionStep.Read, "too late", Edge));
        Assert.Equal(SelectionFailure.NothingGiven, reader.Read().Failure);
        Assert.Equal(3, text.Reads);
    }

    [Fact]
    public void A_first_reading_that_failed_is_not_asked_again()
    {
        var text = new FakeText(new TextSelection(SelectionStep.Failed, null), new TextSelection(SelectionStep.Read, "x", Edge));

        Assert.Equal(SelectionFailure.NothingGiven, Reader(new FakeDesktop(), text).Read().Failure);
        Assert.Equal(1, text.Reads);
    }

    [Fact]
    public void An_application_that_hangs_gives_nothing_in_time_and_the_next_press_does_not_ask_it_again()
    {
        using var release = new ManualResetEventSlim();
        var text = new FakeText(new TextSelection(SelectionStep.Read, "late", Edge)) { Block = release };
        var reader = Reader(new FakeDesktop(), text, timeout: TimeSpan.FromMilliseconds(100));

        var first = reader.Read();
        var second = reader.Read();

        Assert.Equal(SelectionFailure.NothingGiven, first.Failure);
        Assert.Equal(SelectionFailure.NothingGiven, second.Failure);
        Assert.Equal(1, text.Reads);
        release.Set();
    }

    [Fact]
    public void A_failure_of_ui_automation_is_nothing_given()
    {
        var text = new FakeText(new TextSelection(SelectionStep.Read, "x")) { Throw = new InvalidCastException("No such interface supported") };

        Assert.Equal(SelectionFailure.NothingGiven, Reader(new FakeDesktop(), text).Read().Failure);
    }

    [Fact]
    public void The_focus_goes_back_to_the_window_read_from_while_it_exists()
    {
        var desktop = new FakeDesktop();
        var reader = Reader(desktop, new FakeText(new TextSelection(SelectionStep.Read, "x", Edge)));

        reader.ReturnToSource();
        Assert.Empty(desktop.BroughtToFront);

        _ = reader.Read();
        reader.ReturnToSource();
        Assert.Equal([EdgeWindow], desktop.BroughtToFront);

        desktop.Closed = true;
        reader.ReturnToSource();
        Assert.Single(desktop.BroughtToFront);
    }

    [Fact]
    public void Windows_needs_no_permission()
    {
        var reader = Reader(new FakeDesktop(), new FakeText());
        Assert.True(reader.IsAvailable);
        Assert.True(reader.IsAllowed);
    }

    [Theory]
    [InlineData("Microsoft Edge", "Microsoft Edge", @"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe", "Microsoft Edge")]
    [InlineData("  ", "Notepad++", @"C:\Program Files\Notepad++\notepad++.exe", "Notepad++")]
    [InlineData("Application", null, @"C:\Tools\viewer.exe", "viewer")]
    [InlineData(null, null, @"C:\Windows\System32\notepad.exe", "notepad")]
    [InlineData(null, null, null, null)]
    public void An_application_is_named_by_its_description_then_product_then_file(string? description, string? product, string? path, string? name) =>
        Assert.Equal(name, WindowsApplications.Name(description, product, path));

    /// <summary>
    /// The source-generated COM interfaces declare their methods in vtable order; a slot that moved would call the wrong
    /// method of UI Automation. The order is UIAutomationClient.h's, checked against Microsoft's interop assembly on 2026-12-06.
    /// </summary>
    [Theory]
    [InlineData(typeof(IUIAutomation), nameof(IUIAutomation.GetFocusedElement), 8)]
    [InlineData(typeof(IUIAutomation), nameof(IUIAutomation.GetControlViewWalker), 14)]
    [InlineData(typeof(IUIAutomationElement), nameof(IUIAutomationElement.GetCurrentPatternAs), 14)]
    [InlineData(typeof(IUIAutomationElement), nameof(IUIAutomationElement.GetCurrentProcessId), 20)]
    [InlineData(typeof(IUIAutomationTreeWalker), nameof(IUIAutomationTreeWalker.GetParentElement), 3)]
    [InlineData(typeof(IUIAutomationTextPattern), nameof(IUIAutomationTextPattern.GetSelection), 5)]
    [InlineData(typeof(IUIAutomationTextRangeArray), nameof(IUIAutomationTextRangeArray.GetLength), 3)]
    [InlineData(typeof(IUIAutomationTextRangeArray), nameof(IUIAutomationTextRangeArray.GetElement), 4)]
    [InlineData(typeof(IUIAutomationTextRange), nameof(IUIAutomationTextRange.GetText), 12)]
    public void Each_ui_automation_method_used_sits_in_its_vtable_slot(Type type, string method, int slot)
    {
        var methods = type.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .OrderBy(m => m.MetadataToken)
            .Select(m => m.Name)
            .ToList();

        // Slots 0 to 2 are IUnknown's.
        Assert.Equal(slot, methods.IndexOf(method) + 3);
    }

    [Theory]
    [InlineData(typeof(IUIAutomation), "30CBE57D-D9D0-452A-AB13-7AC5AC4825EE")]
    [InlineData(typeof(IUIAutomationElement), "D22108AA-8AC5-49A5-837B-37BBB3D7591E")]
    [InlineData(typeof(IUIAutomationTreeWalker), "4042C624-389C-4AFC-A630-9DF854A541FC")]
    [InlineData(typeof(IUIAutomationTextPattern), "32EBA289-3583-42C9-9C59-3B6D9A1E9B6A")]
    [InlineData(typeof(IUIAutomationTextRangeArray), "CE4AE76A-E717-4C98-81EA-47371D028EB6")]
    [InlineData(typeof(IUIAutomationTextRange), "A543CC6A-F4AE-494B-8239-C814481187A8")]
    public void Each_ui_automation_interface_has_its_identifier(Type type, string iid) =>
        Assert.Equal(Guid.Parse(iid), type.GetCustomAttribute<GuidAttribute>() is { } guid ? Guid.Parse(guid.Value) : Guid.Empty);

    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void Windows_ui_automation_answers_without_failing()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only");
        var got = default(TextSelection);
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                got = new WindowsUiAutomationText().Read();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(10)));

        // A test run's console or runner may or may not have a focused element with text, and a session without a desktop
        // may refuse UI Automation (a COM error). An interface that does not cast or a crash means a wrong identifier or slot.
        Assert.True(failure is null or COMException, failure?.ToString());
        Assert.True(Enum.IsDefined(got.Step));
    }

    [Fact]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void Windows_names_and_levels_this_process()
    {
        Assert.SkipUnless(OperatingSystem.IsWindows(), "Windows only");
        Assert.False(string.IsNullOrWhiteSpace(WindowsNative.ApplicationName(Environment.ProcessId)));
        var level = WindowsNative.IntegrityLevel(Environment.ProcessId);
        Assert.True(level >= 0x1000, $"integrity {level:X}");
        Assert.False(WindowsApplications.RunsAbove(level, level));
    }

    private static WindowsSelectionReader Reader(FakeDesktop desktop, FakeText text, TimeSpan? timeout = null) =>
        new(NullLogger.Instance, desktop, text)
        {
            Timeout = timeout ?? TimeSpan.FromSeconds(5),
            FirstReadWait = TimeSpan.FromSeconds(2),
            ReadPoll = TimeSpan.FromMilliseconds(1),
        };

    private sealed class FakeDesktop : IWindowsDesktop
    {
        public ForegroundWindow? Front { get; set; } = new(EdgeWindow, Edge, "Track gauge - Wikipedia");

        public string? Name { get; set; } = "Microsoft Edge";

        public int Theirs { get; set; } = Medium;

        public bool Closed { get; set; }

        public List<nint> BroughtToFront { get; } = [];

        public ForegroundWindow? Foreground() => Front;

        public string? ApplicationName(int pid) => Name;

        public int IntegrityLevel(int pid) => pid == Environment.ProcessId ? Medium : Theirs;

        public bool Exists(nint window) => !Closed;

        public bool BringToFront(nint window)
        {
            BroughtToFront.Add(window);
            return true;
        }
    }

    private sealed class FakeText(params TextSelection[] answers) : ISelectedText
    {
        private readonly Queue<TextSelection> _answers = new(answers);
        private int _reads;

        public int Reads => Volatile.Read(ref _reads);

        public ManualResetEventSlim? Block { get; init; }

        public Exception? Throw { get; init; }

        public void Answer(params TextSelection[] answers)
        {
            _answers.Clear();
            foreach (var answer in answers)
            {
                _answers.Enqueue(answer);
            }
        }

        public TextSelection Read()
        {
            Interlocked.Increment(ref _reads);
            Block?.Wait(TimeSpan.FromSeconds(10));
            if (Throw is not null)
            {
                throw Throw;
            }

            return _answers.Count > 1 ? _answers.Dequeue() : _answers.Count == 1 ? _answers.Peek() : new(SelectionStep.NoFocus, null);
        }
    }
}
