namespace Mindweave.Desktop.ViewModels;

/// <summary>
/// A dialog drawn over the window (health check C1-5). The root holds every one of them in <see cref="RootViewModel.Dialogs"/>,
/// and the language switch asks that list, not a list of names, whether the view may be rebuilt now.
/// </summary>
public interface IWindowDialog
{
    /// <summary>The dialog is shown.</summary>
    bool IsOpen { get; }

    /// <summary>The dialog's work runs, shown or not; rebuilding the view under it would lose what it shows.</summary>
    bool IsBusy { get; }
}
