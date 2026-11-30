using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KeyGlyph.Models;

namespace KeyGlyph.Views;

public partial class MainWindow
{
    private const string RowFormat = "KeyGlyph.BindingRow";
    private Point _pressPoint;
    private SymbolBinding? _pressedRow, _movingRow;
    private ScrollViewer? _rowScroller;
    private Point? _hoverPoint;

    private void BeginRowGesture(object sender, MouseButtonEventArgs e)
    {
        _pressedRow = null;
        if (e.ClickCount != 1 || e.OriginalSource is not DependencyObject source || IsSwitch(source)) return;
        if (ItemsControl.ContainerFromElement(BindingsGrid, source) is not DataGridRow row) return;
        _pressPoint = e.GetPosition(BindingsGrid);
        _pressedRow = row.Item as SymbolBinding;
        _rowScroller = null;
        for (DependencyObject? parent = row; parent is Visual; parent = VisualTreeHelper.GetParent(parent))
            if (parent is ScrollViewer scroll) { _rowScroller = scroll; break; }
    }

    private void DragRow(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed) _pressedRow = null;
        if (_pressedRow is null || BindingsGrid.Items.Count < 2) return;
        var distance = e.GetPosition(BindingsGrid) - _pressPoint;
        if (Math.Abs(distance.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(distance.Y) < SystemParameters.MinimumVerticalDragDistance) return;

        e.Handled = true;
        _movingRow = _pressedRow;
        _pressedRow = null;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(90) };
        timer.Tick += ScrollWhileDragging;
        timer.Start();
        try
        {
            DragDrop.DoDragDrop(BindingsGrid, new DataObject(RowFormat, _movingRow.Id), DragDropEffects.Move);
        }
        finally
        {
            timer.Stop();
            _movingRow = null;
            _rowScroller = null;
            ClearDropLine();
        }
    }

    private void ScrollWhileDragging(object? sender, EventArgs e)
    {
        if (_hoverPoint is not { } point || _rowScroller is null) return;
        if (point.Y < 52) _rowScroller.LineUp();
        else if (point.Y > BindingsGrid.ActualHeight - 24) _rowScroller.LineDown();
        else return;
        BindingsGrid.UpdateLayout();
        LocateDrop(point);
    }

    private (SymbolBinding Row, bool After)? LocateDrop(Point point)
    {
        DropLine.Visibility = Visibility.Collapsed;
        var hit = BindingsGrid.InputHitTest(point) as DependencyObject;
        if (hit is null) return null;
        var row = ItemsControl.ContainerFromElement(BindingsGrid, hit) as DataGridRow;
        if (row is null)
        {
            // Blank space below the last visible result also accepts a drop at the end.
            for (var el = hit; el is Visual && el != BindingsGrid; el = VisualTreeHelper.GetParent(el))
                if (el is ScrollBar) return null;
            row = BindingsGrid.ItemContainerGenerator.ContainerFromIndex(BindingsGrid.Items.Count - 1) as DataGridRow;
            if (row is null || point.Y < row.TranslatePoint(new Point(0, row.ActualHeight), BindingsGrid).Y) return null;
        }
        if (row.Item is not SymbolBinding target || target.Id == _movingRow?.Id) return null;
        double top = row.TranslatePoint(new Point(), BindingsGrid).Y;
        bool after = point.Y >= top + row.ActualHeight / 2;
        DropLine.Margin = new Thickness(0, Math.Clamp(top + (after ? row.ActualHeight : 0) - 1, 0, Math.Max(0, BindingsGrid.ActualHeight - 2)), 0, 0);
        DropLine.Visibility = Visibility.Visible;
        return (target, after);
    }

    private void HoverRow(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if (_movingRow is null || !e.Data.GetDataPresent(RowFormat, false)) return;
        var point = e.GetPosition(BindingsGrid);
        _hoverPoint = point;
        if (LocateDrop(point).HasValue) e.Effects = DragDropEffects.Move;
    }

    private void ClearDropLine()
    {
        _hoverPoint = null;
        DropLine.Visibility = Visibility.Collapsed;
    }

    private void LeaveRows(object sender, DragEventArgs e) => ClearDropLine();

    private void DropRow(object sender, DragEventArgs e)
    {
        e.Handled = true;
        e.Effects = DragDropEffects.None;
        if (_movingRow is null || !e.Data.GetDataPresent(RowFormat, false) ||
            LocateDrop(e.GetPosition(BindingsGrid)) is not { } target) return;
        var next = _app.Settings.MoveBinding(_movingRow.Id, target.Row.Id, target.After);
        if (!ApplyOrder(next)) return;
        e.Effects = DragDropEffects.Move;
        BindingsGrid.SelectedItem = _movingRow;
        BindingsGrid.ScrollIntoView(_movingRow);
    }

    private bool ApplyOrder(LibrarySettings next)
    {
        if (ReferenceEquals(_app.Settings, next) || _app.TryChange(_ => next, out var error)) return true;
        ShowNotice(error, true);
        return false;
    }

    private void RestoreOrderClick(object sender, RoutedEventArgs e)
    {
        if (ApplyOrder(_app.Settings.RestoreBindingOrder())) ShowNotice("Default binding order restored.");
    }
}
