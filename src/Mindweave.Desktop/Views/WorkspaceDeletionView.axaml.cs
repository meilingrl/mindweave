using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Mindweave.Desktop.ViewModels;

namespace Mindweave.Desktop.Views;

/// <summary>The confirmation for deleting a workspace: when it opens, the name box takes the keyboard, and Enter there deletes once the typed name matches.</summary>
public sealed partial class WorkspaceDeletionView : UserControl
{
    private WorkspaceDeletionViewModel? _model;

    public WorkspaceDeletionView()
    {
        InitializeComponent();
        WorkspaceDeleteName.AddHandler(KeyDownEvent, OnNameKeyDown, RoutingStrategies.Tunnel);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_model is not null)
        {
            _model.PropertyChanged -= OnModelChanged;
        }

        _model = DataContext as WorkspaceDeletionViewModel;
        if (_model is not null)
        {
            _model.PropertyChanged += OnModelChanged;
        }
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(WorkspaceDeletionViewModel.IsOpen) && _model?.IsOpen == true)
        {
            Dispatcher.UIThread.Post(() => WorkspaceDeleteName.Focus());
        }
    }

    /// <summary>
    /// Enter in the name box finishes the typed confirmation: it deletes once the name matches and otherwise does
    /// nothing, so the default 取消 applies only with focus elsewhere and never throws the typed name away (round 4 review).
    /// </summary>
    private void OnNameKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter || e.KeyModifiers != KeyModifiers.None)
        {
            return;
        }

        e.Handled = true;
        if (_model?.DeleteCommand is { } delete && delete.CanExecute(null))
        {
            delete.Execute(null);
        }
    }
}
