using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed partial class QuickThoughtWindow : Window
{
    private readonly AppServices _services;
    private bool _saving;
    private bool _closeOnDeactivate;

    public event EventHandler? Saved;

    public QuickThoughtWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();
        Icon = ApplicationIconFactory.Create();
        Editor.AddHandler(
            KeyDownEvent,
            OnEditorKeyDown,
            RoutingStrategies.Tunnel);
        Opened += async (_, _) =>
        {
            await FocusEditorAsync();
            _closeOnDeactivate = true;
        };
        Deactivated += (_, _) =>
        {
            if (_closeOnDeactivate)
            {
                Close();
            }
        };
    }

    public Task FocusEditorAsync()
    {
        Editor.Focus();
        Editor.CaretIndex = Editor.Text?.Length ?? 0;
        return Task.CompletedTask;
    }

    private void OnDragHandlePointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        BeginMoveDrag(e);
    }

    private void OnEditorTextChanged(object? sender, TextChangedEventArgs e)
    {
        InputFrame.Classes.Set("invalid", false);
        ToolTip.SetTip(Editor, null);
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

    private async Task SaveAsync()
    {
        if (_saving)
        {
            return;
        }
        var text = Editor.Text?.Trim() ?? string.Empty;
        if (text.Length == 0)
        {
            InputFrame.Classes.Set("invalid", true);
            Editor.Focus();
            return;
        }

        _saving = true;
        InputFrame.Classes.Set("invalid", false);
        ToolTip.SetTip(Editor, null);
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
            AppLog.Write(exception, "Quick thought save failed");
            InputFrame.Classes.Set("invalid", true);
            ToolTip.SetTip(Editor, exception.Message);
            Editor.Focus();
        }
        finally
        {
            _saving = false;
        }
    }
}
