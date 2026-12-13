using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Mindweave.Application.Quotes;
using Mindweave.Core.Conversations;

namespace Mindweave.Infrastructure.Platform;

/// <summary>The selection reader of the platform Mindweave runs on (requirements §10.11.1: macOS first; Windows on trial).</summary>
public static class SelectionReaders
{
    public static ISelectionReader ForPlatform(ILogger logger) =>
        OperatingSystem.IsMacOS() ? new MacSelectionReader(logger)
        : OperatingSystem.IsWindows() ? new WindowsSelectionReader(logger, new WindowsDesktop(), new WindowsUiAutomationText())
        : new NoSelectionReader();

    private sealed class NoSelectionReader : ISelectionReader
    {
        public bool IsAvailable => false;

        public bool AsksPermission => false;

        public bool IsAllowed => false;

        public void AskToAllow()
        {
        }

        public void OpenSystemSettings()
        {
        }

        public void KeepReady()
        {
        }

        public SelectionReading Read() => SelectionReading.Failed(SelectionFailure.NotAllowed);

        public void ReturnToSource()
        {
        }
    }
}

/// <summary>
/// Reads the selection of the application in front through the accessibility API. A text field or text view gives it as
/// <c>AXSelectedText</c>; a web view (Safari, Mail) as a text-marker range read back as a string. Chromium and Electron
/// applications build their accessibility tree only when asked, which takes them a moment, so each application is asked as
/// it comes to the front (<see cref="KeepReady"/>), and a reading that finds a value not there yet looks again for a moment.
/// Each call to the other application waits at most <see cref="Timeout"/>, so an application that hangs cannot hang the
/// shortcut. Each reading logs what the system answered (the accessibility error of each step and the length of what came
/// back, never the text), so an application that gives nothing can be told apart from one that is slow or a permission that
/// is not in force.
/// </summary>
internal sealed partial class MacSelectionReader(ILogger logger) : ISelectionReader, IDisposable
{
    private const float Timeout = 1f;

    /// <summary>How long getting an application ready may wait for it: it runs in the background, so less than a reading.</summary>
    private const float ReadyTimeout = 0.25f;

    /// <summary>The accessibility error for an attribute that has no value now (kAXErrorNoValue).</summary>
    private const int NoValue = -25212;

    /// <summary>
    /// How long a reading looks again while a value is not there yet (the focused element, the selection, or an empty one),
    /// and how often: an application asked for the first time answers before it has built what the system reads. An
    /// application that does not have the value at all answers with another error and is not asked again.
    /// </summary>
    private static readonly TimeSpan ReadWait = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan ReadPoll = TimeSpan.FromMilliseconds(50);

    /// <summary>How often the application in front is checked, to get a newly front one ready.</summary>
    private static readonly TimeSpan FrontCheck = TimeSpan.FromMilliseconds(500);

    private readonly ILogger _logger = logger;
    private readonly Lock _readyLock = new();
    private Timer? _front;
    private nint _systemWide;
    private Prepared? _ready;
    private int _sourcePid;

    public bool IsAvailable => true;

    public bool AsksPermission => true;

    public bool IsAllowed => MacNative.IsTrusted();

    public void AskToAllow() => MacNative.AskForTrust();

    public void OpenSystemSettings() =>
        Process.Start(new ProcessStartInfo("open", "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility") { UseShellExecute = false })?.Dispose();

    public void KeepReady()
    {
        lock (_readyLock)
        {
            _front ??= new Timer(_ => ReadyFront(), null, TimeSpan.Zero, FrontCheck);
        }
    }

    public SelectionReading Read()
    {
        var (pid, name) = MacNative.FrontApplication();
        if (pid == 0 || pid == Environment.ProcessId)
        {
            return SelectionReading.Failed(SelectionFailure.NoApplication);
        }

        _sourcePid = pid;
        if (!MacNative.IsTrusted())
        {
            LogNotTrusted(_logger, name);
            return SelectionReading.Failed(SelectionFailure.NotAllowed, QuoteSource.Of(name, null));
        }

        var clock = Stopwatch.StartNew();
        var trace = new Trace { ReadySince = ReadySince(pid) };
        var app = MacNative.CreateApplicationElement(pid, Timeout);
        try
        {
            MakeReady(app);
            var window = MacNative.CopyAttribute(app, "AXFocusedWindow", out trace.Window);
            var title = MacNative.CopyString(window, "AXTitle");
            MacNative.Release(window);

            var from = QuoteSource.Of(name, title);
            if (from is null)
            {
                Log(name, trace, clock);
                return SelectionReading.Failed(SelectionFailure.NoApplication);
            }

            var text = SelectedText(app, trace);
            Log(name, trace, clock);
            return string.IsNullOrWhiteSpace(text) ? SelectionReading.Failed(SelectionFailure.NothingGiven, from) : SelectionReading.Of(text, from);
        }
        finally
        {
            MacNative.Release(app);
        }
    }

    public void ReturnToSource()
    {
        if (_sourcePid != 0)
        {
            MacNative.Activate(_sourcePid);
        }
    }

    public void Dispose()
    {
        lock (_readyLock)
        {
            _front?.Dispose();
            _front = null;
            MacNative.Release(_systemWide);
            _systemWide = 0;
        }
    }

