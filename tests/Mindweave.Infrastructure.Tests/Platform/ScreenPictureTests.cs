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

        var text = await recognizer.RecognizeAsync(TextPictures.Picture("Gauge history", "轨距的历史"), TestContext.Current.CancellationToken);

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

        Assert.Equal(string.Empty, await recognizer.RecognizeAsync(TextPictures.Picture(), TestContext.Current.CancellationToken));
        Assert.Equal(string.Empty, await recognizer.RecognizeAsync([1, 2, 3], TestContext.Current.CancellationToken));
    }

    [Fact]
    public void A_picture_of_one_colour_is_blank_and_one_with_text_is_not()
    {
        var images = new SkiaImageProcessor();

        Assert.True(images.IsBlank(TextPictures.Picture()));
        Assert.True(images.IsBlank(TextPictures.Picture(background: SKColors.Black)));
        Assert.False(images.IsBlank(TextPictures.Picture("Gauge history")));
        Assert.False(images.IsBlank([1, 2, 3]));
    }
}
