using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Extensions.Logging;
using Mindweave.Application.Quotes;
using SkiaSharp;

namespace Mindweave.Infrastructure.Platform;

/// <summary>
/// Recognizes text with Windows' own <c>Windows.Media.Ocr</c> (Windows 10 and 11), on a thread of its own. The engine is the
/// one for the user's profile languages: Chinese is recognized when Windows has the Chinese language (and with it its text
/// recognition); otherwise the languages present are used. The picture is decoded by Skia and handed over as BGRA pixels.
/// </summary>
/// <remarks>
/// WinRT is called through its binary interface from the cross-platform build, as Vision is through the Objective-C runtime
/// on macOS: no second target framework and no Windows-only project (docs/ideas/ask-anywhere-windows-trial.md, decision 2).
/// The interface identifiers and slots are those of the Windows SDK projection, checked on 2026-12-06 (see
/// <see cref="WinRtIds"/>).
/// </remarks>
[SupportedOSPlatform("windows")]
internal sealed unsafe partial class WindowsTextRecognizer(ILogger logger) : ITextRecognizer
{
    private const int StatusStarted = 0;
    private const int StatusCompleted = 1;

    /// <summary>BitmapPixelFormat.Bgra8 and BitmapAlphaMode.Premultiplied.</summary>
    private const int Bgra8 = 87;
    private const int Premultiplied = 0;

    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(15);

    public bool IsAvailable => true;

