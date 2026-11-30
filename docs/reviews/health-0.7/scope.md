# Where each reviewer starts

Drawn at the audited commit. A list is where a reviewer starts, not a fence (design §4). Lines count code files under the path. For P1 to P5 the tests of the listed code are part of the list.

## P1 Stored data survives every upgrade, backup, restore and erase

| Path | Lines |
| --- | --- |
| `src/Mindweave.Infrastructure/Sqlite` | 8,691 |
| `src/Mindweave.Application/Storage` | 1,779 |
| `src/Mindweave.Application/Startup` | 730 |
| `src/Mindweave.Infrastructure/Resources` | 1,018 |
| `src/Mindweave.Infrastructure/Hosting` | 549 |
| `src/Mindweave.Application/Startup/EraseAll.cs` | 90 |
| `src/Mindweave.Desktop/AppHost.cs` | 348 |
| `src/Mindweave.Desktop/CompositionRoot.cs` | 213 |
| `src/Mindweave.Desktop/Services/LanguageSwitch.cs` | 398 |
| `src/Mindweave.Desktop/Text/UiText.EraseAll.cs` | 114 |
| `src/Mindweave.Desktop/ViewModels/BackupDialogs.cs` | 379 |
| `src/Mindweave.Desktop/ViewModels/EraseAllViewModel.cs` | 187 |
| `src/Mindweave.Desktop/ViewModels/EraseViewModel.cs` | 320 |
| `src/Mindweave.Desktop/ViewModels/ExitCoordinator.cs` | 452 |
| `src/Mindweave.Desktop/ViewModels/Pages/StorageDetailsViewModel.cs` | 249 |
| `src/Mindweave.Desktop/ViewModels/RootViewModel.cs` | 61 |
| `src/Mindweave.Desktop/Views/EraseAllView.axaml.cs` | 37 |
| `src/Mindweave.Desktop/Views/EraseView.axaml.cs` | 41 |
| `src/Mindweave.Infrastructure/ApplicationServices.cs` | 146 |

Total: 15,802 lines.

## P2 What leaves or enters the app is safe and correct

| Path | Lines |
| --- | --- |
| `src/Mindweave.Infrastructure/Share` | 1,187 |
| `src/Mindweave.Infrastructure/Import` | 321 |
| `src/Mindweave.Infrastructure/ManualBackup` | 983 |
| `src/Mindweave.Infrastructure/Diagnostics` | 159 |
| `src/Mindweave.Infrastructure/Export` | 184 |
| `src/Mindweave.Application/Share` | 560 |
| `src/Mindweave.Application/Exchange` | 360 |
| `src/Mindweave.Application/Import` | 622 |
| `src/Mindweave.Application/ManualBackup` | 1,042 |
| `src/Mindweave.Application/Diagnostics` | 791 |
| `src/Mindweave.Application/Export` | 365 |

Total: 6,574 lines.

## P3 Keys stay safe and go only where the user chose

| Path | Lines |
| --- | --- |
| `src/Mindweave.Infrastructure/Credentials` | 670 |
| `src/Mindweave.Application/Credentials` | 517 |
| `src/Mindweave.Application/Models` | 748 |
| `src/Mindweave.Application/Preferences` | 866 |
| `src/Mindweave.Infrastructure/Ai` | 2,067 |
| `src/Mindweave.Application/Tools/Mcp` | 1,717 |
| `src/Mindweave.Desktop/ViewModels/Pages/ModelSettingsViewModel.cs` | 863 |

Total: 7,448 lines.

## P4 A run always ends in a state the user can read and continue

| Path | Lines |
| --- | --- |
| `src/Mindweave.Application/Conversations` | 6,425 |
| `src/Mindweave.Application/Runs` | 115 |
| `src/Mindweave.Application/Tools` | 3,824 |
| `src/Mindweave.Application/Ai` | 343 |
| `src/Mindweave.Infrastructure/Ai` | 2,067 |
| `src/Mindweave.Infrastructure/Tools` | 1,979 |
| `src/Mindweave.Core/Runs` | 129 |

Total: 14,882 lines.

## P5 The model receives what the user thinks it receives

| Path | Lines |
| --- | --- |
| `src/Mindweave.Core/Context` | 905 |
| `src/Mindweave.Core/Branches` | 202 |
| `src/Mindweave.Core/Summaries` | 282 |
| `src/Mindweave.Core/Conversations` | 899 |
| `src/Mindweave.Core/Resources` | 392 |
| `src/Mindweave.Application/Summaries` | 1,516 |
| `src/Mindweave.Application/Prompts` | 156 |
| `src/Mindweave.Application/Resources` | 802 |
| `src/Mindweave.Application/Conversations/AnswerRunner.Run.cs` | 990 |
| `src/Mindweave.Application/Conversations/AnswerRunner.cs` | 313 |
| `src/Mindweave.Application/Conversations/CachePoints.cs` | 71 |
| `src/Mindweave.Application/Conversations/ContextCompressor.cs` | 260 |
| `src/Mindweave.Application/Conversations/ConversationService.cs` | 1,119 |
| `src/Mindweave.Application/Conversations/GenerationRequests.cs` | 280 |
| `src/Mindweave.Application/Conversations/GenerationWork.cs` | 189 |
| `src/Mindweave.Application/Conversations/ResourceContext.cs` | 337 |

Total: 8,713 lines.

## P6 The safety net works

| Path | Lines |
| --- | --- |
| `tests/Mindweave.Testing` | 1,120 |
| `tests/Mindweave.TestHost` | 294 |
| `tests/Mindweave.Architecture.Tests` | 1,574 |
| `tests/Mindweave.Core.Tests` | 1,452 |
| `tests/Mindweave.Infrastructure.Tests` | 36,594 |
| `tests/Mindweave.Desktop.Tests` | 40,351 |
| `.github/workflows` | 266 |
| `scripts` | 2,047 |
| `docs/design/testing.md` | 55 |

