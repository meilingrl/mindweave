using Microsoft.Extensions.Logging.Abstractions;
using Mindweave.Infrastructure.Platform;
using Mindweave.Infrastructure.Resources;
using SkiaSharp;

namespace Mindweave.Infrastructure.Tests.Platform;

/// <summary>
/// The pieces of a picture quoted from the screen that run on the machine (requirements §10.11.1): the system's text
/// recognition (macOS only; it needs no permission) and the check for a picture of one colour.
/// </summary>
public sealed class ScreenPictureTests
{
    [Fact]
    public async Task The_system_recognizes_Chinese_and_English_text_in_a_picture()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The system's text recognition is macOS only for now.");
        var recognizer = ScreenPictures.RecognizerForPlatform(NullLogger.Instance);
        Assert.True(recognizer.IsAvailable);

        var text = await recognizer.RecognizeAsync(Picture("Gauge history", "轨距的历史"), TestContext.Current.CancellationToken);

        var lines = text.Split('\n');
        Assert.Equal(2, lines.Length);
        Assert.Equal("Gauge history", lines[0]);
        Assert.Equal("轨距的历史", lines[1]);
    }

    [Fact]
    public async Task A_picture_with_no_text_gives_no_text()
    {
        Assert.SkipUnless(OperatingSystem.IsMacOS(), "The system's text recognition is macOS only for now.");
        var recognizer = ScreenPictures.RecognizerForPlatform(NullLogger.Instance);

        Assert.Equal(string.Empty, await recognizer.RecognizeAsync(Picture(), TestContext.Current.CancellationToken));
        Assert.Equal(string.Empty, await recognizer.RecognizeAsync([1, 2, 3], TestContext.Current.CancellationToken));
    }

    [Fact]
    public void A_picture_of_one_colour_is_blank_and_one_with_text_is_not()
    {
        var images = new SkiaImageProcessor();

        Assert.True(images.IsBlank(Picture()));
        Assert.True(images.IsBlank(Picture(background: SKColors.Black)));
        Assert.False(images.IsBlank(Picture("Gauge history")));
        Assert.False(images.IsBlank([1, 2, 3]));
    }

    /// <summary>Dark lines of text on a light ground, as a PNG.</summary>
    internal static byte[] Picture(params string[] lines) => Picture(SKColors.White, lines);

    private static byte[] Picture(SKColor background, params string[] lines)
    {
        using var surface = SKSurface.Create(new SKImageInfo(640, 60 + 70 * lines.Length));
        surface.Canvas.Clear(background);
        using var typeface = SKTypeface.FromFamilyName("PingFang SC") ?? SKTypeface.Default;
        using var font = new SKFont(typeface, 40);
        using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        for (var i = 0; i < lines.Length; i++)
        {
            surface.Canvas.DrawText(lines[i], 30, 70 + 70 * i, font, paint);
        }

        using var image = surface.Snapshot();
        using var png = image.Encode(SKEncodedImageFormat.Png, 100);
        return png.ToArray();
    }
}
