# Mindweave

[English](README.md) | 简体中文

面向个人日常好奇与非专业专题学习的 AI 对话探索工具。

macOS 是主要的开发与使用平台。Windows 11 x64 是次要平台，用于支持与演示。产品做什么，见[需求](docs/requirements.md)（英文）。

界面默认是英文，首次启动也一样。要用中文，在首次引导的第一页选“简体中文”，或在“设置 › 外观 › 语言”中选择。

**仓库：** [GitHub 仓库](https://github.com/meilingrl/mindweave)，公开。**许可证：** [Apache-2.0](LICENSE)。怎样构建、运行与测试，见[运行说明](docs/design/run-guide.md)（英文）。

怎样安装，见[安装 Mindweave](docs/install.md)（英文）；怎样使用，见[用户指南](docs/user-guide.md)（英文）。

使用它需要什么：下载版可在搭载 Apple 芯片、macOS 15 或更高版本的 Mac 上运行，也可在 Windows 11 x64 上运行。也可以用 .NET SDK 10.0.405 或更新的 10.0.4xx 补丁版本自行构建（见运行说明）。提问需要一个模型服务：兼容 Chat Completions、Messages 或 Responses 的服务（例如 DeepSeek）的地址、模型名称和 API 密钥，或者你自己电脑上的模型服务器，例如 Ollama，它不需要密钥。没有模型服务，应用也能打开、浏览已有内容，只是不能提问。

## 建议阅读顺序

| 入口 | 用途与范围 |
| --- | --- |
| 1. [产品需求与首版范围](docs/requirements.md)（英文） | 现行产品行为、核心流程、首版与后续工作的边界，以及验收；回答“做什么” |
| 2. [架构与技术方案](docs/architecture.md)（英文） | 现行工程职责、导航、数据与生命周期、总结网络（界面中显示为 Mindweave）的保存、验证状态及实施待办；回答“如何实现” |
| 3. [设计理念](docs/philosophy.md)（英文） | 产品价值、交互上的克制，以及设计取舍背后的原则；回答“为什么是这个样子” |
| 4. [运行说明](docs/design/run-guide.md)（英文） | 构建、测试、运行、数据目录与发布 |
| [演进方向与工程指引](docs/evolution.md)（英文） | 首版之后的扩展方向、前置接缝与推进方式；方向性指引，不是现行需求；采纳状态见文末 |
| [设计沿革与历史记录](docs/history/design-history.md) | 旧路线比较、阶段停止点、原型验收，以及复审决定的来由；按需查阅，不作为现行待办 |
| [详细设计就绪审查](docs/reviews/claude-design-readiness-20261024-172436/README.md) | 2026-10-24 的独立审查：问题分级、v1–v4 版本、项目所有者的决定记录，以及[详细设计交接](docs/reviews/claude-design-readiness-20261024-172436/detailed-design-handoff.md)；v4 已写回现行需求与架构，交接不是开发授权 |
| [独立设计复审](docs/reviews/review-20261023-023314-sgt/README.md) | 继续分层导航：冻结的五轮报告、版本，以及 D1–D8 讨论的来源；后来确认的调整以现行需求与架构为准 |

产品代码在 `src/`，测试在 `tests/`，构建与打包脚本在 `scripts/`；原型另行保留。

需求与架构各按职责维护，避免互相复制完整细节。历史记录保留当时的结论；旧的“待定”不覆盖后来的决定。发现冲突时，回查明确的决定，不自行扩大范围。

## 验证资产

这里只列入口，不展开内部清单。用法、版本与证据边界，以各自的 README 为准。

| 入口 | 用途 |
| --- | --- |
| [Avalonia 聊天原型](prototypes/avalonia-chat/README.md) | 聊天视觉、从选区创建分支、返回来源、模拟流式输出与恢复的参考 |
| [LiveMarkdown 组件小样](prototypes/livemarkdown-chat/README.md) | 跨段选区、来源锚点校验、重排与追加的独立验证 |
| [API 兼容探针](prototypes/responses-compat/README.md) | Responses、Chat Completions 与 Messages 的小规模协议验证记录（2026-10-23）：前两者通过；Messages 那次受阻（HTTP 502），未能判定。应用的 Messages 支持后来在 Anthropic 的服务上通过了三次真实检查。不存密钥 |
| [图标风格](prototypes/icon-style/README.md)、[正文排版](prototypes/text-spacing/README.md)（英文）、[分子布局](prototypes/molecule-layout/README.md)（英文） | 项目所有者评判图标、回答排版与“空间”视图时所依据的原型 |
| [应用图标](prototypes/app-icon/README.md)（英文）、[分享页面](prototypes/share-page/README.md)（英文） | 项目所有者选定的视觉基准：应用图标，以及分享文件在浏览器中显示的页面 |
| [总结网络交互样例](prototypes/network-layout/README.md) | 保留为布局浏览、拖动牵引与悬停吸引的交互参考 |

原型通过，不等于正式产品、全部平台或课程验收通过，也不证明隔几天再回来看的价值。暂不继续扩展这些样例；默认也不沿样例直接开发产品。