Total: 83,753 lines.

## C1 Structure: layers, MVVM in fact, dependency webs, composition

| Path | Lines |
| --- | --- |
| `docs/reviews/health-0.7/facts/namespace-deps.csv` | 594 |
| `docs/reviews/health-0.7/facts/cycles.txt` | 60 |
| `docs/reviews/health-0.7/facts/fan-in.csv` | 51 |
| `docs/reviews/health-0.7/facts/types.csv` | 102 |
| `src/Mindweave.Desktop/CompositionRoot.cs` | 213 |
| `src/Mindweave.Desktop/AppHost.cs` | 348 |
| `src/Mindweave.Desktop/App.axaml.cs` | 130 |
| `src/Mindweave.Desktop/Program.cs` | 106 |
| `src/Mindweave.Infrastructure/ApplicationServices.cs` | 146 |
| `src/Mindweave.Infrastructure/InfrastructureServices.cs` | 106 |
| `src/Mindweave.Desktop/Navigation` | 1,034 |
| `src/Mindweave.Desktop/Services` | 1,553 |
| `src/Mindweave.Desktop/ViewModels/ViewModelBase.cs` | 5 |
| `tests/Mindweave.Architecture.Tests` | 1,574 |
| `docs/architecture.md` | 943 |

Total: 6,965 lines.

## C2 Hotspots in Application and Infrastructure

| Path | Lines |
| --- | --- |
| `docs/reviews/health-0.7/facts/hotspots.csv` | facts |
| `docs/reviews/health-0.7/facts/types.csv` | facts |
| `src/Mindweave.Application/Conversations/ConversationService.cs` | 1,119 |
| `src/Mindweave.Application/Conversations/AnswerRunner.Run.cs` | 990 |
| `src/Mindweave.Infrastructure/Ai/ChatCompletionsClient.cs` | 953 |
| `src/Mindweave.Application/Conversations/GenerationCoordinator.cs` | 769 |
| `src/Mindweave.Infrastructure/Sqlite/Migrations/SchemaMigrations.cs` | 852 |
| `src/Mindweave.Infrastructure/Sqlite/SqliteDatabase.cs` | 794 |
| `src/Mindweave.Application/Summaries/SummaryService.cs` | 521 |
| `src/Mindweave.Application/Models/ModelSettingsService.cs` | 641 |
| `src/Mindweave.Infrastructure/Sqlite/SqliteConversationStore.cs` | 695 |
| `src/Mindweave.Infrastructure/Sqlite/SqliteBackupFiles.cs` | 646 |
| `src/Mindweave.Infrastructure/ApplicationServices.cs` | 146 |
| `src/Mindweave.Infrastructure/Sqlite/SqlNames.cs` | 447 |

Total: 8,573 lines.

## C3 Hotspots in Desktop

| Path | Lines |
| --- | --- |
| `docs/reviews/health-0.7/facts/hotspots.csv` | facts |
| `docs/reviews/health-0.7/facts/types.csv` | facts |
| `src/Mindweave.Desktop/ViewModels/Pages/SummaryNetworkHomeViewModel.cs` | 1,272 |
| `src/Mindweave.Desktop/Views/Pages/SummaryNetworkCanvas.cs` | 1,260 |
| `src/Mindweave.Desktop/ViewModels/Conversations/ConversationViewModel.cs` | 759 |
| `src/Mindweave.Desktop/Views/Pages/SettingsHomeView.axaml` | 681 |
| `src/Mindweave.Desktop/Views/Conversations/ConversationView.axaml` | 487 |
| `src/Mindweave.Desktop/ViewModels/Pages/ModelSettingsViewModel.cs` | 863 |
| `src/Mindweave.Desktop/Views/Pages/SummaryNetworkHomeView.axaml` | 500 |
| `src/Mindweave.Desktop/ViewModels/Conversations/NewConversationViewModel.cs` | 598 |
| `src/Mindweave.Desktop/Views/Conversations/ConversationView.axaml.cs` | 674 |
| `src/Mindweave.Desktop/ViewModels/Conversations/ConversationListViewModel.cs` | 684 |
| `src/Mindweave.Desktop/ViewModels/Conversations/MessageItemViewModel.cs` | 523 |
| `src/Mindweave.Desktop/ViewModels/ShellViewModel.cs` | 444 |
| `src/Mindweave.Desktop/Views/ShellView.axaml` | 288 |
| `src/Mindweave.Desktop/ViewModels/Pages/SummaryViewModel.cs` | 693 |

Total: 9,726 lines.

## C4 Redundancy and missing abstractions

| Path | Lines |
| --- | --- |
| `docs/reviews/health-0.7/facts/clones.md` | 90 |
| `docs/reviews/health-0.7/facts/types.csv` | 102 |
| `src/Mindweave.Infrastructure/Sqlite` | 8,691 |
| `src/Mindweave.Infrastructure/Ai` | 2,067 |
| `src/Mindweave.Application/Conversations/TaskRunners.cs` | 286 |
| `src/Mindweave.Application/Recommendations` | 1,593 |
| `src/Mindweave.Application/SummaryLinks` | 1,098 |
| `src/Mindweave.Application/Workspaces` | 1,225 |
| `src/Mindweave.Application/Import` | 622 |
| `src/Mindweave.Application/ManualBackup` | 1,042 |
| `src/Mindweave.Desktop/ViewModels/Pages` | 8,998 |
| `src/Mindweave.Desktop/Views/Pages` | 6,964 |

Total: 32,778 lines.
