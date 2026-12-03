using Mindweave.Desktop.ViewModels.Pages;

namespace Mindweave.Desktop.Tests;

/// <summary>
/// One stored choice on a settings page (health check C3-3, C4-5): a choice applies and is saved; a stored value is only
/// shown; a choice made while a read is under way wins over what the read brings; a failed save says so beside it.
/// </summary>
public class SettingChoiceTests
{
    [Fact]
    public async Task A_choice_made_while_the_read_is_under_way_wins_and_is_saved()
    {
        var store = new Store<bool>(true) { Delayed = new TaskCompletionSource() };
        var choice = store.Choice(fallback: true);
        var applied = new List<bool>();
        choice.Chosen += (_, value) => applied.Add(value);

        var loading = choice.LoadAsync();
        choice.Value = false;
        store.Delayed.SetResult();
        await loading;
        await choice.Saving;

        Assert.False(choice.Value);
        Assert.Equal([false], store.Written);
        Assert.Equal([false], applied);
    }

    [Fact]
    public async Task A_stored_value_is_shown_but_neither_applied_nor_saved_again()
    {
        var store = new Store<string>("stored");
        var choice = store.Choice(fallback: string.Empty);
        var applied = 0;
        choice.Chosen += (_, _) => applied++;
        var raised = new List<string?>();
        choice.PropertyChanged += (_, e) => raised.Add(e.PropertyName);

        await choice.LoadAsync();

        Assert.Equal("stored", choice.Value);
        Assert.Contains(nameof(choice.Value), raised);
        Assert.Empty(store.Written);
        Assert.Equal(0, applied);
    }

    [Fact]
    public async Task A_read_after_a_choice_shows_what_is_stored_again()
    {
        var store = new Store<int>(1);
        var choice = store.Choice(fallback: 0);
        choice.Value = 2;
        await choice.Saving;
        store.Stored = 3;

        await choice.LoadAsync();

        Assert.Equal(3, choice.Value);
    }

    [Fact]
    public async Task An_unreadable_choice_shows_its_fallback()
    {
        var store = new Store<bool>(true) { FailsRead = true };
        var choice = store.Choice(fallback: false);

        await choice.LoadAsync();

        Assert.False(choice.Value);
    }

    [Fact]
    public async Task A_failed_save_says_so_beside_the_choice_and_the_next_saved_one_clears_it()
    {
        var store = new Store<bool>(false) { FailsWrite = true };
        var choice = store.Choice(fallback: false);
        var ended = new List<bool>();
        choice.SaveEnded += (_, failed) => ended.Add(failed);

        choice.Value = true;
        await choice.Saving;
        Assert.True(choice.Value);
        Assert.Equal("failed", choice.Status);

        store.FailsWrite = false;
        choice.Value = false;
        await choice.Saving;
        Assert.Null(choice.Status);
        Assert.Equal([true, false], ended);
    }

    [Fact]
    public async Task The_choices_of_one_page_are_saved_one_after_another_in_the_order_made()
    {
        var saves = new SettingSaves();
        var order = new List<string>();
        var first = new TaskCompletionSource();
        var a = new SettingChoice<int>("a", 0, null, async (v, _) => { await first.Task; order.Add("a" + v); }, "failed", saves);
        var b = new SettingChoice<int>("b", 0, null, (v, _) => { order.Add("b" + v); return Task.CompletedTask; }, "failed", saves);

        a.Value = 1;
        b.Value = 2;
        Assert.Empty(order);
        first.SetResult();
        await saves.Last;

        Assert.Equal(["a1", "b2"], order);
    }

    private sealed class Store<T>(T stored)
    {
        public T Stored { get; set; } = stored;

        public TaskCompletionSource? Delayed { get; init; }

        public bool FailsRead { get; init; }

        public bool FailsWrite { get; set; }

        public List<T> Written { get; } = [];

        public SettingChoice<T> Choice(T fallback) => new("test", fallback, ReadAsync, WriteAsync, "failed");

        private async Task<T> ReadAsync(CancellationToken cancellationToken)
        {
            if (Delayed is { } delayed)
            {
                await delayed.Task;
            }

            return FailsRead ? throw new IOException("unreadable") : Stored;
        }

        private Task WriteAsync(T value, CancellationToken cancellationToken)
        {
            if (FailsWrite)
            {
                throw new IOException("unwritable");
            }

            Written.Add(value);
            Stored = value;
            return Task.CompletedTask;
        }
    }
}
