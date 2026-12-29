using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed partial class MainWindow
{
    private Flyout? _timeGridTimeFlyout;
    private Control? _timeGridTimePicker;
    private Flyout? _timeGridCategoryFlyout;
    private Control? _timeGridCategoryPicker;
    private bool _suppressTimeGridFocusCommit;
    private TimeGridRowViewModel? _activeTimeGridRow;

    private async void OnAddTimeGridClick(object? sender, RoutedEventArgs e)
    {
        await _viewModel.TimeGrid.AddEntryAsync();
        FocusTimeGridEditor(_viewModel.TimeGrid.Rows.FirstOrDefault(row => row.IsDraft));
    }

    private void OnTimeGridRowGotFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: TimeGridRowViewModel row }
            && _viewModel.TimeGrid.Rows.Contains(row))
        {
            _activeTimeGridRow = row;
        }
    }

    private async void OnWindowPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        var active = _activeTimeGridRow;
        var visual = e.Source as Visual;
        if (IsInsideTimeGridPicker(visual))
        {
            return;
        }
        var line = FindTimeGridLine(visual);
        if (line?.DataContext is TimeGridRowViewModel clickedRow
            && _viewModel.TimeGrid.Rows.Contains(clickedRow))
        {
            _activeTimeGridRow = clickedRow;
            if (active is not null
                && !ReferenceEquals(active, clickedRow)
                && active.IsDirty)
            {
                await _viewModel.TimeGrid.CommitRowAsync(active);
            }
            return;
        }
        if (active is null)
        {
            return;
        }
        _activeTimeGridRow = null;
        if (active.IsDirty)
        {
            await _viewModel.TimeGrid.CommitRowAsync(active);
        }
        var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement()
            as Visual;
        if (focused is not null
            && ReferenceEquals(FindTimeGridLine(focused)?.DataContext, active))
        {
            PageFocusSink.Focus();
        }
    }

    private void OnTimeGridCategoryDropdownClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button
            {
                DataContext: TimeGridRowViewModel row
            } button
            || !_viewModel.TimeGrid.Rows.Contains(row))
        {
            return;
        }

        _activeTimeGridRow = row;
        _timeGridCategoryFlyout?.Hide();
        var picker = CreateTimeGridCategoryPicker(row, button);
        _timeGridCategoryPicker = picker;
        var flyout = new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedLeft,
            Content = picker
        };
        _timeGridCategoryFlyout = flyout;
        flyout.ShowAt(button);
    }

    private async void OnTimeGridDeleteClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: TimeGridRowViewModel row })
        {
            return;
        }
        if (ReferenceEquals(_activeTimeGridRow, row))
        {
            _activeTimeGridRow = null;
        }
        await _viewModel.TimeGrid.DeleteRowAsync(row);
    }

    private async void OnTimeGridEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox { DataContext: TimeGridRowViewModel row })
        {
            return;
        }
        if (e.Key == Key.Escape && row.IsDraft)
        {
            _viewModel.TimeGrid.CancelDraft(row);
            if (ReferenceEquals(_activeTimeGridRow, row))
            {
                _activeTimeGridRow = null;
            }
            e.Handled = true;
        }
        else if (e.Key is Key.Enter or Key.Return)
        {
            e.Handled = true;
            _activeTimeGridRow = row;
            if (await _viewModel.TimeGrid.CommitRowAsync(row))
            {
                if (ReferenceEquals(_activeTimeGridRow, row))
                {
                    _activeTimeGridRow = null;
                }
                PageFocusSink.Focus();
            }
        }
    }

    private void OnTimeGridRowLostFocus(object? sender, RoutedEventArgs e)
    {
        if (_suppressTimeGridFocusCommit
            || sender is not Border
            {
                DataContext: TimeGridRowViewModel row
            } container
            || !row.IsDirty)
        {
            return;
        }

        Dispatcher.UIThread.Post(async () =>
        {
            if (!_viewModel.TimeGrid.Rows.Contains(row) || !row.IsDirty)
            {
                return;
            }
            var focused = TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() as Visual;
            if (focused is not null
                && (ReferenceEquals(focused, container)
                    || container.IsVisualAncestorOf(focused)
                    || IsInsideTimeGridPicker(focused)))
            {
                return;
            }
            if (ReferenceEquals(_activeTimeGridRow, row))
            {
                _activeTimeGridRow = null;
            }
            await _viewModel.TimeGrid.CommitRowAsync(row);
        }, DispatcherPriority.Background);
    }

    private void OnTimeGridTimeClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button
            {
                DataContext: TimeGridRowViewModel row
            } button
            || !_viewModel.TimeGrid.Rows.Contains(row))
        {
            return;
        }

        _activeTimeGridRow = row;
        _timeGridTimeFlyout?.Hide();
        var picker = CreateTimeGridTimePicker(row, button);
        _timeGridTimePicker = picker;
        var flyout = new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedLeft,
            PlacementConstraintAdjustment =
                PopupPositionerConstraintAdjustment.SlideX
                | PopupPositionerConstraintAdjustment.SlideY
                | PopupPositionerConstraintAdjustment.FlipX
                | PopupPositionerConstraintAdjustment.FlipY,
            Content = picker
        };
        _timeGridTimeFlyout = flyout;
        flyout.ShowAt(button);
    }

    private bool IsInsideTimeGridPicker(Visual? visual)
    {
        if (visual is null)
        {
            return false;
        }
        return (_timeGridTimePicker is not null
                && (ReferenceEquals(visual, _timeGridTimePicker)
                    || _timeGridTimePicker.IsVisualAncestorOf(visual)))
               || (_timeGridCategoryPicker is not null
                   && (ReferenceEquals(visual, _timeGridCategoryPicker)
                       || _timeGridCategoryPicker.IsVisualAncestorOf(visual)));
    }

    private static Border? FindTimeGridLine(Visual? visual)
    {
        if (visual is Border border && border.Classes.Contains("time-grid-line"))
        {
            return border;
        }
        return visual?.GetVisualAncestors()
            .OfType<Border>()
            .FirstOrDefault(candidate => candidate.Classes.Contains("time-grid-line"));
    }

    private Control CreateTimeGridCategoryPicker(
        TimeGridRowViewModel row,
        Button origin)
    {
        var panel = new StackPanel
        {
            Width = 160,
            Spacing = 2
        };
        foreach (var option in _viewModel.TimeGrid.Categories)
        {
            var selectedName = option.Name;
            var button = new Button
            {
                Content = new StackPanel
                {
                    Orientation = Avalonia.Layout.Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = option.Marker,
                            FontFamily = new FontFamily("Segoe UI Emoji"),
                            FontSize = 16,
                            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
                        },
                        new TextBlock
                        {
                            Text = option.Name,
                            FontSize = 14,
                            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
                        }
                    }
                }
            };
            button.Classes.Add("time-grid-category-option");
            if (string.Equals(row.Category, option.Name, StringComparison.Ordinal))
            {
                button.Classes.Add("selected");
            }
            button.Click += (_, _) =>
            {
                _suppressTimeGridFocusCommit = true;
                _viewModel.TimeGrid.SelectCategory(row, selectedName);
                _timeGridCategoryFlyout?.Hide();
                origin.Focus();
                _suppressTimeGridFocusCommit = false;
            };
            panel.Children.Add(button);
        }

        return new Border
        {
            Padding = new Thickness(5),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.Parse("#E5E5E5")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Child = panel
        };
    }

    private Control CreateTimeGridTimePicker(
        TimeGridRowViewModel row,
        Button origin)
    {
        var currentSlot = TimeGridMarkdown.GetHalfHourStart(DateTime.Now);
        var lastVisibleSlot = _viewModel.SelectedDate == MainWindowViewModel.Today
            ? currentSlot
            : TimeGridMarkdown.LastSlotStart;
        var panel = new StackPanel();
        var wrap = new WrapPanel { Width = 360 };
        for (var start = TimeGridMarkdown.FirstSlotStart;
             start <= lastVisibleSlot;
             start += 30)
        {
            var slot = start;
            var occupying = _viewModel.TimeGrid.Rows.FirstOrDefault(candidate =>
                !ReferenceEquals(candidate, row)
                && !candidate.IsDraft
                && candidate.StartMinutes == slot);
            var timeLabel = TimeGridMarkdown.FormatTime(slot) + "–"
                + TimeGridMarkdown.FormatTime(slot + 30);
            var button = new Button
            {
                Width = 86,
                MinHeight = 30,
                Height = 30,
                Padding = new Thickness(4, 0),
                Margin = new Thickness(0, 0, 4, 4),
                FontSize = 11,
                IsEnabled = occupying is null
            };
            button.Classes.Add("secondary");
            if (slot == row.StartMinutes)
            {
                button.Classes.Add("selected");
            }

            if (occupying is null)
            {
                button.Content = timeLabel;
            }
            else
            {
                button.Content = new StackPanel
                {
                    Orientation = Avalonia.Layout.Orientation.Horizontal,
                    Spacing = 4,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = occupying.Marker,
                            FontFamily = new FontFamily("Segoe UI Emoji"),
                            FontSize = 14
                        },
                        new TextBlock
                        {
                            Text = timeLabel,
                            FontSize = 11,
                            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
                        }
                    }
                };
            }
            button.Click += (_, _) =>
            {
                if (!_viewModel.TimeGrid.SetRowStart(row, slot))
                {
                    return;
                }
                _suppressTimeGridFocusCommit = true;
                _timeGridTimeFlyout?.Hide();
                origin.Focus();
                _suppressTimeGridFocusCommit = false;
            };
            wrap.Children.Add(button);
        }
        panel.Children.Add(wrap);
        return new Border
        {
            Width = 384,
            MaxHeight = 470,
            Padding = new Thickness(12),
            Background = Brushes.White,
            Child = new ScrollViewer
            {
                VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
                Content = panel
            }
        };
    }

    private void FocusTimeGridEditor(TimeGridRowViewModel? row)
    {
        if (row is null)
        {
            return;
        }
        Dispatcher.UIThread.Post(() =>
        {
            if (!_viewModel.TimeGrid.Rows.Contains(row))
            {
                return;
            }
            if (!row.HasCategory)
            {
                var categoryButton = this.GetVisualDescendants()
                    .OfType<Button>()
                    .FirstOrDefault(button =>
                        button.Classes.Contains("time-grid-category-dropdown")
                        && ReferenceEquals(button.DataContext, row)
                        && button.IsEffectivelyVisible);
                categoryButton?.Focus();
                return;
            }

            var editor = this.GetVisualDescendants()
                .OfType<TextBox>()
                .FirstOrDefault(box =>
                    ReferenceEquals(box.DataContext, row)
                    && box.Classes.Contains("time-grid-inline-content")
                    && box.IsEffectivelyVisible);
            editor?.Focus();
            if (editor is not null)
            {
                editor.CaretIndex = editor.Text?.Length ?? 0;
            }
        }, DispatcherPriority.Input);
    }

}
