using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Media;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed partial class SettingsWindow
{
    private readonly List<(Button Button, TaskColorOption Option)> _taskColorButtons = [];
    private string _selectedTaskColor = TaskColorPalette.DefaultAccent;

    private void InitializeTaskColorPalette(string? selectedColor)
    {
        _selectedTaskColor = TaskColorPalette.Normalize(selectedColor);
        _taskColorButtons.Clear();
        CompletedTaskColorOptions.Children.Clear();
        foreach (var option in TaskColorPalette.Options)
        {
            var button = new Button
            {
                Width = 32,
                Height = 32,
                MinHeight = 32,
                Padding = new Thickness(0),
                CornerRadius = new CornerRadius(16),
                HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
                VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
                Content = new Border
                {
                    Width = 18,
                    Height = 18,
                    CornerRadius = new CornerRadius(9),
                    Background = new SolidColorBrush(Color.Parse(option.Accent))
                }
            };
            button.Classes.Add("secondary");
            ToolTip.SetTip(button, option.Name);
            AutomationProperties.SetName(button, $"{option.Name}，已完成待办颜色");
            var accent = option.Accent;
            button.Click += (_, _) => SelectTaskColor(accent);
            _taskColorButtons.Add((button, option));
            CompletedTaskColorOptions.Children.Add(button);
        }
        UpdateTaskColorSelection();
    }

    private void SelectTaskColor(string accent)
    {
        _selectedTaskColor = TaskColorPalette.Normalize(accent);
        ErrorText.IsVisible = false;
        UpdateTaskColorSelection();
    }

    private void UpdateTaskColorSelection()
    {
        foreach (var (button, option) in _taskColorButtons)
        {
            var selected = string.Equals(
                option.Accent,
                _selectedTaskColor,
                StringComparison.Ordinal);
            button.BorderBrush = new SolidColorBrush(Color.Parse(
                selected ? "#1F2933" : "#D0D5DD"));
            button.BorderThickness = new Thickness(selected ? 2 : 1);
        }

        var preview = TaskColorPalette.Find(_selectedTaskColor);
        CompletedTaskColorPreview.Children.Clear();
        CompletedTaskColorPreview.Children.Add(new ChecklistMarker(
            -1,
            true,
            Color.Parse(preview.Accent),
            Color.Parse(preview.Fill))
        {
            IsHitTestVisible = false
        });
    }
}
