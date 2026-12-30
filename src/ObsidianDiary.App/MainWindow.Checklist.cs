using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.VisualTree;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed partial class MainWindow
{
    private void OnBodyKeyDown(object? sender, KeyEventArgs e)
    {
        if (FindRegularBodyEditor(e.Source) is not { } editor
            || editor.DataContext is not DiaryModuleViewModel module)
        {
            return;
        }

        var text = editor.Text ?? string.Empty;
        ChecklistEditResult edit;
        if (e.Key is Key.Enter or Key.Return
            && e.KeyModifiers == KeyModifiers.Control)
        {
            edit = ChecklistMarkdown.ToggleTaskAtCaret(text, editor.CaretIndex);
        }
        else if (e.Key is Key.Enter or Key.Return
                 && e.KeyModifiers == KeyModifiers.None)
        {
            edit = ChecklistMarkdown.ContinueWithEnter(text, editor.CaretIndex);
        }
        else if (e.Key == Key.Back && e.KeyModifiers == KeyModifiers.None)
        {
            edit = ChecklistMarkdown.RemovePrefixFromBackspace(text, editor.CaretIndex);
        }
        else
        {
            return;
        }

        if (!edit.Handled)
        {
            return;
        }

        ApplyChecklistEdit(editor, module, edit);
        e.Handled = true;
    }

    private void OnBodyTextInput(object? sender, TextInputEventArgs e)
    {
        if (FindRegularBodyEditor(e.Source) is not { } editor
            || editor.DataContext is not DiaryModuleViewModel module)
        {
            return;
        }

        var edit = ChecklistMarkdown.TryExpandShorthand(
            editor.Text ?? string.Empty,
            editor.CaretIndex,
            e.Text ?? string.Empty);
        if (!edit.Handled)
        {
            return;
        }

        ApplyChecklistEdit(editor, module, edit);
        e.Handled = true;
    }

    private void OnBodyPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (FindRegularBodyEditor(e.Source) is not { } editor
            || editor.DataContext is not DiaryModuleViewModel module
            || !e.GetCurrentPoint(editor).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var presenter = editor.GetVisualDescendants()
            .OfType<TextPresenter>()
            .FirstOrDefault(candidate => candidate.Name == "PART_TextPresenter")
            ?? editor.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();
        var layout = presenter?.TextLayout;
        var text = editor.Text ?? string.Empty;
        if (presenter is null || layout is null)
        {
            return;
        }

        var point = e.GetPosition(presenter);
        var top = 0d;
        foreach (var line in layout.TextLines)
        {
            var bottom = top + line.Height;
            if (point.Y < top || point.Y >= bottom)
            {
                top = bottom;
                continue;
            }

            var markerIndex = FindLineMarker(
                text,
                line.FirstTextSourceIndex,
                line.Length);
            if (markerIndex < 0)
            {
                return;
            }

            foreach (var bounds in line.GetTextBounds(markerIndex, 1))
            {
                var rectangle = bounds.Rectangle;
                if (point.X < rectangle.Left - 4
                    || point.X > rectangle.Right + 4)
                {
                    continue;
                }

                var edit = ChecklistMarkdown.ToggleMarkerAt(text, markerIndex);
                if (!edit.Handled)
                {
                    return;
                }

                ApplyChecklistEdit(editor, module, edit);
                editor.Focus();
                e.Handled = true;
                return;
            }
            return;
        }
    }

    private static int FindLineMarker(string text, int start, int length)
    {
        var end = Math.Min(text.Length, start + length);
        for (var index = Math.Max(0, start); index < end; index++)
        {
            if (text[index] is ' ' or '\t')
            {
                continue;
            }
            return (text[index] is ChecklistMarkdown.UncheckedMarker
                       or ChecklistMarkdown.CheckedMarker)
                   && index + 1 < end
                   && text[index + 1] == ' '
                ? index
                : -1;
        }
        return -1;
    }

    private static TextBox? FindRegularBodyEditor(object? source)
    {
        var visual = source as Visual;
        while (visual is not null)
        {
            if (visual is TextBox
                {
                    Tag: "regular-body"
                } editor)
            {
                return editor;
            }
            visual = visual.Parent as Visual;
        }
        return null;
    }

    private static void ApplyChecklistEdit(
        TextBox editor,
        DiaryModuleViewModel module,
        ChecklistEditResult edit)
    {
        module.EditorBody = edit.Text;
        if (!string.Equals(editor.Text, edit.Text, StringComparison.Ordinal))
        {
            editor.Text = edit.Text;
        }
        editor.CaretIndex = Math.Clamp(edit.CaretIndex, 0, edit.Text.Length);
        editor.SelectionStart = editor.CaretIndex;
        editor.SelectionEnd = editor.CaretIndex;
    }
}
