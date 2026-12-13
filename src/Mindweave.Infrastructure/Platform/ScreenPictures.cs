using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;
using Mindweave.Application.Quotes;

namespace Mindweave.Infrastructure.Platform;

/// <summary>
/// The screen capture and text recognition of the platform Mindweave runs on (requirements §10.11.1: macOS first; Windows on
/// trial). On Windows the rectangle is Mindweave's own overlay, which the desktop application provides, so here it is not
/// available.
/// </summary>
public static class ScreenPictures
{
    public static IScreenCapture CaptureForPlatform(ILogger logger) => OperatingSystem.IsMacOS() ? new MacScreenCapture(logger) : new NoScreenCapture();

    public static ITextRecognizer RecognizerForPlatform(ILogger logger) =>
        OperatingSystem.IsMacOS() ? new MacTextRecognizer(logger)
        : OperatingSystem.IsWindows() ? new WindowsTextRecognizer(logger)
        : new NoTextRecognizer();

    private sealed class NoScreenCapture : IScreenCapture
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

        public Task<ScreenCapture> CaptureAsync(CancellationToken cancellationToken) => Task.FromResult(ScreenCapture.Failed(CaptureFailure.Failed));
    }

    private sealed class NoTextRecognizer : ITextRecognizer
    {
        public bool IsAvailable => false;

        public Task<string> RecognizeAsync(byte[] png, CancellationToken cancellationToken) => Task.FromResult(string.Empty);
    }
}

/// <summary>
/// Takes the picture with the system's own tool, <c>screencapture -i -o</c> (D-058, owner: macOS's own): the crosshair and
/// dimming the user knows from ⇧⌘4, Space for a whole window (without its shadow), Esc to leave, no sound. The picture goes through a file of its own in the temporary folder, removed at once.
/// </summary>
internal sealed partial class MacScreenCapture(ILogger logger) : IScreenCapture
{
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";

    public bool IsAvailable => true;

    public bool AsksPermission => true;

    public bool IsAllowed => CGPreflightScreenCaptureAccess();

    public void AskToAllow() => _ = CGRequestScreenCaptureAccess();

    public void OpenSystemSettings() =>
        Process.Start(new ProcessStartInfo("open", "x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture") { UseShellExecute = false })?.Dispose();

