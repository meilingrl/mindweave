using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Languages;
using Mindweave.Application.Preferences;
using Mindweave.Application.Quotes;
using Mindweave.Application.Resources;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.Text;
using Mindweave.Desktop.ViewModels.Conversations;
using Mindweave.Desktop.ViewModels.Quotes;
using Mindweave.Desktop.Views.Quotes;
using Mindweave.Testing;
using SkiaSharp;
using static Mindweave.Desktop.Tests.UiTree;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Quoting step 3 (requirements §10.11.1): when no selected text can be read, the rectangle takes over; its picture and the text
/// recognized in it go in the box, wait in the menu bar and show as thumbnails in the panel and the composer. The system's
/// rectangle and text recognition are faked; the hand test covers the real ones.
/// </summary>
public partial class OutsideQuoteUiTests
{
    private static readonly QuoteSource PreviewPdf = new("Preview", "Gauges.pdf");

    [AvaloniaFact]
    public async Task With_nothing_selected_the_rectangle_takes_over_and_return_keeps_its_picture_with_the_recognized_text()
    {
        await using var app = DesktopHarness.Create(Fakes(out var shortcut, out var reader, out var capture, out var recognizer));
        var (_, quoting) = await OpenAsync(app);
        using var owned = quoting;
        var png = Picture("Standard gauge 1435 mm");
        capture.Next = ScreenCapture.Of(png);
        recognizer.Text = "Standard gauge 1435 mm";

        reader.Next = SelectionReading.Failed(SelectionFailure.NothingGiven, PreviewPdf);
        shortcut.Press();
        await UiWait.UntilAsync(() => quoting.Box is not null);
        Assert.Equal(1, capture.Taken);
        var box = quoting.Box!;
        var model = Assert.IsType<QuoteBoxViewModel>(box.DataContext);
        Assert.True(model.IsPicture);
        await UiWait.UntilAsync(() => !model.IsRecognizing);
        Assert.Equal("Standard gauge 1435 mm", model.RecognizedLine);
        Assert.Equal("屏幕图片", model.SourceLine);
        Assert.True(Find<TextBox>(box, "QuoteBoxNote").IsFocused);
        Assert.NotNull(Find<Image>(box, "QuoteBoxPicture").Source);
        model.Note = "这张表";
        box.UpdateLayout();
        Screenshots.Capture(box, "quotes-outside-picture-box");

        box.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await UiWait.UntilAsync(() => quoting.Box is null);
        var kept = Assert.Single(app.Services.GetRequiredService<PendingQuotes>().Quotes);
        Assert.Equal(("Standard gauge 1435 mm", "这张表", new QuoteSource("屏幕", null)), (kept.Text, kept.Note, kept.From));
        Assert.NotNull(kept.Picture);
        await UiWait.UntilAsync(() => Waiting(quoting) == "1 条引用等待提问");
    }

    /// <summary>
    /// Health check P7-2: Return pressed while the box still says it is recognizing, and the text then found is over a quote's
    /// limit. The box says so first and keeps nothing yet; the next Return keeps the first part.
    /// </summary>
    [AvaloniaFact]
    public async Task Recognized_text_over_the_limit_that_comes_after_return_is_said_before_the_picture_is_kept()
    {
        await using var app = DesktopHarness.Create(Fakes(out var shortcut, out var reader, out var capture, out var recognizer));
        var (_, quoting) = await OpenAsync(app);
        using var owned = quoting;
        var pending = app.Services.GetRequiredService<PendingQuotes>();
        capture.Next = ScreenCapture.Of(Picture("Gauges"));
        var recognition = recognizer.Later = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);

        reader.Next = SelectionReading.Failed(SelectionFailure.NothingGiven, PreviewPdf);
        shortcut.Press();
        await UiWait.UntilAsync(() => quoting.Box is not null);
        var box = quoting.Box!;
        var model = Assert.IsType<QuoteBoxViewModel>(box.DataContext);
        Assert.True(model.IsRecognizing);
        box.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        recognition.SetResult(new string('字', QuoteBlock.MaxText + 500));
        await UiWait.UntilAsync(() => !model.KeepCommand.IsRunning && !model.IsRecognizing);

