using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Mindweave.Desktop.ViewModels.Pages;

namespace Mindweave.Desktop.Views.Pages;

/// <summary>
/// The model connection's fields (settings and first-run onboarding). The keyboard and pointer handling lives here
/// because it is about the controls, not the settings: the model field opens, steps through and accepts the fetched
/// suggestions (the filtering itself is the view model's). The list behaves like a drop-down: the arrow toggles it,
/// Escape closes it, and it closes when focus leaves the field.
/// </summary>
public sealed partial class ModelSettingsForm : UserControl
{
    /// <summary>Whether the connection name and context capacity are shown (settings: yes; onboarding: no).</summary>
    public static readonly StyledProperty<bool> ShowsDetailsProperty =
        AvaloniaProperty.Register<ModelSettingsForm, bool>(nameof(ShowsDetails), defaultValue: true);

    private TopLevel? _topLevel;

    /// <summary>Whether the list was open when the press on the arrow began (light dismiss closes it before the click).</summary>
    private bool _listOpenAtTogglePress;

    public ModelSettingsForm()
    {
        InitializeComponent();
        ModelBox.AddHandler(KeyDownEvent, OnModelKeyDown, RoutingStrategies.Tunnel);
        ModelBox.AddHandler(PointerReleasedEvent, OnModelBoxReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        ModelBox.GotFocus += OnModelBoxFocused;
        ModelBox.LostFocus += OnModelBoxLostFocus;
        ModelList.AddHandler(PointerReleasedEvent, OnSuggestionReleased, RoutingStrategies.Bubble, handledEventsToo: true);
        ModelPopup.Opened += OnModelListOpened;
        foreach (var picker in new[] { ProviderPicker, ProtocolPicker })
        {
            picker.AddHandler(KeyDownEvent, OnPickerKeyDown, RoutingStrategies.Tunnel);
            picker.AddHandler(PointerWheelChangedEvent, OnPickerWheel, RoutingStrategies.Tunnel);
            picker.SelectionChanged += OnPickerSelectionChanged;
        }

        ProviderPicker.ContainerPrepared += (_, e) => MarkPreset(e.Container);
        ProviderPicker.DropDownOpened += (_, _) =>
        {
            foreach (var container in ProviderPicker.GetRealizedContainers())
            {
                MarkPreset(container);
            }
        };
    }

    public bool ShowsDetails
    {
        get => GetValue(ShowsDetailsProperty);
        set => SetValue(ShowsDetailsProperty, value);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ShowsDetailsProperty)
        {
            DetailRows.IsVisible = change.GetNewValue<bool>();
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);

        // Registered before the popup's own light-dismiss handler (added each time it opens), so this sees the state first.
        _topLevel = TopLevel.GetTopLevel(this);
        _topLevel?.AddHandler(PointerPressedEvent, OnWindowPointerPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _topLevel?.RemoveHandler(PointerPressedEvent, OnWindowPointerPressed);
        _topLevel = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnWindowPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.Source is Visual source && IsOnToggle(source))
        {
            _listOpenAtTogglePress = Model?.IsModelListOpen == true;
        }
    }

    private bool IsOnToggle(Visual source) => source == ModelListToggle || ModelListToggle.IsVisualAncestorOf(source);

    private ModelSettingsViewModel? Model => DataContext as ModelSettingsViewModel;

    private void OnModelListToggle(object? sender, RoutedEventArgs e)
    {
        if (Model is not { } model)
        {
            return;
        }

        if (model.IsModelListOpen || _listOpenAtTogglePress)
        {
            _listOpenAtTogglePress = false;
            model.IsModelListOpen = false;
        }
        else
        {
            model.OpenModelList();
            ModelBox.Focus();
        }
    }

    private void OnModelBoxReleased(object? sender, PointerReleasedEventArgs e)
    {
        // The arrow inside the field decides for itself.
        if (Model is { IsModelListOpen: false } model && !(e.Source is Visual source && IsOnToggle(source)))
        {
            model.OpenModelList();
        }
    }

    private void OnModelBoxLostFocus(object? sender, RoutedEventArgs e)
    {
        // Tabbing or clicking elsewhere closes the list so it no longer covers the rows below; a press inside the list
        // itself keeps it (the choice is made on release).
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Visual;
        var insideList = focused is not null && ModelPopup.Child is { } child && (focused == child || child.IsVisualAncestorOf(focused));
        if (!insideList && Model is { IsModelListOpen: true } model)
        {
            model.IsModelListOpen = false;
        }
    }

    private void OnModelBoxFocused(object? sender, FocusChangedEventArgs e)
    {
        // Tabbing into the field shows the list; a click is handled on release (so it also works when already focused).
        if (e.NavigationMethod == NavigationMethod.Tab && Model is { IsModelListOpen: false } model)
        {
            model.OpenModelList();
        }
    }

