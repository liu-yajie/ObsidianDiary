using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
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
