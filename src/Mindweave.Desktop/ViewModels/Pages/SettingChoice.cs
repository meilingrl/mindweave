using CommunityToolkit.Mvvm.ComponentModel;
using Mindweave.Desktop.Services;

namespace Mindweave.Desktop.ViewModels.Pages;

/// <summary>
/// The writes of one page's choices, one after another, so the last choice made is the one that stays.
/// </summary>
public sealed class SettingSaves
{
    /// <summary>Completes when the last choice made has been written (or failed).</summary>
    public Task Last { get; private set; } = Task.CompletedTask;

    internal void Enqueue(Func<Task> write, Action<bool> ended, string choice) => Last = AfterAsync(Last, write, ended, choice);

    private static async Task AfterAsync(Task previous, Func<Task> write, Action<bool> ended, string choice)
    {
        await previous;
        try
        {
            await write();
            ended(false);
        }
#pragma warning disable CA1031 // A choice that could not be saved is reported beside the setting; it still applies for this run.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed, choice);
            ended(true);
        }
    }
}

/// <summary>
/// One stored choice on a settings page (health check C3-3, C4-5): the value shown, what a failed save says beside it, the
/// read with its fallback, and the save. A choice applies at once and is saved in the background after the page's
/// previous one; one that could not be saved still applies until the application closes. A choice the reader makes
/// while a read is under way wins: the read never overwrites it.
/// </summary>
public sealed partial class SettingChoice<T> : ObservableObject
{
    private readonly string _name;
    private readonly T _fallback;
    private readonly Func<CancellationToken, Task<T>>? _read;
    private readonly Func<T, CancellationToken, Task> _write;
    private readonly string _saveFailed;
    private readonly SettingSaves _saves;
    private bool _chosen;
    private T _value;

    /// <param name="name">Names the choice in the log.</param>
    /// <param name="fallback">Shown before the first read, and when the stored choice cannot be read (as at startup).</param>
    /// <param name="read">Reads the stored choice; null when the owner reads it with others and passes it to <see cref="Show"/>.</param>
    /// <param name="write">Stores a choice.</param>
    /// <param name="saveFailed">What <see cref="Status"/> says when a save failed.</param>
    /// <param name="saves">The page's queue of writes; a choice of its own when null.</param>
    public SettingChoice(string name, T fallback, Func<CancellationToken, Task<T>>? read, Func<T, CancellationToken, Task> write, string saveFailed, SettingSaves? saves = null)
    {
        _name = name;
        _fallback = fallback;
        _read = read;
        _write = write;
        _saveFailed = saveFailed;
        _saves = saves ?? new SettingSaves();
        _value = fallback;
    }

    /// <summary>The choice shown. Setting it is the reader's choice: it is applied and saved.</summary>
    public T Value
    {
        get => _value;
        set
        {
            if (EqualityComparer<T>.Default.Equals(_value, value))
            {
                return;
            }

            _value = value;
            _chosen = true;
            OnPropertyChanged();
            Chosen?.Invoke(this, value);
            _saves.Enqueue(() => _write(value, CancellationToken.None), Ended, _name);
        }
    }

    /// <summary>Why the last save failed; null when it did not.</summary>
    [ObservableProperty]
    public partial string? Status { get; private set; }

    /// <summary>The reader chose a value: what applies it at once (a theme, the availability of other settings) listens.</summary>
    public event EventHandler<T>? Chosen;

    /// <summary>A save ended, failed or not; an owner that shares one status line between several actions listens.</summary>
    public event EventHandler<bool>? SaveEnded;

    /// <summary>Completes when the last choice of the page has been written (or failed).</summary>
    public Task Saving => _saves.Last;

    /// <summary>
    /// Reads the stored choice and shows it, unless the reader chose meanwhile. Unreadable means the fallback, as at
    /// startup.
    /// </summary>
    public async Task LoadAsync()
    {
        if (_read is null)
        {
            throw new InvalidOperationException($"The choice {_name} is read by its owner and shown with Show.");
        }

        BeginLoad();
        T stored;
        try
        {
            stored = await _read(CancellationToken.None);
        }
#pragma warning disable CA1031 // Unreadable means the default, as at startup.
        catch (Exception swallowed)
#pragma warning restore CA1031
        {
            DesktopLog.Swallowed(swallowed, "Load" + _name);
            stored = _fallback;
        }

        Show(stored);
    }

    /// <summary>A read begins: a choice the reader makes from now on wins over what it brings.</summary>
    public void BeginLoad() => _chosen = false;

    /// <summary>Shows what a read brought, without applying or saving it, unless the reader chose since the read began.</summary>
    public void Show(T stored)
    {
        if (_chosen || EqualityComparer<T>.Default.Equals(Value, stored))
        {
            return;
        }

        // Not through the setter: a stored value is neither a choice nor saved again.
        _value = stored;
        OnPropertyChanged(nameof(Value));
    }

    private void Ended(bool failed)
    {
        Status = failed ? _saveFailed : null;
        SaveEnded?.Invoke(this, failed);
    }
}
