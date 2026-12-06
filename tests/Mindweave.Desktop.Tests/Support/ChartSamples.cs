using Avalonia;
using Mindweave.Desktop.Charts;

namespace Mindweave.Desktop.Tests;

/// <summary>Mermaid text of each kind the app draws, the way models write it (requirements §10.4.7).</summary>
internal static class ChartSamples
{
    public const string Flowchart = """
        flowchart TD
            A[用户提问] --> B{需要图表吗？}
            B -->|是| C[模型写 Mermaid 文字]
            B -->|否| D[普通回答]
            C --> E([Mindweave 在本机绘制])
            D --> F((结束))
            E --> F
        """;

    public const string FlowchartGroups = """
        graph LR
            subgraph 客户端
                UI[界面] --> VM(视图模型)
            end
            subgraph 服务
                API[[接口]] --> DB[(数据库)]
            end
            VM -- 请求 --> API
            DB -.-> VM
            style UI fill:#f9f,stroke:#333
            click UI "https://example.com" "Open"
        """;

    public const string Sequence = """
        sequenceDiagram
            autonumber
            actor U as 用户
            participant M as Mindweave
            participant AI as 模型
            U->>M: 提问
            M->>AI: 发送问题与上下文
            loop 流式输出
                AI-->>M: 一段文字
            end
            alt 含 Mermaid 块
                M->>M: 在本机绘制图表
            else 普通文字
                M->>U: 显示回答
            end
            Note over M,AI: 不运行任何来自模型的代码
        """;

    public const string Mindmap = """
        mindmap
          root((光合作用))
            原料
              二氧化碳
              水
            条件
              光照
              叶绿体
            产物
              葡萄糖
              氧气
            意义
              能量来源
        """;

    public const string Timeline = """
        timeline
            title 铁路的发展
            section 蒸汽时代
              1825 : 斯托克顿—达灵顿铁路
              1830 : 利物浦—曼彻斯特铁路
            section 电力与高速
              1964 : 东海道新干线
              2008 : 京津城际 : 时速 350 公里
        """;

    public const string Pie = """
        pie showData
            title 一天的时间
            "睡眠" : 8
            "工作" : 8
            "学习" : 3
            "通勤" : 1.5
            "其他" : 3.5
        """;

    public const string XyChart = """
        xychart-beta
            title "每月阅读时长"
            x-axis [一月, 二月, 三月, 四月, 五月, 六月]
            y-axis "小时" 0 --> 40
            bar [12, 18, 25, 21, 30, 34]
            line [12, 18, 25, 21, 30, 34]
        """;

    public static IReadOnlyList<(string Name, string Text)> All { get; } =
    [
        ("flowchart", Flowchart),
        ("flowchart-groups", FlowchartGroups),
        ("sequence", Sequence),
        ("mindmap", Mindmap),
        ("timeline", Timeline),
        ("pie", Pie),
        ("xychart", XyChart),
    ];

    /// <summary>Text measured as fixed-width characters, for layout tests without fonts.</summary>
    public static class FixedMeasure
    {
        public static Size Measure(string text, TextStyle style, double maxWidth)
        {
            var perChar = 7 * style.Scale;
            var lineHeight = 17 * style.Scale;
            var perLine = double.IsInfinity(maxWidth) ? int.MaxValue : Math.Max(1, (int)(maxWidth / perChar));
            var lines = 0;
            var widest = 0;
            foreach (var line in text.Split('\n'))
            {
                var count = Math.Max(1, (int)Math.Ceiling((double)Math.Max(1, line.Length) / perLine));
                lines += count;
                widest = Math.Max(widest, Math.Min(line.Length, perLine));
            }

            return new Size(widest * perChar, lines * lineHeight);
        }
    }
}
