using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using Mindweave.Desktop.ViewModels;

namespace Mindweave.Desktop.Views;

/// <summary>The confirmation for deleting conversations (requirements §8.2): when it opens, 取消 takes the keyboard; Enter and Esc cancel.</summary>
public sealed partial class ConversationDeletionView : UserControl
{
    private ConversationDeletionViewModel? _model;

    public ConversationDeletionView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_model is not null)
        {
            _model.PropertyChanged -= OnModelChanged;
        }

        _model = DataContext as ConversationDeletionViewModel;
        if (_model is not null)
        {
            _model.PropertyChanged += OnModelChanged;
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ConversationDeletionViewModel.IsOpen) && _model?.IsOpen == true)
        {
            Dispatcher.UIThread.Post(() => ConversationDeleteCancel.Focus());
        }
    }
}
