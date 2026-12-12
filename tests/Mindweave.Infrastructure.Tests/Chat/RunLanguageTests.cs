using System.Text.Json;
using Mindweave.Application.Ai;
using Mindweave.Application.Languages;
using Mindweave.Application.Models;
using Mindweave.Application.Tools;
using Mindweave.Core.Models;
using Mindweave.Core.Resources;
using Mindweave.Core.Runs;
using Mindweave.Infrastructure.Tests.Languages;
using Mindweave.Testing;

namespace Mindweave.Infrastructure.Tests.Chat;

/// <summary>
/// docs/design/bilingual-ui.md §13: a language switch while a run is under way does not mix languages in it. Its
/// instructions are built once, at its start, so its later requests keep that language too.
/// </summary>
[Collection(LanguageTests.Name)]
public class RunLanguageTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static readonly ModelSettingsInput ToolModel = new(
        "fake", "https://fake.example/v1", "fake-model", "sk-test",
        Capabilities: ModelCapabilities.DefaultsFor(ChatProtocol.ChatCompletions) with { ToolCalls = true });

    [Fact]
    public async Task A_switch_during_a_run_leaves_the_run_in_the_language_it_started_in()
    {
        var gated = new GatedTool();
        try
        {
            CurrentLanguage.Set(UiLanguage.Chinese);
            await using var h = await ChatHarness.StartAsync(model: ToolModel, tools: [gated]);
            h.Client.CallTool(gated.Name, "{}", "等一下。");

            var sent = await h.Conversations.StartAsync(h.Workspace, "问", Ct);
            await gated.Started.Task.WithinAsync(TestWaits.Seconds(5), Ct);
            CurrentLanguage.Set(UiLanguage.English);
            gated.Open();
            await h.WaitForAnswerAsync(sent.Answer!.Value);

            var requests = h.Client.Requests.Where(FakeChatClient.IsAnswer).ToList();
            Assert.Equal(2, requests.Count);
            var second = requests[1].Turns[^1].Content;
            Assert.Contains("【额度】", second, StringComparison.Ordinal);
            Assert.DoesNotContain("[Allowance]", second, StringComparison.Ordinal);
        }
        finally
        {
            CurrentLanguage.Set(UiLanguage.Chinese);
        }
    }

    private sealed class GatedTool : ITool
    {
        private readonly TaskCompletionSource _open = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public string Name => "gated_tool";

        public string DisplayName => "gated_tool";

        public string Description => "测试用的工具";

        public string ParametersSchema => "{\"type\":\"object\"}";

        public ToolRisk Risk => ToolRisk.LocalRead;

        public TimeSpan Timeout => TimeSpan.FromMinutes(1);

        public void Open() => _open.TrySetResult();

        public Task<bool> IsAvailableAsync(ToolScope scope, CancellationToken cancellationToken) => Task.FromResult(true);

        public string Describe(JsonElement arguments) => string.Empty;

        public async Task<ToolOutput> ExecuteAsync(ToolScope scope, JsonElement arguments, CancellationToken cancellationToken)
        {
            Started.TrySetResult();
            await _open.Task.WaitAsync(cancellationToken);
            return new ToolOutput("完成", "完成", ResourceProvenance.Workspace, []);
        }
    }
}
