using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace ObsidianDiary.App;

internal sealed partial class MainWindow
{
    private Flyout? _ratingFlyout;

    private async void OnDiaryTitleKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key is not (Key.Enter or Key.Return))
        {
            return;
        }

        e.Handled = true;
        if (await _viewModel.CommitDiaryTitleAsync())
        {
            PageFocusSink.Focus();
        }
    }

    private async void OnDiaryTitleLostFocus(object? sender, RoutedEventArgs e) =>
        await _viewModel.CommitDiaryTitleAsync();

    private void OnRatingClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button || _viewModel.HasError)
        {
            return;
        }

        _ratingFlyout?.Hide();
        var flyout = new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            Content = CreateRatingPicker()
        };
        _ratingFlyout = flyout;
        flyout.ShowAt(button);
    }

    private Control CreateRatingPicker()
    {
        var panel = new StackPanel
        {
            Width = 190,
            Spacing = 0
        };
        var numbers = new WrapPanel
        {
            Width = 190,
            Orientation = Orientation.Horizontal
        };
        for (var value = 1; value <= 10; value++)
        {
            var score = value;
            var option = new Button
            {
                Content = score.ToString(),
                Tag = score
            };
            option.Classes.Add("rating-option");
            if (_viewModel.Rating == score)
            {
                option.Classes.Add("selected");
            }
            option.Click += OnRatingOptionClick;
            numbers.Children.Add(option);
        }
        panel.Children.Add(numbers);

        if (_viewModel.HasRating)
        {
            var clear = new Button
            {
                Content = "清除评分",
                Tag = null,
                Margin = new Thickness(-4, 8, 0, 0),
                HorizontalAlignment = HorizontalAlignment.Left
            };
            clear.Classes.Add("rating-clear");
            clear.Click += OnRatingOptionClick;
            panel.Children.Add(clear);
        }

        return new Border
        {
            Padding = new Thickness(14),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.Parse("#E5E5E5")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Child = panel
        };
    }

    private async void OnRatingOptionClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button button)
        {
            return;
        }

        _ratingFlyout?.Hide();
        var rating = button.Tag is int score ? score : (int?)null;
        await _viewModel.SetRatingAsync(rating);
    }
}
