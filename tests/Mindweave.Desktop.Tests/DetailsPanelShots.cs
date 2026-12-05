using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.VisualTree;
using Avalonia.Styling;
using Microsoft.Extensions.DependencyInjection;
using Mindweave.Application.Conversations;
using Mindweave.Application.Storage;
using Mindweave.Application.Summaries;
using Mindweave.Application.SummaryLinks;
using Mindweave.Core.Conversations;
using Mindweave.Desktop.ViewModels.Pages;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Trial helper for the details polish: the network's details with real-looking content (a long title and question, a
/// recap with key points and four questions left open, a three-step source path, a content link), light and dark.
/// Returns at once unless <c>MINDWEAVE_SCREENSHOT_DIR</c> is set.
/// </summary>
[Trait("Category", "Trial")]
public class DetailsPanelShots
{
    public static TheoryData<string> Themes => new() { "Light", "Dark" };

    [AvaloniaTheory]
    [MemberData(nameof(Themes))]
    public async Task Render_the_details_with_rich_content(string theme)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR")))
        {
            return;
        }

        await using var app = DesktopHarness.Create();
        var window = app.ShowWindow(1280, 820, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light);
        await app.StartWithWorkspaceAsync("铁路史");
        await app.ConfigureModelAsync();
        var conversations = app.Services.GetRequiredService<ConversationService>();
        var workspace = app.Workbench.CurrentWorkspace!.Id;
        var root = await SummaryNetworkScenario.AskAsync(app, conversations, null, workspace, "火车是怎么发明的？为什么最早出现在英国？");
        var middle = await SummaryNetworkScenario.BranchAsync(app, conversations, root, "斯蒂芬森和特里维西克各自做了什么？");
        var leaf = await SummaryNetworkScenario.BranchAsync(app, conversations, middle,
            "我想弄清楚早期蒸汽机车在速度、载重和可靠性上分别遇到了哪些瓶颈，当时的工程师是怎么一步步解决的？这些办法对后来铁路的标准化，比如轨距和信号，又有什么影响？有没有哪些当时的方案后来被证明是走了弯路？");
        var sibling = await SummaryNetworkScenario.BranchAsync(app, conversations, root, "铁轨用什么做？为什么从木轨换成了铁轨？");
        var summaries = app.Services.GetRequiredService<SummaryService>();
        foreach (var (conversation, title, shortName) in new[]
                 {
                     (root, "火车起源的详细说明", "火车起源"),
                     (leaf, "早期蒸汽机车在速度、载重与可靠性上的瓶颈，以及这些解决办法对铁路标准化的影响", "早期机车瓶颈"),
                     (sibling, "铁轨材料从木到铁再到钢的演变", "铁轨材料"),
                 })
        {
            app.Client.Knowledge.Replies.Enqueue($"标题：{title}\n短名：{shortName}\n\n正文");
            var outcome = await summaries.SummarizeAsync(conversation, CancellationToken.None);
            Assert.True(outcome.Accepted, outcome.Rejection?.ToString());
            await UiWait.UntilAsync(() => summaries.LatestTaskAsync(conversation, CancellationToken.None).Result is { State: GenerationTaskState.Completed });
        }

        var messages = (await conversations.LoadAsync(leaf, CancellationToken.None))!.Messages;
        var covers = messages.Where(m => m is { Role: MessageRole.Assistant, State: MessageState.Complete }).Max(m => m.Seq);
        Assert.True(await app.Services.GetRequiredService<IRecapStore>().SaveAsync(leaf, new RecapDraft(
            [
                "速度的瓶颈主要在锅炉产汽量，火箭号用多管锅炉把时速提到约 47 公里",
                "载重受铁轨强度限制：铸铁轨易断，改用熟铁轨后才能承受更重的机车",
                "可靠性靠标准化解决，斯蒂芬森的 1435 毫米轨距后来成为多数国家的标准",
            ],
            [
                "为什么宽轨在技术上更好，最后却输给了标准轨？",
                "早期铁路的信号系统是怎么避免两列车相撞的？",
                "多管锅炉的原理和今天的锅炉还有多少相同之处？",
                "当时有没有人反对修铁路，理由是什么？",
            ]), covers, Guid.CreateVersion7(), DateTimeOffset.UtcNow, CancellationToken.None));

        var marks = app.Services.GetRequiredService<ConversationMarksService>();
        await UiWait.UntilAsync(() => new[] { root, middle, leaf, sibling }.All(marks.IsUnread));
        foreach (var id in new[] { root, middle, leaf, sibling })
        {
            marks.MarkSeen(id);
        }

        await UiWait.UntilAsync(() => app.ShellPage.WorkspaceNews.Toasts.Count == 0);
        var network = await SummaryNetworkScenario.OpenSummaryNetworkAsync(app, window);
        await UiWait.UntilAsync(() => network.Nodes.Count == 4);
        var links = app.Services.GetRequiredService<ISummaryLinks>();
        await links.CreateAsync(network.SummaryOf(leaf), network.SummaryOf(sibling), "机车与铁轨", CancellationToken.None);
        await UiWait.UntilAsync(() => network.LinkEdges.Count == 1);
        await UiWait.UntilAsync(() => network.LinksReloaded.IsCompleted);