        Assert.Same(box, quoting.Box);
        Assert.Empty(pending.Quotes);
        box.UpdateLayout();
        var cut = Find<Avalonia.Controls.TextBlock>(box, "QuoteBoxCut");
        Assert.True(cut.IsEffectivelyVisible);
        Assert.Equal("识别出的文字只保留前 20,000 字。", cut.Text);

        box.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await UiWait.UntilAsync(() => quoting.Box is null);
        Assert.Equal(QuoteBlock.MaxText, Assert.Single(pending.Quotes).Text.Length);
    }

    [AvaloniaFact]
    public async Task A_rectangle_does_not_claim_the_title_of_the_window_that_was_in_front()
    {
        await using var app = DesktopHarness.Create(Fakes(out var shortcut, out var reader, out var capture, out var recognizer));
        var (_, quoting) = await OpenAsync(app);
        using var owned = quoting;
        capture.Next = ScreenCapture.Of(Picture("Standard gauge 1435 mm"));
        recognizer.Text = "Standard gauge 1435 mm";

        // A mail window is in front with nothing selected; the rectangle may then be drawn over any window, on any screen.
        reader.Next = SelectionReading.Failed(SelectionFailure.NothingGiven, new QuoteSource("Mail", "Re: pay review"));
        shortcut.Press();
        await UiWait.UntilAsync(() => quoting.Box is not null);
        var box = quoting.Box!;
        var model = Assert.IsType<QuoteBoxViewModel>(box.DataContext);
        await UiWait.UntilAsync(() => !model.IsRecognizing);
        var line = model.SourceLine;

        box.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await UiWait.UntilAsync(() => quoting.Box is null);
        var kept = Assert.Single(app.Services.GetRequiredService<PendingQuotes>().Quotes);
        Assert.Null(kept.From?.Window);
        Assert.NotEqual("Mail", kept.From?.Application);
        Assert.DoesNotContain("Mail", line, StringComparison.Ordinal);
        Assert.DoesNotContain("其他应用", ModelPhrases.Current.QuoteOrigin(kept), StringComparison.Ordinal);

        // A picture kept by an earlier version, with the window that was in front, shows no window either.
        Assert.Equal("屏幕图片", UiText.PictureSourceLine(new QuoteSource("Mail", "Re: pay review")));
    }

    [AvaloniaFact]
    public async Task A_rectangle_left_with_esc_shows_nothing_and_a_blank_one_is_not_kept()
    {
        await using var app = DesktopHarness.Create(Fakes(out var shortcut, out var reader, out var capture, out _));
        var (_, quoting) = await OpenAsync(app);
        using var owned = quoting;
        reader.Next = SelectionReading.Failed(SelectionFailure.NothingGiven, PreviewPdf);

        capture.Next = ScreenCapture.Failed(CaptureFailure.Cancelled);
        shortcut.Press();
        await UiWait.UntilAsync(() => capture.Taken == 1);
        Assert.Null(quoting.Box);

        capture.Next = ScreenCapture.Of(Picture());
        shortcut.Press();
        await UiWait.UntilAsync(() => quoting.Box is not null);
        var model = Assert.IsType<QuoteBoxViewModel>(quoting.Box!.DataContext);
        Assert.False(model.Keeps);
        Assert.Equal(UiText.PictureBlank, model.Message);
        quoting.Box.UpdateLayout();
        Screenshots.Capture(quoting.Box, "quotes-outside-picture-blank");
        quoting.Box.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Assert.Empty(app.Services.GetRequiredService<PendingQuotes>().Quotes);
    }

    [AvaloniaFact]
    public async Task Without_screen_recording_the_box_explains_it_before_the_system_asks()
    {
        await using var app = DesktopHarness.Create(Fakes(out var shortcut, out var reader, out var capture, out _));
        var (_, quoting) = await OpenAsync(app);
        using var owned = quoting;
        capture.Allowed = false;

        reader.Next = SelectionReading.Failed(SelectionFailure.NothingGiven, PreviewPdf);
        shortcut.Press();
        await UiWait.UntilAsync(() => quoting.Box is not null);
        var box = quoting.Box!;
        var model = Assert.IsType<QuoteBoxViewModel>(box.DataContext);
        Assert.True(model.NeedsScreenAccess);
        Assert.Equal(0, capture.Taken);
        Assert.True(Find<Button>(box, "QuoteBoxAllow").IsFocused);
        box.UpdateLayout();
        Screenshots.Capture(box, "quotes-outside-screen-access");

        Find<Button>(box, "QuoteBoxAllow").Command!.Execute(null);
        Assert.Equal(1, capture.Asked);
        Assert.Equal(UiText.ScreenAccessWaiting, model.Message);
        Assert.Equal(0, reader.Asked);
    }

    [AvaloniaFact]
    public async Task Once_the_accessibility_permission_was_asked_for_the_shortcut_goes_straight_to_the_rectangle()
    {
        await using var app = DesktopHarness.Create(Fakes(out var shortcut, out var reader, out var capture, out _));
        var (_, quoting) = await OpenAsync(app);
        using var owned = quoting;
        capture.Next = ScreenCapture.Failed(CaptureFailure.Cancelled);
        reader.Next = SelectionReading.Failed(SelectionFailure.NotAllowed, Notes);

        // The first time it explains, and offers the rectangle instead.
        shortcut.Press();
        await UiWait.UntilAsync(() => quoting.Box is not null);
        var model = Assert.IsType<QuoteBoxViewModel>(quoting.Box!.DataContext);
        Assert.True(model.NeedsAccess);
        Assert.True(Find<Button>(quoting.Box, "QuoteBoxRectangle").IsVisible);
        Find<Button>(quoting.Box, "QuoteBoxRectangle").Command!.Execute(null);
        await UiWait.UntilAsync(() => capture.Taken == 1);
        Assert.Null(quoting.Box);
        Assert.True(await app.Services.GetRequiredService<IQuoteSettings>().GetAccessAskedAsync(CancellationToken.None));

        // From then on, straight to the rectangle.
        shortcut.Press();
        await UiWait.UntilAsync(() => capture.Taken == 2);
        Assert.Null(quoting.Box);
        Assert.Equal(0, reader.Asked);
    }

    [AvaloniaFact]
    public async Task A_screenshot_pasted_in_the_panel_waits_as_a_picture_and_shows_its_thumbnail_there_and_in_the_composer()
    {
        await using var app = DesktopHarness.Create(Fakes(out _, out _, out _, out var recognizer));
        var (window, quoting) = await OpenAsync(app);
        using var owned = quoting;
        var page = await StartConversationAsync(app);
        recognizer.Text = "轨距 1435 毫米";

        AskItem(quoting).Command!.Execute(null);
        var panel = Assert.IsType<QuotePanelWindow>(quoting.Panel);
        var model = Assert.IsType<QuotePanelViewModel>(panel.DataContext);
        await model.PastePictureAsync(Picture("1435 mm"));
        await UiWait.UntilAsync(() => model.Quotes.Count == 1);
        var quote = model.Quotes[0];
        Assert.True(quote.IsPicture);
        Assert.Equal(("轨距 1435 毫米", "屏幕图片，来自 剪贴板"), (quote.Excerpt, quote.SourceLine));
        panel.UpdateLayout();
        await UiWait.UntilAsync(() => Thumbnail(panel) is { Source: not null });
        Screenshots.Capture(panel, "quotes-outside-panel-picture");
        panel.Close();

        var offer = Assert.IsType<WaitingQuotesOffer>(page.Composer.Waiting);
        await UiWait.UntilAsync(() => offer.IsShown);
        await offer.AddCommand.ExecuteAsync(null);
        Assert.True(Assert.Single(page.Composer.Quotes).IsPicture);
        window.UpdateLayout();
        await UiWait.UntilAsync(() => Thumbnail(window) is { Source: not null });
        Screenshots.Capture(window, "quotes-outside-composer-picture");

        // Sent, the question shows the picture as the chip a sent image has, above its recognized text; the chip opens it.
        app.Client.Reply("这是标准轨距。");
        page.Composer.Text = "这是什么轨距？";
        await page.Composer.SendCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => page.Messages.Count == 4 && page.Messages[3].State == MessageState.Complete);
        var sent = Assert.Single(page.Messages[2].Quotes);
        Assert.True(sent.HasPicture);
        Assert.Equal(("轨距 1435 毫米", "屏幕图片，来自 剪贴板", "屏幕图片 [1]"), (sent.Text, sent.SourceLine, sent.Picture!.Name));
        window.UpdateLayout();
        await Task.Delay(100);
        window.UpdateLayout();
        Screenshots.Capture(window, "quotes-outside-sent-picture");
        sent.Picture.OpenCommand.Execute(null);
        await UiWait.UntilAsync(() => page.Composer.Viewer is { IsOpen: true });
        Assert.Equal("屏幕图片 [1]", page.Composer.Viewer.Title);
    }

    /// <summary>
    /// Requirements §10.11.1, in the conversation and for the AI 3: a picture with no recognized text, for a model that
    /// cannot view images, is kept and marked as not sendable to it, with the reason, wherever it waits: the box, the panel
    /// and the composer. With no model connected the reason is that, not the picture, so nothing is marked. A model that can
    /// view images takes the mark away.
    /// </summary>
    [AvaloniaFact]
    public async Task A_picture_with_no_text_is_marked_as_not_sendable_to_a_model_that_cannot_view_images()
    {
        const string Mark = "当前模型不能查看图片，这张图片不能发给它。可在设置 › 模型连接 › 高级设置中声明。";
        await using var app = DesktopHarness.Create(Fakes(out var shortcut, out var reader, out var capture, out var recognizer));
        var (window, quoting) = await OpenAsync(app);
        using var owned = quoting;
        var page = await StartConversationAsync(app);
        capture.Next = ScreenCapture.Of(Picture("~"));
        recognizer.Text = string.Empty;

        reader.Next = SelectionReading.Failed(SelectionFailure.NothingGiven, PreviewPdf);
        shortcut.Press();
        await UiWait.UntilAsync(() => quoting.Box is not null);
        var box = quoting.Box!;
        await UiWait.UntilAsync(() => Marks(box, Mark) == 1);
        Screenshots.Capture(box, "quotes-outside-picture-box-not-sendable");
        box.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await UiWait.UntilAsync(() => quoting.Box is null);
        Assert.Single(app.Services.GetRequiredService<PendingQuotes>().Quotes);

        AskItem(quoting).Command!.Execute(null);
        var panel = Assert.IsType<QuotePanelWindow>(quoting.Panel);
        await UiWait.UntilAsync(() => Marks(panel, Mark) == 1);
        Screenshots.Capture(panel, "quotes-outside-panel-picture-not-sendable");
        panel.Close();

        var offer = Assert.IsType<WaitingQuotesOffer>(page.Composer.Waiting);
        await UiWait.UntilAsync(() => offer.IsShown);
        await offer.AddCommand.ExecuteAsync(null);
        await UiWait.UntilAsync(() => Marks(window, Mark) == 1);
        Screenshots.Capture(window, "quotes-outside-composer-picture-not-sendable");

        // With the key removed no model is connected: no mark in the composer, nor in the box and the panel, where the
        // panel's own note gives the reason.
        await app.Services.GetRequiredService<Application.Models.IModelSettings>().RemoveKeyAsync(stopRequests: true, CancellationToken.None);
        await UiWait.UntilAsync(() => Marks(window, Mark) == 0);
        shortcut.Press();
        await UiWait.UntilAsync(() => quoting.Box is not null);
        box = quoting.Box!;
        await Assert.IsType<QuoteBoxViewModel>(box.DataContext).Recognized;
        Assert.Equal(0, Marks(box, Mark));
        box.KeyPress(Key.Enter, RawInputModifiers.None, PhysicalKey.Enter, null);
        await UiWait.UntilAsync(() => quoting.Box is null);
        AskItem(quoting).Command!.Execute(null);
        panel = Assert.IsType<QuotePanelWindow>(quoting.Panel);
        await Assert.IsType<QuotePanelViewModel>(panel.DataContext).ModelNote.Checked;
        Assert.True(Find<Avalonia.Controls.TextBlock>(panel, "QuotePanelModelNote").IsEffectivelyVisible);
        Assert.Equal(0, Marks(panel, Mark));
        Screenshots.Capture(panel, "quotes-outside-panel-picture-no-model");
        panel.Close();

        // Connected again, the model still cannot view images: the mark is back.
        await app.ConfigureModelAsync();
        await UiWait.UntilAsync(() => Marks(window, Mark) == 1);

        // Declared able to view images, the current model takes the picture: the mark goes.
        var capabilities = Core.Models.ModelCapabilities.DefaultsFor(Core.Models.ChatProtocol.ChatCompletions) with { ImageInput = true };
        await app.Services.GetRequiredService<Application.Models.ModelSettingsService>().SaveAsync(
            new Application.Models.ModelSettingsInput("fake", "https://fake.example/v1", "fake-model", "sk-test", null, capabilities), CancellationToken.None);
        await UiWait.UntilAsync(() => Marks(window, Mark) == 0);

        static int Marks(Avalonia.Controls.Window root, string mark)
        {
            root.UpdateLayout();
            return Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<Avalonia.Controls.TextBlock>().Count(t => t.IsEffectivelyVisible && t.Text == mark);
        }
    }

    private static QuotePictureImage? Thumbnail(Avalonia.Visual root) =>
        Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(root).OfType<QuotePictureImage>().FirstOrDefault(i => i.IsEffectivelyVisible);

    /// <summary>A PNG of dark lines on a light ground; with no lines, one colour throughout.</summary>
    private static byte[] Picture(params string[] lines)
    {
        using var surface = SKSurface.Create(new SKImageInfo(480, 40 + 50 * Math.Max(1, lines.Length)));
        surface.Canvas.Clear(SKColors.White);
        using var font = new SKFont(SKTypeface.Default, 28);
        using var paint = new SKPaint { Color = SKColors.Black, IsAntialias = true };
        for (var i = 0; i < lines.Length; i++)
        {
            surface.Canvas.DrawText(lines[i], 20, 50 + 50 * i, font, paint);
        }

        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private sealed class FakeCapture : IScreenCapture
    {
        public ScreenCapture Next { get; set; } = ScreenCapture.Failed(CaptureFailure.Cancelled);

        public bool Allowed { get; set; } = true;

        public int Taken { get; private set; }

        public int Asked { get; private set; }

        public bool IsAvailable { get; init; } = true;

        public bool AsksPermission => true;

        public bool IsAllowed => Allowed;

        public void AskToAllow() => Asked++;

        public void OpenSystemSettings()
        {
        }

        public Task<ScreenCapture> CaptureAsync(CancellationToken cancellationToken)
        {
            Taken++;
            return Task.FromResult(Next);
        }
    }

    private sealed class FakeRecognizer : ITextRecognizer
    {
        public string Text { get; set; } = string.Empty;

        /// <summary>When set, recognition finishes only once the test gives its result.</summary>
        public TaskCompletionSource<string>? Later { get; set; }

        public bool IsAvailable => true;

        public Task<string> RecognizeAsync(byte[] png, CancellationToken cancellationToken) => Later?.Task ?? Task.FromResult(Text);
    }
}