    public Task<string> RecognizeAsync(byte[] png, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(png);
        if (png.Length == 0)
        {
            return Task.FromResult(string.Empty);
        }

        var done = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            try
            {
                done.SetResult(Recognize(png, cancellationToken));
            }
            catch (OperationCanceledException)
            {
                done.SetCanceled(cancellationToken);
            }
#pragma warning disable CA1031 // A failure of the system's recognition is "no text", logged; the picture is still kept.
            catch (Exception failure)
#pragma warning restore CA1031
            {
                LogFailed(logger, failure);
                done.SetResult(string.Empty);
            }
        })
        {
            IsBackground = true,
            Name = "Mindweave text recognition",
        };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
        return done.Task;
    }

    private string Recognize(byte[] png, CancellationToken cancellationToken)
    {
        var started = Stopwatch.GetTimestamp();
        var initialized = RoInitialize(1) >= 0; // RO_INIT_MULTITHREADED; a thread already in an apartment keeps it.
        var held = new List<nint>();
        try
        {
            var statics = Factory("Windows.Media.Ocr.OcrEngine", WinRtIds.OcrEngineStatics, held);
            uint maxDimension;
            Check(Call<uint>(statics, 6, &maxDimension));
            nint engine;
            Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(statics, 10))(statics, &engine));
            if (engine == 0)
            {
                LogNoLanguage(logger);
                return string.Empty;
            }

            held.Add(engine);
            using var pixels = Pixels(png, (int)maxDimension);
            if (pixels is null)
            {
                return string.Empty;
            }

            var bitmap = Bitmap(pixels, held);
            nint operation;
            Check(((delegate* unmanaged[Stdcall]<nint, nint, nint*, int>)Slot(engine, 6))(engine, bitmap, &operation));
            held.Add(operation);
            var result = Await(operation, held, cancellationToken);
            var lines = Lines(result, held);
            var text = OcrText.Join(lines);
            var milliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            LogRecognized(logger, lines.Count, milliseconds);
            return text;
        }
        finally
        {
            for (var i = held.Count - 1; i >= 0; i--)
            {
                Release(held[i]);
            }

            if (initialized)
            {
                RoUninitialize();
            }
        }
    }

    /// <summary>The picture as premultiplied BGRA, made smaller to fit the engine's largest side; null when it does not decode.</summary>
    private SKBitmap? Pixels(byte[] png, int maxDimension)
    {
        using var decoded = SKBitmap.Decode(png);
        if (decoded is null)
        {
            LogNotDecoded(logger);
            return null;
        }

        var (width, height) = OcrText.FitWithin(decoded.Width, decoded.Height, maxDimension);
        var target = new SKBitmap(new SKImageInfo(width, height, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(target))
        using (var image = SKImage.FromBitmap(decoded))
        {
            canvas.Clear(SKColors.White);
            canvas.DrawImage(image, new SKRect(0, 0, width, height), new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear));
        }

        return target;
    }

    /// <summary>A <c>SoftwareBitmap</c> holding a copy of the pixels.</summary>
    private static nint Bitmap(SKBitmap pixels, List<nint> held)
    {
        var buffers = Factory("Windows.Security.Cryptography.CryptographicBuffer", WinRtIds.CryptographicBufferStatics, held);
        var bytes = pixels.GetPixelSpan();
        nint buffer;
        fixed (byte* start = bytes)
        {
            Check(((delegate* unmanaged[Stdcall]<nint, uint, byte*, nint*, int>)Slot(buffers, 9))(buffers, (uint)bytes.Length, start, &buffer));
        }

        held.Add(buffer);
        var bitmaps = Factory("Windows.Graphics.Imaging.SoftwareBitmap", WinRtIds.SoftwareBitmapStatics, held);
        nint bitmap;
        Check(((delegate* unmanaged[Stdcall]<nint, nint, int, int, int, int, nint*, int>)Slot(bitmaps, 10))(bitmaps, buffer, Bgra8, pixels.Width, pixels.Height, Premultiplied, &bitmap));
        held.Add(bitmap);
        return bitmap;
    }

    /// <summary>Waits for <c>IAsyncOperation&lt;OcrResult&gt;</c> by asking its status, then takes its result.</summary>
    private static nint Await(nint operation, List<nint> held, CancellationToken cancellationToken)
    {
        var info = QueryInterface(operation, WinRtIds.AsyncInfo);
        held.Add(info);
        var clock = Stopwatch.StartNew();
        int status;
        while (true)
        {
            Check(Call<int>(info, 7, &status));
            if (status != StatusStarted)
            {
                break;
            }

            if (cancellationToken.IsCancellationRequested || clock.Elapsed > Limit)
            {
                _ = ((delegate* unmanaged[Stdcall]<nint, int>)Slot(info, 9))(info);
                cancellationToken.ThrowIfCancellationRequested();
                throw new TimeoutException("The system's text recognition did not finish in time.");
            }

            Thread.Sleep(Poll);
        }

        if (status != StatusCompleted)
        {
            int error;
            _ = Call<int>(info, 8, &error);
            throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"The system's text recognition ended with status {status} (0x{error:X8})."));
        }

        nint result;
        Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(operation, 8))(operation, &result));
        held.Add(result);
        _ = ((delegate* unmanaged[Stdcall]<nint, int>)Slot(info, 10))(info);
        return result;
    }

    /// <summary>The text of each line of an <c>OcrResult</c>, in reading order.</summary>
    private static List<string> Lines(nint result, List<nint> held)
    {
        nint lines;
        Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(result, 6))(result, &lines));
        held.Add(lines);
        uint count;
        Check(Call<uint>(lines, 7, &count));
        var texts = new List<string>((int)count);
        for (uint i = 0; i < count; i++)
        {
            nint line;
            Check(((delegate* unmanaged[Stdcall]<nint, uint, nint*, int>)Slot(lines, 6))(lines, i, &line));
            held.Add(line);
            nint text;
            Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)Slot(line, 7))(line, &text));
            try
            {
                uint length;
                var raw = WindowsGetStringRawBuffer(text, &length);
                texts.Add(raw is null ? string.Empty : new string(raw, 0, (int)length));
            }
            finally
            {
                _ = WindowsDeleteString(text);
            }
        }

        return texts;
    }

    private static nint Factory(string runtimeClass, Guid iid, List<nint> held)
    {
        nint name;
        fixed (char* chars = runtimeClass)
        {
            Check(WindowsCreateString(chars, (uint)runtimeClass.Length, &name));
        }

        try
        {
            nint factory;
            Check(RoGetActivationFactory(name, &iid, &factory));
            held.Add(factory);
            return factory;
        }
        finally
        {
            _ = WindowsDeleteString(name);
        }
    }

    private static nint QueryInterface(nint unknown, Guid iid)
    {
        nint result;
        Check(((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)Slot(unknown, 0))(unknown, &iid, &result));
        return result;
    }

    private static void Release(nint unknown)
    {
        if (unknown != 0)
        {
            _ = ((delegate* unmanaged[Stdcall]<nint, uint>)Slot(unknown, 2))(unknown);
        }
    }

    /// <summary>A property getter at <paramref name="slot"/> whose value is a plain number.</summary>
    private static int Call<T>(nint instance, int slot, T* value)
        where T : unmanaged =>
        ((delegate* unmanaged[Stdcall]<nint, T*, int>)Slot(instance, slot))(instance, value);

    private static nint Slot(nint instance, int slot) => (*(nint**)instance)[slot];

    private static void Check(int result) => Marshal.ThrowExceptionForHR(result);

    [LoggerMessage(Level = LogLevel.Information, Message = "Recognized {Lines} lines of text in a screen picture in {Milliseconds} ms")]
    private static partial void LogRecognized(ILogger logger, int lines, double milliseconds);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Windows has no text recognition for the user's languages")]
    private static partial void LogNoLanguage(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A screen picture did not decode for text recognition")]
    private static partial void LogNotDecoded(ILogger logger);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The system's text recognition did not run on a screen picture")]
    private static partial void LogFailed(ILogger logger, Exception failure);

    [LibraryImport("combase.dll")]
    private static partial int RoInitialize(int type);

    [LibraryImport("combase.dll")]
    private static partial void RoUninitialize();

    [LibraryImport("combase.dll")]
    private static partial int RoGetActivationFactory(nint runtimeClass, Guid* iid, nint* factory);

    [LibraryImport("combase.dll")]
    private static partial int WindowsCreateString(char* source, uint length, nint* text);

    [LibraryImport("combase.dll")]
    private static partial int WindowsDeleteString(nint text);

    [LibraryImport("combase.dll")]
    private static partial char* WindowsGetStringRawBuffer(nint text, uint* length);
}