    public async Task<ScreenCapture> CaptureAsync(CancellationToken cancellationToken)
    {
        if (!IsAllowed)
        {
            return ScreenCapture.Failed(CaptureFailure.NotAllowed);
        }

        var file = Path.Combine(Path.GetTempPath(), "mindweave-capture-" + Guid.NewGuid().ToString("N") + ".png");
        try
        {
            var start = new ProcessStartInfo("/usr/sbin/screencapture") { UseShellExecute = false };
            foreach (var argument in new[] { "-i", "-o", "-x", file })
            {
                start.ArgumentList.Add(argument);
            }

            using var process = Process.Start(start);
            if (process is null)
            {
                return ScreenCapture.Failed(CaptureFailure.Failed);
            }

            try
            {
                await process.WaitForExitAsync(cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                process.Kill();
                throw;
            }

            // Esc leaves no file; the tool's exit code says little more.
            if (!File.Exists(file))
            {
                LogLeft(logger, process.ExitCode);
                return ScreenCapture.Failed(CaptureFailure.Cancelled);
            }

            var png = await File.ReadAllBytesAsync(file, cancellationToken).ConfigureAwait(false);
            LogTaken(logger, png.Length);
            return png.Length == 0 ? ScreenCapture.Failed(CaptureFailure.Failed) : ScreenCapture.Of(png);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception)
        {
            LogFailed(logger, failure);
            return ScreenCapture.Failed(CaptureFailure.Failed);
        }
        finally
        {
            try
            {
                File.Delete(file);
            }
            catch (IOException)
            {
            }
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "The screen picture was left without a rectangle (exit code {ExitCode})")]
    private static partial void LogLeft(ILogger logger, int exitCode);

    [LoggerMessage(Level = LogLevel.Information, Message = "A screen picture was taken ({Bytes} bytes)")]
    private static partial void LogTaken(ILogger logger, int bytes);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The system's screenshot tool could not be run")]
    private static partial void LogFailed(ILogger logger, Exception failure);

    [LibraryImport(CoreGraphics)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool CGPreflightScreenCaptureAccess();

    [LibraryImport(CoreGraphics)]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool CGRequestScreenCaptureAccess();
}

/// <summary>
/// Recognizes text with the system's Vision framework (<c>VNRecognizeTextRequest</c>, accurate, Simplified Chinese and English,
/// with language correction), on a thread of its own and inside an autorelease pool. Only object and integer results are asked
/// of Objective-C, never structures.
/// </summary>
internal sealed partial class MacTextRecognizer(ILogger logger) : ITextRecognizer
{
    private const string ObjC = "/usr/lib/libobjc.A.dylib";
    private const string Vision = "/System/Library/Frameworks/Vision.framework/Vision";
    private static readonly string[] Languages = ["zh-Hans", "en-US"];

    public bool IsAvailable => true;

    public Task<string> RecognizeAsync(byte[] png, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(png);
        return png.Length == 0 ? Task.FromResult(string.Empty) : Task.Run(() => Recognize(png), cancellationToken);
    }

    private string Recognize(byte[] png)
    {
        var started = Stopwatch.GetTimestamp();
        _ = NativeLibrary.Load(Vision);
        var pool = objc_autoreleasePoolPush();
        try
        {
            var data = DataOf(png);
            var handler = Send(Send(Class("VNImageRequestHandler"), "alloc"), "initWithData:options:", data, Send(Class("NSDictionary"), "dictionary"));
            var request = Send(Send(Class("VNRecognizeTextRequest"), "alloc"), "init");
            try
            {
                if (handler == 0 || request == 0)
                {
                    return string.Empty;
                }

                SendLong(request, "setRecognitionLevel:", 0); // VNRequestTextRecognitionLevelAccurate
                SendBool(request, "setUsesLanguageCorrection:", true);
                SendVoid(request, "setRecognitionLanguages:", ArrayOf([.. Languages.Select(StringOf)]));
                if (!SendPerform(handler, sel_registerName("performRequests:error:"), ArrayOf([request]), out _))
                {
                    LogNotRecognized(logger);
                    return string.Empty;
                }

                var results = Send(request, "results");
                var count = results == 0 ? 0 : (long)SendCount(results, sel_registerName("count"));
                var lines = new List<string>();
                for (var i = 0; i < count; i++)
                {
                    var observation = SendIndex(results, sel_registerName("objectAtIndex:"), (nuint)i);
                    var candidates = SendIndex(observation, sel_registerName("topCandidates:"), 1);
                    if (candidates != 0 && SendCount(candidates, sel_registerName("count")) > 0)
                    {
                        var text = ManagedOf(Send(SendIndex(candidates, sel_registerName("objectAtIndex:"), 0), "string"));
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            lines.Add(text.Trim());
                        }
                    }
                }

                var milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
                LogRecognized(logger, lines.Count, milliseconds);
                return string.Join('\n', lines);
            }
            finally
            {
                SendVoid(handler, "release");
                SendVoid(request, "release");
            }
        }
        finally
        {
            objc_autoreleasePoolPop(pool);
        }
    }

    private static unsafe nint DataOf(byte[] bytes)
    {
        fixed (byte* start = bytes)
        {
            return SendBytes(Class("NSData"), sel_registerName("dataWithBytes:length:"), (nint)start, (nuint)bytes.Length);
        }
    }

    private static unsafe nint ArrayOf(nint[] items)
    {
        fixed (nint* start = items)
        {
            return SendBytes(Class("NSArray"), sel_registerName("arrayWithObjects:count:"), (nint)start, (nuint)items.Length);
        }
    }

    private static nint StringOf(string value) => SendUtf8(Class("NSString"), sel_registerName("stringWithUTF8String:"), value);

    private static string? ManagedOf(nint value) => value == 0 ? null : Marshal.PtrToStringUTF8(Send(value, "UTF8String"));

    private static nint Class(string name) => objc_getClass(name);

    private static nint Send(nint receiver, string selector) => receiver == 0 ? 0 : objc_msgSend(receiver, sel_registerName(selector));

    private static nint Send(nint receiver, string selector, nint a, nint b) => receiver == 0 ? 0 : objc_msgSend_2(receiver, sel_registerName(selector), a, b);

    private static void SendVoid(nint receiver, string selector)
    {
        if (receiver != 0)
        {
            _ = objc_msgSend(receiver, sel_registerName(selector));
        }
    }

    private static void SendVoid(nint receiver, string selector, nint argument) => _ = objc_msgSend_1(receiver, sel_registerName(selector), argument);

    private static void SendLong(nint receiver, string selector, long argument) => objc_msgSend_long(receiver, sel_registerName(selector), argument);

    private static void SendBool(nint receiver, string selector, bool argument) => objc_msgSend_bool(receiver, sel_registerName(selector), argument);

    [LoggerMessage(Level = LogLevel.Information, Message = "Recognized {Lines} lines of text in a screen picture in {Milliseconds} ms")]
    private static partial void LogRecognized(ILogger logger, int lines, double milliseconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The system's text recognition did not run on a screen picture")]
    private static partial void LogNotRecognized(ILogger logger);

    [LibraryImport(ObjC)]
    private static partial nint objc_autoreleasePoolPush();

    [LibraryImport(ObjC)]
    private static partial void objc_autoreleasePoolPop(nint pool);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint objc_getClass(string name);

    [LibraryImport(ObjC, StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint sel_registerName(string name);

    [LibraryImport(ObjC)]
    private static partial nint objc_msgSend(nint receiver, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint objc_msgSend_1(nint receiver, nint selector, nint a);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint objc_msgSend_2(nint receiver, nint selector, nint a, nint b);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void objc_msgSend_long(nint receiver, nint selector, long a);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial void objc_msgSend_bool(nint receiver, nint selector, [MarshalAs(UnmanagedType.U1)] bool a);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint SendBytes(nint receiver, nint selector, nint bytes, nuint length);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend", StringMarshalling = StringMarshalling.Utf8)]
    private static partial nint SendUtf8(nint receiver, nint selector, string value);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nint SendIndex(nint receiver, nint selector, nuint index);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    private static partial nuint SendCount(nint receiver, nint selector);

    [LibraryImport(ObjC, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.U1)]
    private static partial bool SendPerform(nint receiver, nint selector, nint requests, out nint error);
}
