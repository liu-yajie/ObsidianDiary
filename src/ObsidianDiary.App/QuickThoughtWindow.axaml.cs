using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed partial class QuickThoughtWindow : Window
{
    private readonly AppServices _services;
    private bool _saving;

    public event EventHandler? Saved;

    public QuickThoughtWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();
        Icon = ApplicationIconFactory.Create();
        DateText.Text = DateTime.Now.ToString("yyyy年M月d日 dddd");
        Editor.AddHandler(
            KeyDownEvent,
            OnEditorKeyDown,
            RoutingStrategies.Tunnel);
        Opened += async (_, _) => await FocusEditorAsync();
    }

    public Task FocusEditorAsync()
    {
        Editor.Focus();
        Editor.CaretIndex = Editor.Text?.Length ?? 0;
        return Task.CompletedTask;
    }

    private async void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
            return;
        }
        if (e.Key == Key.Enter && !e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            e.Handled = true;
            await SaveAsync();
        }
    }

    private async void OnSaveClick(object? sender, RoutedEventArgs e) =>
        await SaveAsync();

    private async Task SaveAsync()
    {
        if (_saving)
        {
            return;
        }
        var text = Editor.Text?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            ErrorText.Text = "请输入内容。";
            ErrorText.IsVisible = true;
            Editor.Focus();
            return;
        }

        _saving = true;
        ErrorText.IsVisible = false;
        try
        {
            await _services.Diary.AppendQuickThoughtAsync(
                DateOnly.FromDateTime(DateTime.Today),
                TimeOnly.FromDateTime(DateTime.Now),
                text);
            Saved?.Invoke(this, EventArgs.Empty);
            Close();
        }
        catch (Exception exception)
        {
            ErrorText.Text = exception.Message;
            ErrorText.IsVisible = true;
            Editor.Focus();
        }
        finally
        {
            _saving = false;
        }
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close();
}
