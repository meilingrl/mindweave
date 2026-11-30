using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using Mindweave.Desktop.ViewModels;

namespace Mindweave.Desktop.Views;

/// <summary>The dialog of erasing all data (requirements v0.38 §10.8): when it opens, 取消 takes the keyboard; Enter and Esc cancel.</summary>
public sealed partial class EraseAllView : UserControl
{
    private EraseAllViewModel? _model;

    public EraseAllView() => InitializeComponent();

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_model is not null)
        {
            _model.PropertyChanged -= OnModelChanged;
        }

        _model = DataContext as EraseAllViewModel;
        if (_model is not null)
        {
            _model.PropertyChanged += OnModelChanged;
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(EraseAllViewModel.IsOpen) && _model?.IsOpen == true)
        {
            Dispatcher.UIThread.Post(() => EraseAllCancel.Focus());
        }
    }
}