        network.Select(leaf);
        await network.RecapLoaded;
        await network.LinksReloaded;
        await network.Links!.Loaded;
        var tag = theme.ToLowerInvariant();
        var variants = window.GetVisualDescendants().OfType<Control>().Where(c => c.Name is "VariantA" or "VariantB" or "VariantC").ToList();
        var now = UiTree.Find<Control>(window, "DetailScroller");
        var area = UiTree.Find<Control>(window, "DetailsArea");
        foreach (var width in new[] { 232.0, 300.0 })
        {
            network.Details.Width = width;
            var sheet = new List<(string Label, Avalonia.Media.Imaging.Bitmap Frame, Avalonia.Rect Crop)>();
            foreach (var name in new[] { "now", "VariantA", "VariantB", "VariantC" })
            {
                now.Opacity = name == "now" ? 1 : 0;
                now.MaxHeight = name == "now" ? double.PositiveInfinity : 0;
                foreach (var variant in variants)
                {
                    variant.IsVisible = variant.Name == name;
                }

                var label = name == "now" ? "now" : name[^1..].ToLowerInvariant();
                network.Select(leaf);
                await network.RecapLoaded;
                window.Height = 820;
                Settle(window);
                Screenshots.Capture(window, $"details-{label}-{width:0}-{tag}");
                window.Height = 1500;
                Settle(window);
                Screenshots.Capture(window, $"details-{label}-{width:0}-tall-{tag}");
                if (window.CaptureRenderedFrame() is { } frame)
                {
                    var origin = area.TranslatePoint(default, window)!.Value;
                    var card = UiTree.Find<Control>(window, "DetailsCard");
                    sheet.Add((label == "now" ? "现在" : label.ToUpperInvariant(), frame, new Avalonia.Rect(origin, new Avalonia.Size(area.Bounds.Width, card.Bounds.Height))));
                }

                if (variants.Count > 0 && name == "VariantB")
                {
                    var more = window.GetVisualDescendants().OfType<Avalonia.Controls.Primitives.ToggleButton>().Single(b => b.Name == "VariantBMore");
                    more.IsChecked = true;
                    Settle(window);
                    Screenshots.Capture(window, $"details-{label}-{width:0}-tall-open-{tag}");
                    more.IsChecked = false;
                }

                window.Height = 820;
                network.Select(root);
                await network.RecapLoaded;
                Settle(window);
                Screenshots.Capture(window, $"details-{label}-{width:0}-norecap-{tag}");
                if (variants.Count == 0)
                {
                    break;
                }
            }

            Compose(sheet, $"sheet-{width:0}-{tag}", theme == "Dark");
        }

        window.Close();
    }

    /// <summary>The panels side by side under their labels, cropped from the tall shots.</summary>
    private static void Compose(List<(string Label, Avalonia.Media.Imaging.Bitmap Frame, Avalonia.Rect Crop)> sheet, string name, bool dark)
    {
        if (sheet.Count == 0)
        {
            return;
        }

        const double gap = 24, top = 36;
        var width = sheet.Sum(s => s.Crop.Width) + (gap * (sheet.Count + 1));
        var height = sheet.Max(s => s.Crop.Height) + top + gap;
        using var target = new Avalonia.Media.Imaging.RenderTargetBitmap(new Avalonia.PixelSize((int)width, (int)height));
        using (var context = target.CreateDrawingContext())
        {
            var ground = dark ? Avalonia.Media.Color.Parse("#141518") : Avalonia.Media.Colors.White;
            var ink = dark ? Avalonia.Media.Colors.White : Avalonia.Media.Color.Parse("#1C1917");
            context.FillRectangle(new Avalonia.Media.SolidColorBrush(ground), new Avalonia.Rect(0, 0, width, height));
            var x = gap;
            foreach (var (label, frame, crop) in sheet)
            {
                var text = new Avalonia.Media.FormattedText(label, System.Globalization.CultureInfo.InvariantCulture, Avalonia.Media.FlowDirection.LeftToRight,
                    new Avalonia.Media.Typeface("PingFang SC", weight: Avalonia.Media.FontWeight.SemiBold), 15, new Avalonia.Media.SolidColorBrush(ink));
                context.DrawText(text, new Avalonia.Point(x, 10));
                context.DrawImage(frame, crop, new Avalonia.Rect(x, top, crop.Width, crop.Height));
                x += crop.Width + gap;
            }
        }

        var folder = Environment.GetEnvironmentVariable("MINDWEAVE_SCREENSHOT_DIR")!;
        target.Save(Path.Combine(folder, name + ".png"), new Avalonia.Media.Imaging.PngBitmapEncoderOptions());
    }

    private static void Settle(Window window)
    {
        window.UpdateLayout();
        window.UpdateLayout();
    }
}
