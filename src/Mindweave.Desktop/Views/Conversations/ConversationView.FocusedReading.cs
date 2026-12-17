using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Mindweave.Desktop.Views.Conversations;

public sealed partial class ConversationView
{
    public static readonly StyledProperty<bool> IsFocusedReadingProperty =
        AvaloniaProperty.Register<ConversationView, bool>(nameof(IsFocusedReading));

    public static readonly StyledProperty<bool> IsWritingProperty =
        AvaloniaProperty.Register<ConversationView, bool>(nameof(IsWriting));

    public static readonly StyledProperty<bool> CanFoldComposerProperty =
        AvaloniaProperty.Register<ConversationView, bool>(nameof(CanFoldComposer));

    public bool CanFoldComposer
    {
        get => GetValue(CanFoldComposerProperty);
        set => SetValue(CanFoldComposerProperty, value);
    }

    public bool IsFocusedReading
    {
        get => GetValue(IsFocusedReadingProperty);
        set => SetValue(IsFocusedReadingProperty, value);
    }

    public bool IsWriting
    {
        get => GetValue(IsWritingProperty);
        private set => SetValue(IsWritingProperty, value);
    }

    private void AttachFocusedReading()
    {
        ComposerHost.EditingRequested += (_, _) => IsWriting = IsFocusedReading;
        ComposerHost.Input.GotFocus += (_, _) => IsWriting = IsFocusedReading;
        ComposerHost.Input.TextChanged += (_, _) =>
        {
            if (IsFocusedReading && ComposerHost.Input.IsFocused && !string.IsNullOrEmpty(ComposerHost.Input.Text))
            {
                IsWriting = true;
            }
        };

        PropertyChanged += (_, change) =>
        {
            if (change.Property != IsFocusedReadingProperty)
            {
                return;
            }

            // A deliberate change of column can come straight after a wheel event. Take the current line
            // before layout, even while the usual delayed capture is pending. KeepReadingThrough reflows it.
            if (!_restoring && this.IsAttachedToVisualTree())
            {
                CapturePosition();
            }

            IsWriting = false;
            ArrangeTextColumn();
            if (IsFocusedReading)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    if (IsFocusedReading && Scroller.IsEffectivelyVisible && this.IsAttachedToVisualTree())
                    {
                        Scroller.Focus();
                    }
                }, DispatcherPriority.Loaded);
            }
        };
    }

    private void OnReadingReply(object? sender, RoutedEventArgs e) => ComposerHost.FocusInput();

    private void OnFoldReadingReply(object? sender, RoutedEventArgs e)
    {
        IsWriting = false;
        Scroller.Focus();
    }
}
