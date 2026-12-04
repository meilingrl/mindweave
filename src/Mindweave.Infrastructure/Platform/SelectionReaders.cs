using System.Diagnostics;
using Microsoft.Extensions.Logging;
using Mindweave.Application.Quotes;
using Mindweave.Core.Conversations;

namespace Mindweave.Infrastructure.Platform;

/// <summary>The selection reader of the platform Mindweave runs on (requirements §10.11.1: macOS first).</summary>
public static class SelectionReaders
{
    public static ISelectionReader ForPlatform(ILogger logger) => OperatingSystem.IsMacOS() ? new MacSelectionReader(logger) : new NoSelectionReader();

    private sealed class NoSelectionReader : ISelectionReader
    {
        public bool IsAvailable => false;

        public bool IsAllowed => false;

        public void AskToAllow()
        {
        }

        public void OpenSystemSettings()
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
/// applications build their accessibility tree only when asked, so they are asked first. Each call to the other application
/// waits at most <see cref="Timeout"/>, so an application that hangs cannot hang the shortcut. Each reading logs what the
/// system answered (the accessibility error of each step and the length of what came back, never the text), so an
/// application that gives nothing can be told apart from one that is slow or a permission that is not in force.
/// </summary>
internal sealed partial class MacSelectionReader(ILogger logger) : ISelectionReader
{
    private const float Timeout = 1f;

    /// <summary>The accessibility error for an attribute that has no value now (kAXErrorNoValue).</summary>
    private const int NoValue = -25212;

    /// <summary>
    /// How long to wait for the focused element of an application that has just been asked to build its accessibility
    /// tree (Electron: Typora, Claude, VS Code), and how often to look: the first look comes before the tree exists.
    /// </summary>
    private static readonly TimeSpan FocusWait = TimeSpan.FromMilliseconds(500);

    private static readonly TimeSpan FocusPoll = TimeSpan.FromMilliseconds(50);
    private readonly ILogger _logger = logger;
    private int _sourcePid;

    public bool IsAvailable => true;

    public bool IsAllowed => MacNative.IsTrusted();

    public void AskToAllow() => MacNative.AskForTrust();

    public void OpenSystemSettings() =>
        Process.Start(new ProcessStartInfo("open", "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility") { UseShellExecute = false })?.Dispose();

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
        var trace = new Trace();
        var app = MacNative.CreateApplicationElement(pid, Timeout);
        try
        {
            // Electron (and Chromium when asked this way) builds its accessibility tree only for an assistive application.
            MacNative.SetTrue(app, "AXManualAccessibility");
            var window = MacNative.CopyAttribute(app, "AXFocusedWindow", out trace.Window);
            var title = MacNative.CopyString(window, "AXTitle");
            MacNative.Release(window);

            var from = QuoteSource.Of(name, title);
            if (from is null)
            {
                LogRead(_logger, name, trace.Window, trace.Focused, trace.FocusTries, trace.Selected, trace.SelectedLength, trace.Range, trace.Marked, trace.MarkedLength, clock.ElapsedMilliseconds);
                return SelectionReading.Failed(SelectionFailure.NoApplication);
            }

            var text = SelectedText(app, trace);
            LogRead(_logger, name, trace.Window, trace.Focused, trace.FocusTries, trace.Selected, trace.SelectedLength, trace.Range, trace.Marked, trace.MarkedLength, clock.ElapsedMilliseconds);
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

    private static string? SelectedText(nint app, Trace trace)
    {
        var focused = MacNative.CopyAttribute(app, "AXFocusedUIElement", out trace.Focused);
        var waited = Stopwatch.StartNew();
        while (focused == 0 && trace.Focused == NoValue && waited.Elapsed < FocusWait)
        {
            Thread.Sleep(FocusPoll);
            trace.FocusTries++;
            focused = MacNative.CopyAttribute(app, "AXFocusedUIElement", out trace.Focused);
        }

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

    /// <summary>What each step of a reading got: the accessibility error (0 worked) and the length of the text (-1 none).</summary>
    private sealed class Trace
    {
        public int Window;
        public int Focused = MacNative.NoElement;
        public int FocusTries;
        public int Selected = MacNative.NoElement;
        public int SelectedLength = -1;
        public int Range = MacNative.NoElement;
        public int Marked = MacNative.NoElement;
        public int MarkedLength = -1;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Reading the selection of {Application}: the accessibility permission is not in force")]
    private static partial void LogNotTrusted(ILogger logger, string? application);

    [LoggerMessage(Level = LogLevel.Information, Message =
        "Read the selection of {Application}: window {Window}, focused element {Focused} after {FocusTries} more tries, selected text {Selected} ({SelectedLength} characters), marker range {Range}, its text {Marked} ({MarkedLength} characters), {Milliseconds} ms")]
    private static partial void LogRead(ILogger logger, string? application, int window, int focused, int focusTries, int selected, int selectedLength, int range, int marked, int markedLength, long milliseconds);
}