    /// <summary>Electron (and Chromium when asked this way) builds its accessibility tree only for an assistive application.</summary>
    private static void MakeReady(nint app)
    {
        MacNative.SetTrue(app, "AXManualAccessibility");

        // The first question also gets a native application started on what it answers.
        MacNative.Release(MacNative.CopyAttribute(app, "AXFocusedUIElement"));
    }

    /// <summary>Gets the application in front ready when it is not the one made ready last. Runs on a timer thread.</summary>
    private void ReadyFront()
    {
        if (!_readyLock.TryEnter())
        {
            return;
        }

        try
        {
            if (_front is null || !MacNative.IsTrusted())
            {
                return;
            }

            if (_systemWide == 0)
            {
                _systemWide = MacNative.CreateSystemWideElement();
                MacNative.SetTimeout(_systemWide, ReadyTimeout);
            }

            var app = MacNative.CopyAttribute(_systemWide, "AXFocusedApplication");
            try
            {
                var pid = MacNative.ProcessOf(app);
                if (pid == 0 || pid == Volatile.Read(ref _ready)?.Pid || pid == Environment.ProcessId)
                {
                    return;
                }

                MacNative.SetTimeout(app, ReadyTimeout);
                MakeReady(app);
                Volatile.Write(ref _ready, new Prepared(pid, Stopwatch.GetTimestamp()));
            }
            finally
            {
                MacNative.Release(app);
            }
        }
#pragma warning disable CA1031 // Getting ready is a help: if it fails, the reading asks the application itself, as before.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            LogReadyFailed(_logger, ex);
        }
        finally
        {
            _readyLock.Exit();
        }
    }

    /// <summary>How long ago the application of <paramref name="pid"/> was made ready on coming to the front; -1 when it was not.</summary>
    private long ReadySince(int pid) =>
        Volatile.Read(ref _ready) is { } ready && ready.Pid == pid ? (long)Stopwatch.GetElapsedTime(ready.At).TotalMilliseconds : -1;

    /// <summary>The application made ready last, and when (a <see cref="Stopwatch"/> timestamp).</summary>
    private sealed record Prepared(int Pid, long At);

    private static string? SelectedText(nint app, Trace trace)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            var text = TrySelectedText(app, trace);
            if (!string.IsNullOrWhiteSpace(text) || !trace.NotThereYet || waited.Elapsed >= ReadWait)
            {
                return text;
            }

            Thread.Sleep(ReadPoll);
            trace.Tries++;
        }
    }

    private static string? TrySelectedText(nint app, Trace trace)
    {
        trace.Clear();
        var focused = MacNative.CopyAttribute(app, "AXFocusedUIElement", out trace.Focused);
        try
        {
            var value = MacNative.CopyAttribute(focused, "AXSelectedText", out trace.Selected);
            string? text;
            try
            {
                text = MacNative.StringOf(value);
            }
            finally
            {
                MacNative.Release(value);
            }

            trace.SelectedLength = text?.Length ?? -1;
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text;
            }

            // A web view keeps its selection as a range of text markers.
            var range = MacNative.CopyAttribute(focused, "AXSelectedTextMarkerRange", out trace.Range);
            try
            {
                var marked = MacNative.CopyParameterizedString(focused, "AXStringForTextMarkerRange", range, out trace.Marked);
                trace.MarkedLength = marked?.Length ?? -1;
                return marked;
            }
            finally
            {
                MacNative.Release(range);
            }
        }
        finally
        {
            MacNative.Release(focused);
        }
    }

    private void Log(string? name, Trace trace, Stopwatch clock) =>
        LogRead(_logger, name, trace.ReadySince, trace.Window, trace.Focused, trace.Selected, trace.SelectedLength, trace.Range, trace.Marked, trace.MarkedLength, trace.Tries, clock.ElapsedMilliseconds);

    /// <summary>What each step of a reading got: the accessibility error (0 worked) and the length of the text (-1 none).</summary>
    private sealed class Trace
    {
        public long ReadySince = -1;
        public int Window;
        public int Focused = MacNative.NoElement;
        public int Tries;
        public int Selected = MacNative.NoElement;
        public int SelectedLength = -1;
        public int Range = MacNative.NoElement;
        public int Marked = MacNative.NoElement;
        public int MarkedLength = -1;

        /// <summary>
        /// Whether a step found its value missing for now, or the selection empty, rather than unsupported: an application
        /// that has not finished building what the system reads answers that way at first.
        /// </summary>
        public bool NotThereYet =>
            Focused == NoValue || Selected == NoValue || Range == NoValue || SelectedLength == 0 || MarkedLength == 0;

        public void Clear()
        {
            Focused = Selected = Range = Marked = MacNative.NoElement;
            SelectedLength = MarkedLength = -1;
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Reading the selection of {Application}: the accessibility permission is not in force")]
    private static partial void LogNotTrusted(ILogger logger, string? application);

    [LoggerMessage(Level = LogLevel.Information, Message =
        "Read the selection of {Application} (made ready {ReadyMilliseconds} ms before): window {Window}, focused element {Focused}, selected text {Selected} ({SelectedLength} characters), marker range {Range}, its text {Marked} ({MarkedLength} characters), after {Tries} more tries, {Milliseconds} ms")]
    private static partial void LogRead(ILogger logger, string? application, long readyMilliseconds, int window, int focused, int selected, int selectedLength, int range, int marked, int markedLength, int tries, long milliseconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Getting the application in front ready to give its selection failed")]
    private static partial void LogReadyFailed(ILogger logger, Exception exception);
}
