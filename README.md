# Mindweave

An AI conversation and exploration tool for everyday personal curiosity and for non-specialist study of a topic.

macOS is the main platform for development and use. Windows 11 x64 is the secondary platform, for support and demos. What the product does is in the [requirements](docs/requirements.md).

The interface starts in English, the first time too. To use Chinese, choose 简体中文 on the first page of the introduction, or later in Settings › Appearance › Language.

**Repository:** [GitHub repository](https://github.com/meilingrl/mindweave), public. **Licence:** [Apache-2.0](LICENSE). For how to build, run and test, see the [run guide](docs/design/run-guide.md).

To install Mindweave, see [Installing Mindweave](docs/install.md). How to use it is in the [user guide](docs/user-guide.md).

What using it takes: the downloads run on a Mac with Apple silicon and macOS 15 or later, and on Windows 11 x64. You can also build Mindweave yourself with the .NET SDK 10.0.405 or a later 10.0.4xx patch (see the run guide). To ask questions you need a model service: the address, model name and API key of a service that speaks Chat Completions, Messages or Responses (for example DeepSeek). Or you can use a model server on your own computer, such as Ollama, which needs no key. Without one, the app still opens and shows existing content; only asking does not work.

## Suggested reading order

| Entry | Purpose and scope |
| --- | --- |
| 1. [Product requirements and first-release scope](docs/requirements.md) | Current product behavior, core flows, the boundary between the first release and later work, and acceptance; answers "what to build" |
| 2. [Architecture and technical design](docs/architecture.md) | Current engineering responsibilities, navigation, data and lifecycles, saving the summary network (shown in the app as Mindweave), verification status and implementation to-dos; answers "how to build it" |
| 3. [Design philosophy](docs/philosophy.md) | Product values, interaction restraint, and the principles behind design trade-offs; answers "why it is shaped this way" |
| 4. [Run guide](docs/design/run-guide.md) | Building, testing, running, the data directory and releases |
| [Evolution directions and engineering guidance](docs/evolution.md) | The extension directions after the first release, the enabling seams and how work moves forward; directional guidance, not current requirements; adoption status is at the end |
| [Design history and historical records](docs/history/design-history.md) | Comparison of old routes, stage stopping points, prototype acceptance, and where review decisions came from; read as needed, not a current to-do list |
| [Detailed-design readiness review](docs/reviews/claude-design-readiness-20261024-172436/README.md) | Independent review of 2026-10-24: issue grading, versions v1–v4, the record of the owner's decisions, and the [detailed-design handoff](docs/reviews/claude-design-readiness-20261024-172436/detailed-design-handoff.md); v4 has been written back into the current requirements and architecture, and the handoff is not an authorization to develop |
| [Independent design review](docs/reviews/review-20261023-023314-sgt/README.md) | Continues the layered navigation: the frozen five rounds of reports, versions, and the sources of the D1–D8 discussions; adjustments confirmed later follow the current requirements and architecture |

Product code is in `src/`, tests are in `tests/`, and build and packaging scripts are in `scripts/`; prototypes are kept separately.

Requirements and architecture are each maintained by their own responsibility and avoid copying each other's full details. Historical records keep the conclusions of their time; an old "to be decided" does not override a later decision. When a conflict is found, go back to the explicit decision, and do not widen the scope on your own.

## Verification assets

Only the entry points are listed here, not their internal lists. Usage, versions and the limits of their evidence follow each one's own README.

| Entry | Purpose |
| --- | --- |
| [Avalonia chat prototype](prototypes/avalonia-chat/README.md) | Reference for chat visuals, branching from a selection, returning to the branch source, simulated streaming, and recovery |
| [LiveMarkdown component sample](prototypes/livemarkdown-chat/README.md) | Independent verification of selections across paragraphs, anchor checking, re-layout, and appending |
| [API compatibility probe](prototypes/responses-compat/README.md) | Record of small-scale protocol checks for Responses, Chat Completions and Messages (2026-10-23): the first two passed; the Messages check was blocked (HTTP 502) and decided nothing. The app's Messages support later passed three real checks against Anthropic's service. Stores no keys |
| [Icon style](prototypes/icon-style/README.md), [text typography](prototypes/text-spacing/README.md), [molecule layout](prototypes/molecule-layout/README.md) | What the owner judged the icons, the answer typography and the spatial view from |
| [App icon](prototypes/app-icon/README.md), [shared page](prototypes/share-page/README.md) | The visual baselines the owner chose: the app's icon, and the page a shared file shows in a browser |
| [Summary network interaction sample](prototypes/network-layout/README.md) | Kept as an interaction reference for layout browsing, drag pulling, and hover attraction |

A prototype passing does not mean that the official product, all platforms, or the course acceptance has passed, and it does not prove the value of delayed review. The samples are not being extended for now, and the product is not developed directly along the samples by default.