    private void OnModelListOpened(object? sender, EventArgs e)
    {
        // Opened by 获取列表 (focus on that button): the field takes focus, so Escape, the arrow keys and Tab act on the list.
        if (!ModelBox.IsKeyboardFocusWithin)
        {
            ModelBox.Focus();
        }

        // The model already in the field is highlighted, so the arrow keys continue from it.
        ModelList.SelectedItem = Model is { } model && model.ModelSuggestions.Contains(model.Model) ? model.Model : null;
        if (ModelList.SelectedIndex >= 0)
        {
            ModelList.ScrollIntoView(ModelList.SelectedIndex);
        }
    }

    private void OnModelKeyDown(object? sender, KeyEventArgs e)
    {
        if (Model is not { } model)
        {
            return;
        }

        switch (e.Key)
        {
            case Key.Down when !model.IsModelListOpen:
                model.OpenModelList();
                e.Handled = model.IsModelListOpen;
                break;
            case Key.Down or Key.Up:
                var count = model.ModelSuggestions.Count;
                if (count > 0)
                {
                    var index = ModelList.SelectedIndex + (e.Key == Key.Down ? 1 : -1);
                    ModelList.SelectedIndex = Math.Clamp(index, 0, count - 1);
                    ModelList.ScrollIntoView(ModelList.SelectedIndex);
                }

                e.Handled = true;
                break;
            case Key.Enter when model.IsModelListOpen && ModelList.SelectedItem is string chosen:
                Choose(model, chosen);
                e.Handled = true;
                break;
            case Key.Escape when model.IsModelListOpen:
                model.IsModelListOpen = false;
                e.Handled = true;
                break;
        }
    }

    /// <summary>
    /// Whether an item of the provider or protocol picker can be chosen: Messages, and a preset whose protocol is Messages, are
    /// not while the connection holds an embedding model (requirements §10.11.3, item 1).
    /// </summary>
    private bool IsChoosable(object? item) => item switch
    {
        ProtocolChoice protocol => protocol.IsEnabled,
        ProviderPreset preset => Model?.CanChoosePreset(preset) != false,
        _ => true,
    };

    /// <summary>A preset's item is not enabled while it cannot be chosen; its tooltip says why, as the protocol picker's does.</summary>
    private void MarkPreset(Control container)
    {
        if (ProviderPicker.ItemFromContainer(container) is ProviderPreset preset && Model is { } model)
        {
            container.IsEnabled = model.CanChoosePreset(preset);
            ToolTip.SetTip(container, model.PresetBlockedReason(preset));
            ToolTip.SetShowOnDisabled(container, true);
        }
    }

    /// <summary>
    /// Up and Down on a closed picker move to the next item that can be chosen. The picker's own step does not skip a disabled
    /// item while it is closed, since no item has a container then.
    /// </summary>
    private void OnPickerKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is ComboBox { IsDropDownOpen: false } picker && e.KeyModifiers == KeyModifiers.None && e.Key is Key.Down or Key.Up)
        {
            Step(picker, e.Key == Key.Down ? 1 : -1);
            e.Handled = true;
        }
    }

    /// <summary>The wheel on a focused, closed picker steps the same way: down to the next item, up to the one before.</summary>
    private void OnPickerWheel(object? sender, PointerWheelEventArgs e)
    {
        if (sender is ComboBox { IsDropDownOpen: false, IsFocused: true } picker && e.Delta.Y != 0)
        {
            Step(picker, e.Delta.Y < 0 ? 1 : -1);
            e.Handled = true;
        }
    }

    /// <summary>Selects the nearest item in <paramref name="direction"/> that can be chosen; at the end of the list nothing moves.</summary>
    private void Step(ComboBox picker, int direction)
    {
        for (var i = picker.SelectedIndex + direction; i >= 0 && i < picker.ItemCount; i += direction)
        {
            if (IsChoosable(picker.Items[i]))
            {
                picker.SelectedIndex = i;
                return;
            }
        }
    }

    /// <summary>
    /// An item that cannot be chosen may still land in a picker by another way (typing its first letter, say). The view model
    /// keeps what it had, but the binding ignores a change notice raised inside its own write, so the picker would show what
    /// is not kept. It goes back here, after the write. A protocol that is not enabled but stored, or a preset matched by its
    /// typed address, stays shown.
    /// </summary>
    private void OnPickerSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (sender is not ComboBox picker || Model is not { } model || IsChoosable(picker.SelectedItem))
        {
            return;
        }

        object? kept = picker == ProtocolPicker ? model.SelectedProtocol : model.SelectedProvider;
        if (!Equals(picker.SelectedItem, kept))
        {
            Dispatcher.UIThread.Post(() => picker.SelectedItem = kept);
        }
    }

    private void OnSuggestionReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (Model is { } model && e.Source is Visual source
            && (source as ListBoxItem ?? source.FindAncestorOfType<ListBoxItem>()) is { Content: string chosen })
        {
            Choose(model, chosen);
            e.Handled = true;
        }
    }

    private void Choose(ModelSettingsViewModel model, string chosen)
    {
        model.ChooseModelCommand.Execute(chosen);
        ModelBox.CaretIndex = ModelBox.Text?.Length ?? 0;
    }
}
