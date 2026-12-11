using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Threading;
using Avalonia.VisualTree;
using LiveMarkdown.Avalonia;
using Mindweave.Desktop.Charts;
using Mindweave.Desktop.Markdown;
using RaTeX.Avalonia;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// Items charts-0.8.12-3 and keys-0.6.35-4 (real-plan.md step 6), the free half: the answers a real model wrote, saved by
/// the Infrastructure probe <c>RealAnswerCaptureProbe</c> to the file <c>MINDWEAVE_REAL_CAPTURE</c> names, drawn the way a
/// message is drawn. Reported per answer: charts drawn, or shown as text with the reason; formulas laid out or refused;
/// whether the drawing guard fell back to plain text; anything that escaped. Skips without the file.
/// </summary>
[Trait("Category", "RealApi")]
public class RealAnswersDrawnProbe
{
    [AvaloniaFact]
    public async Task Real_answers_are_drawn()
    {
        var file = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_CAPTURE");
        Assert.SkipWhen(file is null || !File.Exists(file), "Set MINDWEAVE_REAL_CAPTURE to the file RealAnswerCaptureProbe wrote.");
        var answers = JsonSerializer.Deserialize<List<Dictionary<string, string>>>(await File.ReadAllTextAsync(file!, TestContext.Current.CancellationToken))!;
        MarkdownSetup.EnsureRegistered();
        var escaped = new List<Exception>();
        void Record(object? sender, DispatcherUnhandledExceptionEventArgs e)
        {
            escaped.Add(e.Exception);
            e.Handled = true;
        }

        Dispatcher.UIThread.UnhandledException += Record;
        var guard = new RenderGuard(new MarkdownRenderer());
        var window = new Window { Content = new ScrollViewer { Content = guard }, Width = 900, Height = 700 };
        window.Show();
        var plain = 0;
        try
        {
            foreach (var answer in answers)
            {
                var before = escaped.Count;
                var text = answer["text"];
                guard.Show(text, r => r.DocumentUpdate = new MarkdownDocumentUpdate.Full(AnswerMarkdown.Parse(text)));
                window.UpdateLayout();
                for (var tries = 0; tries < 200 && guard.GetVisualDescendants().OfType<FormulaControl>().Any(f => f.DisplayList is null && f.PreparationError is null); tries++)
                {
                    await Task.Delay(5);
                    Dispatcher.UIThread.RunJobs();
                }

                window.UpdateLayout();
                window.CaptureRenderedFrame()?.Dispose();
                var charts = guard.GetVisualDescendants().OfType<ChartView>().ToList();
                var formulas = guard.GetVisualDescendants().OfType<FormulaControl>().ToList();
                var refused = formulas.Where(f => f.PreparationError is not null).ToList();
                var notes = charts.Where(c => c.IsFallback)
                    .Select(c => c.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t => t.Name == "ChartNote")?.Text ?? "?");
                plain += guard.IsPlain ? 1 : 0;
                Report($"{answer["name"]}: plain-text fallback {guard.IsPlain}; charts {charts.Count} (drawn {charts.Count(c => c.ShowsChart)}, as text {charts.Count(c => c.IsFallback)}: {string.Join(" / ", notes)}); "
                    + $"formulas {formulas.Count}, refused {refused.Count}{(refused.Count > 0 ? ": " + string.Join(" / ", refused.Take(3).Select(f => $"{f.PreparationError}")) : string.Empty)}; escaped {escaped.Count - before}");
            }
        }
        finally
        {
            Dispatcher.UIThread.UnhandledException -= Record;
            window.Close();
        }

        Assert.Empty(escaped);
    }

    private static void Report(string line)
    {
        TestContext.Current.TestOutputHelper?.WriteLine(line);
        if (Environment.GetEnvironmentVariable("MINDWEAVE_REAL_REPORT") is { Length: > 0 } file)
        {
            File.AppendAllText(file, line + Environment.NewLine);
        }
    }
}