/// <summary>
/// The WinRT interfaces the text recognition calls, and the slot of each method used (0–2 IUnknown, 3–5 IInspectable). Read
/// from the Windows SDK projection (Microsoft.Windows.SDK.NET, 10.0.19041) on 2026-12-06: IOcrEngineStatics
/// get_MaxImageDimension 6, TryCreateFromUserProfileLanguages 10; IOcrEngine RecognizeAsync 6; IOcrResult get_Lines 6;
/// IOcrLine get_Text 7; IVectorView GetAt 6, get_Size 7; ICryptographicBufferStatics CreateFromByteArray 9;
/// ISoftwareBitmapStatics CreateCopyFromBuffer with alpha 10; IAsyncInfo get_Status 7, get_ErrorCode 8, Cancel 9, Close 10;
/// IAsyncOperation GetResults 8.
/// </summary>
internal static class WinRtIds
{
    public static readonly Guid OcrEngineStatics = new("5BFFA85A-3384-3540-9940-699120D428A8");
    public static readonly Guid CryptographicBufferStatics = new("320B7E22-3CB0-4CDF-8663-1D28910065EB");
    public static readonly Guid SoftwareBitmapStatics = new("DF0385DB-672F-4A9D-806E-C2442F343E86");
    public static readonly Guid AsyncInfo = new("00000036-0000-0000-C000-000000000046");
}

/// <summary>The rules of recognized text that need no system: joining lines, and the size a picture is brought to.</summary>
internal static class OcrText
{
    /// <summary>
    /// The lines joined by line breaks, each without the spaces Windows puts between Chinese or Japanese characters (it
    /// separates every "word", and for those scripts a word is often one character). Spaces between Latin words stay.
    /// </summary>
    public static string Join(IEnumerable<string> lines) =>
        string.Join('\n', lines.Select(Line).Where(l => l.Length > 0));

    public static string Line(string line)
    {
        ArgumentNullException.ThrowIfNull(line);
        var text = new StringBuilder(line.Length);
        var trimmed = line.Trim();
        for (var i = 0; i < trimmed.Length; i++)
        {
            var c = trimmed[i];
            if (c == ' ' && text.Length > 0 && IsWide(text[^1]))
            {
                var next = i + 1;
                while (next < trimmed.Length && trimmed[next] == ' ')
                {
                    next++;
                }

                if (next < trimmed.Length && IsWide(trimmed[next]))
                {
                    i = next - 1;
                    continue;
                }
            }

            text.Append(c);
        }

        return text.ToString();
    }

    /// <summary>The size within <paramref name="max"/> on its longer side, keeping the proportions; unchanged when it fits or no limit is known.</summary>
    public static (int Width, int Height) FitWithin(int width, int height, int max)
    {
        var longer = Math.Max(width, height);
        if (max <= 0 || longer <= max)
        {
            return (width, height);
        }

        var scale = (double)max / longer;
        return (Math.Max(1, (int)Math.Floor(width * scale)), Math.Max(1, (int)Math.Floor(height * scale)));
    }

    /// <summary>A character of a script written without spaces: Chinese, Japanese kana, and their punctuation.</summary>
    private static bool IsWide(char c) =>
        c is >= '　' and <= 'ヿ' // CJK punctuation, hiragana, katakana
        or >= '㐀' and <= '䶿' // CJK extension A
        or >= '一' and <= '鿿' // CJK unified ideographs
        or >= '豈' and <= '﫿' // CJK compatibility ideographs
        or >= '＀' and <= '｠'; // full-width forms and punctuation
}
