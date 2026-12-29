using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed partial class SettingsWindow
{
    private readonly List<TimeGridCategoryRow> _timeGridCategoryRows = [];

    private void OnResetTimeGridCategoriesClick(object? sender, RoutedEventArgs e)
    {
        ErrorText.IsVisible = false;
        _timeGridCategoryRows.Clear();
        TimeGridCategoryList.Children.Clear();
        foreach (var category in AppSettings.CreateDefaultTimeGridCategories())
        {
            AddTimeGridCategoryRow(category);
        }
    }

    private void OnAddTimeGridCategoryClick(object? sender, RoutedEventArgs e)
    {
        ErrorText.IsVisible = false;
        var usedMarkers = _timeGridCategoryRows
            .Select(row => (string?)row.ColorButton.Content)
            .Where(marker => marker is not null)
            .ToHashSet(StringComparer.Ordinal);
        var available = TimeGridPalette.Colors.FirstOrDefault(
            color => !usedMarkers.Contains(color.Marker));
        if (available is null)
        {
            ErrorText.Text = "最多可建立 9 个不同颜色的时间格类别。";
            ErrorText.IsVisible = true;
            return;
        }

        AddTimeGridCategoryRow(new TimeGridCategory("新类别", available.Marker));
    }

    private void AddTimeGridCategoryRow(TimeGridCategory category)
    {
        var colorButton = new Button
        {
            Content = TimeGridPalette.IsMarker(category.Marker)
                ? category.Marker
                : TimeGridPalette.Colors[0].Marker,
            Width = 52,
            Padding = new Avalonia.Thickness(0),
            FontSize = 18,
            FontFamily = new Avalonia.Media.FontFamily("Segoe UI Emoji"),
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center
        };
        colorButton.Classes.Add("secondary");
        var colorMenu = new MenuFlyout();
        foreach (var color in TimeGridPalette.Colors)
        {
            var selectedMarker = color.Marker;
            var item = new MenuItem
            {
                Header = new StackPanel
                {
                    Orientation = Avalonia.Layout.Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = color.Marker,
                            FontFamily = new Avalonia.Media.FontFamily("Segoe UI Emoji"),
                            FontSize = 18
                        },
                        new TextBlock
                        {
                            Text = color.Name,
                            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
                        }
                    }
                }
            };
            item.Click += (_, _) => colorButton.Content = selectedMarker;
            colorMenu.Items.Add(item);
        }
        colorButton.Flyout = colorMenu;

        var nameBox = new TextBox
        {
            Text = category.Name,
            PlaceholderText = "类别名称"
        };
        nameBox.Classes.Add("field");

        var removeButton = new Button
        {
            Content = "删除",
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right
        };
        removeButton.Classes.Add("danger");

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("52,*,Auto"),
            ColumnSpacing = 8
        };
        grid.Children.Add(colorButton);
        Grid.SetColumn(nameBox, 1);
        grid.Children.Add(nameBox);
        Grid.SetColumn(removeButton, 2);
        grid.Children.Add(removeButton);

        TimeGridCategoryRow? row = null;
        removeButton.Click += (_, _) =>
        {
            if (row is null)
            {
                return;
            }
            _timeGridCategoryRows.Remove(row);
            TimeGridCategoryList.Children.Remove(grid);
        };
        row = new TimeGridCategoryRow(nameBox, colorButton);
        _timeGridCategoryRows.Add(row);
        TimeGridCategoryList.Children.Add(grid);
    }

    private static void ValidateTimeGridCategories(
        IReadOnlyList<TimeGridCategory> categories)
    {
        if (categories.Any(category => category.Name.Length == 0))
        {
            throw new InvalidOperationException("时间格类别名称不能为空。");
        }
        if (categories.Any(category => !TimeGridPalette.IsMarker(category.Marker)))
        {
            throw new InvalidOperationException("时间格类别使用了不支持的颜色。");
        }
        if (categories.Any(category =>
                category.Name.Contains('｜')
                || category.Name.Contains('\n')
                || category.Name.Contains('\r')))
        {
            throw new InvalidOperationException("时间格类别名称不能包含｜或换行。");
        }
        if (categories
            .GroupBy(category => category.Name, StringComparer.OrdinalIgnoreCase)
            .Any(group => group.Count() > 1))
        {
            throw new InvalidOperationException("时间格类别名称不能重复。");
        }
        if (categories
            .GroupBy(category => category.Marker, StringComparer.Ordinal)
            .Any(group => group.Count() > 1))
        {
            throw new InvalidOperationException("每个时间格类别需要使用不同颜色。");
        }
    }


    private sealed record TimeGridCategoryRow(
        TextBox NameBox,
        Button ColorButton);
}
