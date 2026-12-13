using System.Text.Json;
using System.Text.RegularExpressions;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// Items charts-0.8.12-3 and keys-0.6.35-4 (real-plan.md step 6), the half that costs: six questions through the app's
/// answer prompt, whose answers a real model may write as Mermaid, formulas or tables. The answers are saved to the file
/// <c>MINDWEAVE_REAL_CAPTURE</c> names, for the headless Desktop probe <c>RealAnswersDrawnProbe</c> to draw. About twelve
/// requests: <c>MINDWEAVE_REAL_CAPTURE=&lt;file&gt; scripts/real-api.sh test default RealAnswerCaptureProbe</c>.
/// </summary>
[Trait("Category", "RealApi")]
public partial class RealAnswerCaptureProbe
{
    private static readonly (string Name, string Question)[] Questions =
    [
        ("process", "泡一壶乌龙茶的完整流程是怎样的？请画个图说明。"),
        ("history", "请按时间顺序梳理 1804 到 1830 年早期蒸汽机车的发展，最好画成时间线。"),
        ("exchange", "浏览器打开一个 HTTPS 网页时，客户端和服务器之间依次交换了哪些消息？请用图表示。"),
        ("schedule", "我要在六周内做完一个小网站：需求两周、设计一周、开发两周、测试一周。请帮我画一张进度图。"),
        ("formulas", "请推导一元二次方程的求根公式，并说明判别式的意义。"),
        ("table", "请用表格比较正态分布、泊松分布和二项分布的概率公式、均值和方差。"),
    ];

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    [Fact]
    public async Task Six_answers_are_saved_for_drawing()
    {
        var file = Environment.GetEnvironmentVariable("MINDWEAVE_REAL_CAPTURE");
        Assert.SkipWhen(file is null, "Set MINDWEAVE_REAL_CAPTURE to the file the answers go to.");
        await using var h = await RealProbe.StartAsync();
        var saved = new List<Dictionary<string, string>>();
        try
        {
            foreach (var (name, question) in Questions)
            {
                var (_, answer) = await RealProbe.AskAsync(h, null, question);
                saved.Add(new() { ["name"] = name, ["question"] = question, ["text"] = answer.Text });
                var kinds = Mermaid().Matches(answer.Text).Select(m => m.Groups[1].Value);
                RealProbe.Report($"{name}: {answer.Text.Length} chars, mermaid blocks [{string.Join(", ", kinds)}], $ signs {answer.Text.Count(c => c == '$')}, \\( or \\[ {Regex.Count(answer.Text, @"\\[(\[]")}, table rows {Regex.Count(answer.Text, @"(?m)^\|")}");
            }
        }
        finally
        {
            await File.WriteAllTextAsync(file!, JsonSerializer.Serialize(saved, Json), RealProbe.Ct);
            await RealProbe.UsageAsync(h, "answer capture");
        }
    }

    [GeneratedRegex(@"```mermaid\s*\n\s*(\S+)")]
    private static partial Regex Mermaid();
}
