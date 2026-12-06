using CommunityToolkit.Mvvm.ComponentModel;
using Mindweave.Desktop.Navigation;

namespace Mindweave.Desktop.ViewModels;

/// <summary>The window's root content; the root navigator swaps it between startup, recovery, onboarding and workbench.</summary>
public sealed partial class RootViewModel(
    ExitCoordinator exit,
    WorkspaceDeletionViewModel workspaceDeletion,
    ConversationDeletionViewModel conversationDeletion,
    BackupRestoreViewModel backupRestore,
    BackupDeletionViewModel backupDeletion,
    EraseViewModel erase,
    EraseAllViewModel eraseAll,
    ShareViewModel share,
    ImportViewModel import,
    ManualBackupViewModel manualBackup,
    DiagnosticPackageViewModel diagnosticPackage,
    IEnumerable<IWindowDialog> dialogs,
    Services.Zoom zoom) : ViewModelBase, IRootNavigator
{
    /// <summary>Every dialog over the window, the named ones below among them: what the language switch asks (health check C1-5).</summary>
    public IReadOnlyList<IWindowDialog> Dialogs { get; } = [.. dialogs];

    /// <summary>The zoom of every window (requirements §10.12): the window's keys change it, and its percentage shows briefly.</summary>
    public Services.Zoom Zoom { get; } = zoom;

    /// <summary>The exit sequence every way of quitting goes through; its task prompt and save failure overlay any root page.</summary>
    public ExitCoordinator Exit { get; } = exit;

    /// <summary>The delete-a-workspace dialog over the workbench (S7 round 4).</summary>
    public WorkspaceDeletionViewModel WorkspaceDeletion { get; } = workspaceDeletion;

    /// <summary>Deleting conversations with their branches and summaries, or a sidebar selection (requirements v0.12 §8.2).</summary>
    public ConversationDeletionViewModel ConversationDeletion { get; } = conversationDeletion;

    /// <summary>Restoring a backup from inside the application (2026-11-12).</summary>
    public BackupRestoreViewModel BackupRestore { get; } = backupRestore;

    /// <summary>Deleting backups from the storage page (2026-11-12).</summary>
    public BackupDeletionViewModel BackupDeletion { get; } = backupDeletion;

    /// <summary>Erasing deleted content for good, from the storage page (requirements §10.8).</summary>
    public EraseViewModel Erase { get; } = erase;

    /// <summary>Erasing all data, a reset to first launch, from the storage page (requirements v0.38 §10.8).</summary>
    public EraseAllViewModel EraseAll { get; } = eraseAll;

    /// <summary>Sharing a thinking path as a file (docs/design/sharing.md §6.3).</summary>
    public ShareViewModel Share { get; } = share;

    /// <summary>Bringing a shared file in (docs/design/sharing-import.md §5).</summary>
    public ImportViewModel Import { get; } = import;

    /// <summary>Saving a manual backup (docs/design/sharing-backup.md §5).</summary>
    public ManualBackupViewModel ManualBackup { get; } = manualBackup;

    /// <summary>Saving a diagnostic package (D2 §2.2), from 诊断 or the recovery page.</summary>
    public DiagnosticPackageViewModel DiagnosticPackage { get; } = diagnosticPackage;

    [ObservableProperty]
    public partial ViewModelBase? Current { get; private set; }

    public void Show(ViewModelBase page)
    {
        ArgumentNullException.ThrowIfNull(page);
        Current = page;
    }
}
