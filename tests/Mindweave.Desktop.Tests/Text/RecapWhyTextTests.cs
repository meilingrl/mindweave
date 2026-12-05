using Mindweave.Application.Languages;
using Mindweave.Application.Recaps;
using Mindweave.Desktop.Text;

namespace Mindweave.Desktop.Tests.Text;

/// <summary>
/// Why a recap was written, as its line says it (requirements §10.10.1, D-060): the actions in a fixed order joined by
/// " · ", or that it was asked for, or "many questions" for one written before reasons were kept; in both languages.
/// </summary>
[Collection(LanguageTests.Name)]
public class RecapWhyTextTests
{
    [Fact]
    public void The_reason_names_the_actions_in_a_fixed_order_in_chinese_and_english()
    {
        var all = new RecapReason(Summarized: true, Branches: 2, CameBack: 3, Quoted: 1);
        try
        {
            CurrentLanguage.Set(UiLanguage.Chinese);
            Assert.Equal("为什么写：已总结 · 分出 2 个探索 · 隔段时间回来 3 次 · 在别处引用 1 次", UiText.RecapWhy(all));
            Assert.Equal("为什么写：分出 1 个探索 · 隔段时间回来 1 次", UiText.RecapWhy(new RecapReason(false, 1, 1, 0)));
            Assert.Equal("为什么写：你要求写的", UiText.RecapWhy(RecapReason.AskedFor));
            Assert.Equal("为什么写：提问较多", UiText.RecapWhy(null));

            CurrentLanguage.Set(UiLanguage.English);
            Assert.Equal("Why: summarized · 2 branches · came back 3 times · quoted once", UiText.RecapWhy(all));
            Assert.Equal("Why: 1 branch · came back twice", UiText.RecapWhy(new RecapReason(false, 1, 2, 0)));
            Assert.Equal("Why: you asked for it", UiText.RecapWhy(RecapReason.AskedFor));
            Assert.Equal("Why: many questions", UiText.RecapWhy(null));
        }
        finally
        {
            CurrentLanguage.Set(UiLanguage.Chinese);
        }
    }
}
