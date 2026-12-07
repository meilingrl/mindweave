using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Threading;
using Mindweave.Desktop.ViewModels;

namespace Mindweave.Desktop.Views;

/// <summary>The restore confirmation (2026-11-12): when it opens, 取消 takes the keyboard; Enter and Esc cancel.</summary>
public sealed partial class BackupRestoreView : UserControl
{
    private BackupRestoreViewModel? _model;

    public BackupRestoreView()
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

        _model = DataContext as BackupRestoreViewModel;
        if (_model is not null)
        {
            _model.PropertyChanged += OnModelChanged;
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(BackupRestoreViewModel.IsOpen) && _model?.IsOpen == true)
        {
            Dispatcher.UIThread.Post(() => BackupRestoreCancel.Focus());
        }
    }
}
