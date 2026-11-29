using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using Mindweave.Desktop.ViewModels;

namespace Mindweave.Desktop.Views;

/// <summary>The erase dialog (requirements §10.8): when it opens, 取消 takes the keyboard; Enter and Esc cancel.</summary>
public sealed partial class EraseView : UserControl
{
    private EraseViewModel? _model;

    public EraseView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_model is not null)
        {
            _model.PropertyChanged -= OnModelChanged;
        }

        _model = DataContext as EraseViewModel;
        if (_model is not null)
        {
            _model.PropertyChanged += OnModelChanged;
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EraseViewModel.IsOpen) && _model?.IsOpen == true)
        {
            Dispatcher.UIThread.Post(() => EraseCancel.Focus());
        }
        else if (e.PropertyName == nameof(EraseViewModel.Stage) && _model?.IsDone == true)
        {
            Dispatcher.UIThread.Post(() => EraseClose.Focus());
        }
    }
}
