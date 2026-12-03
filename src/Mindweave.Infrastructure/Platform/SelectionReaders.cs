using System.Diagnostics;
using Mindweave.Application.Quotes;
using Mindweave.Core.Conversations;

namespace Mindweave.Infrastructure.Platform;

/// <summary>The selection reader of the platform Mindweave runs on (requirements §10.11.1: macOS first).</summary>
public static class SelectionReaders
{
    public static ISelectionReader ForPlatform() => OperatingSystem.IsMacOS() ? new MacSelectionReader() : new NoSelectionReader();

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
/// waits at most <see cref="Timeout"/>, so an application that hangs cannot hang the shortcut.
/// </summary>
internal sealed class MacSelectionReader : ISelectionReader
{
    private const float Timeout = 0.5f;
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
            return SelectionReading.Failed(SelectionFailure.NotAllowed, QuoteSource.Of(name, null));
        }

        var app = MacNative.CreateApplicationElement(pid, Timeout);
        try
        {
            // Electron (and Chromium when asked this way) builds its accessibility tree only for an assistive application.
            MacNative.SetTrue(app, "AXManualAccessibility");
            var window = MacNative.CopyAttribute(app, "AXFocusedWindow");
            var title = MacNative.CopyString(window, "AXTitle");
            MacNative.Release(window);

            var from = QuoteSource.Of(name, title);
            if (from is null)
            {
                return SelectionReading.Failed(SelectionFailure.NoApplication);
            }

            var text = SelectedText(app);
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

    private static string? SelectedText(nint app)
    {
        var focused = MacNative.CopyAttribute(app, "AXFocusedUIElement");
        try
        {
            var text = MacNative.CopyString(focused, "AXSelectedText");
            if (!string.IsNullOrWhiteSpace(text))
            {
                return text;
            }

            // A web view keeps its selection as a range of text markers.
            var range = MacNative.CopyAttribute(focused, "AXSelectedTextMarkerRange");
            try
            {
                return MacNative.CopyParameterizedString(focused, "AXStringForTextMarkerRange", range);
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
}
