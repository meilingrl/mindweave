using System.Diagnostics;
using System.Runtime.Versioning;
using Microsoft.Extensions.Logging;
using Mindweave.Application.Quotes;
using Mindweave.Core.Conversations;

namespace Mindweave.Infrastructure.Platform;

/// <summary>What the selection reader asks of Windows itself; a seam so its rules can be checked without Windows.</summary>
internal interface IWindowsDesktop
{
    ForegroundWindow? Foreground();

    string? ApplicationName(int pid);

    /// <summary>The integrity level of process <paramref name="pid"/>, or <see cref="WindowsApplications.Unknown"/> / <see cref="WindowsApplications.Denied"/>.</summary>
    int IntegrityLevel(int pid);

    bool Exists(nint window);

    bool BringToFront(nint window);
}

[SupportedOSPlatform("windows")]
internal sealed class WindowsDesktop : IWindowsDesktop
{
    public ForegroundWindow? Foreground() => WindowsNative.Foreground();

    public string? ApplicationName(int pid) => WindowsNative.ApplicationName(pid);

    public int IntegrityLevel(int pid) => WindowsNative.IntegrityLevel(pid);

    public bool Exists(nint window) => WindowsNative.Exists(window);

    public bool BringToFront(nint window) => WindowsNative.BringToFront(window);
}

/// <summary>
/// Reads the selection of the window in front on Windows (requirements §10.11.1). No permission is needed, so the reader is
/// always allowed. An application run as administrator cannot be read by Mindweave (UIPI): it is not asked, and the
/// rectangle takes over, as for an application that gives nothing. UI Automation runs on a thread of its own and is waited
/// for at most <see cref="Timeout"/>, so an application that hangs cannot hang the shortcut; while such a reading still runs,
/// the next press does not start another. An application seen for the first time is asked again for a moment when it gives
/// nothing (Chromium builds what UI Automation reads only once a client asks). Each reading logs what it got, never the text.
/// </summary>
/// <remarks>
/// When nothing can be read, the design's fallback is the rectangle (ask-anywhere.md §7). A simulated Ctrl+C with the
/// clipboard saved and restored is not used: the design set it aside, and on Windows clipboard history would see the copy.
/// The owner decides whether to add it (docs/design/ask-anywhere-windows.md, decision 3).
/// </remarks>
internal sealed partial class WindowsSelectionReader(ILogger logger, IWindowsDesktop desktop, ISelectedText selection) : ISelectionReader
{
    /// <summary>The longest a reading waits for UI Automation.</summary>
    internal TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(1.5);

    /// <summary>How long an application seen for the first time is asked again while it gives nothing, and how often.</summary>
    internal TimeSpan FirstReadWait { get; init; } = TimeSpan.FromMilliseconds(700);

    internal TimeSpan ReadPoll { get; init; } = TimeSpan.FromMilliseconds(100);

    private readonly HashSet<int> _seen = [];
    private int _busy;
    private nint _source;

    public bool IsAvailable => true;

    public bool AsksPermission => false;

    public bool IsAllowed => true;

    public void AskToAllow()
    {
    }

    public void OpenSystemSettings()
    {
    }

    /// <summary>Nothing to prepare: the first reading of a new application looks again for a moment instead.</summary>
    public void KeepReady()
    {
    }

    public SelectionReading Read()
    {
        var front = desktop.Foreground();
        if (front is null || front.ProcessId == 0 || front.ProcessId == Environment.ProcessId)
        {
            return SelectionReading.Failed(SelectionFailure.NoApplication);
        }

        _source = front.Handle;
        var name = desktop.ApplicationName(front.ProcessId);
        var from = QuoteSource.Of(name, front.Title);
        if (from is null)
        {
            return SelectionReading.Failed(SelectionFailure.NoApplication);
        }

        var theirs = desktop.IntegrityLevel(front.ProcessId);
        if (WindowsApplications.RunsAbove(desktop.IntegrityLevel(Environment.ProcessId), theirs))
        {
            LogAbove(logger, from.Application, theirs);
            return SelectionReading.Failed(SelectionFailure.NothingGiven, from);
        }

        var clock = Stopwatch.StartNew();
        var first = _seen.Add(front.ProcessId);
        var tries = 0;
        TextSelection got;
        while (true)
        {
            got = ReadWithin();
            if (got.Step == SelectionStep.Read || !first || got.Step == SelectionStep.Failed || clock.Elapsed + ReadPoll >= FirstReadWait)
            {
                break;
            }

            Thread.Sleep(ReadPoll);
            tries++;
        }

        LogRead(logger, from.Application, got.Step, got.Text?.Length ?? -1, got.FocusedProcess == front.ProcessId, first, tries, clock.ElapsedMilliseconds);
        return got.Step == SelectionStep.Read && !string.IsNullOrWhiteSpace(got.Text)
            ? SelectionReading.Of(got.Text, from)
            : SelectionReading.Failed(SelectionFailure.NothingGiven, from);
    }

    public void ReturnToSource()
    {
        if (_source != 0 && desktop.Exists(_source) && !desktop.BringToFront(_source))
        {
            LogNotReturned(logger);
        }
    }

    /// <summary>One reading on a thread of its own, waited for at most <see cref="Timeout"/>.</summary>
    private TextSelection ReadWithin()
    {
        if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0)
        {
            LogStillBusy(logger);
            return new(SelectionStep.Failed, null);
        }

        var done = new TaskCompletionSource<TextSelection>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                done.SetResult(selection.Read());
            }
#pragma warning disable CA1031 // Any failure of UI Automation or the other application is "nothing read", logged.
            catch (Exception failure)
#pragma warning restore CA1031
            {
                LogFailed(logger, failure);
                done.SetResult(new(SelectionStep.Failed, null));
            }
            finally
            {
                Volatile.Write(ref _busy, 0);
            }
        })
        {
            IsBackground = true,
            Name = "Mindweave selection reading",
        };
        if (OperatingSystem.IsWindows())
        {
            thread.SetApartmentState(ApartmentState.MTA);
        }

        thread.Start();
        if (done.Task.Wait(Timeout))
        {
            return done.Task.Result;
        }

        LogTimedOut(logger, (long)Timeout.TotalMilliseconds);
        return new(SelectionStep.Failed, null);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Not reading the selection of {Application}: it runs as administrator (integrity {Integrity}), above Mindweave")]
    private static partial void LogAbove(ILogger logger, string application, int integrity);

    [LoggerMessage(Level = LogLevel.Information, Message =
        "Read the selection of {Application}: {Step} ({Length} characters), focus in its process {SameProcess}, first time {First}, after {Tries} more tries, {Milliseconds} ms")]
    private static partial void LogRead(ILogger logger, string application, SelectionStep step, int length, bool sameProcess, bool first, int tries, long milliseconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reading the selection through UI Automation failed")]
    private static partial void LogFailed(ILogger logger, Exception failure);

    [LoggerMessage(Level = LogLevel.Warning, Message = "UI Automation did not answer within {Milliseconds} ms")]
    private static partial void LogTimedOut(ILogger logger, long milliseconds);

    [LoggerMessage(Level = LogLevel.Information, Message = "A reading of the selection still runs; this press reads nothing")]
    private static partial void LogStillBusy(ILogger logger);

    [LoggerMessage(Level = LogLevel.Information, Message = "Windows did not bring the application quoted from back to the front")]
    private static partial void LogNotReturned(ILogger logger);
}
