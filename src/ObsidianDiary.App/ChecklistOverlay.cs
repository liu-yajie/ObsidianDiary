using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed class ChecklistOverlay : Canvas
{
    private readonly List<MarkerPlacement> _placements = [];
    private TextBox? _editor;
    private bool _refreshQueued;
    private Color _accentColor;
    private Color _fillColor;

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        Dispatcher.UIThread.Post(AttachEditor, DispatcherPriority.Loaded);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_editor is not null)
        {
            _editor.LayoutUpdated -= OnEditorLayoutUpdated;
        }
        _editor = null;
        base.OnDetachedFromVisualTree(e);
    }

    private void AttachEditor()
    {
        var editor = Parent is Panel panel
            ? panel.Children
                .OfType<TextBox>()
                .FirstOrDefault(candidate => Equals(candidate.Tag, "regular-body"))
            : null;
        if (ReferenceEquals(editor, _editor))
        {
            QueueRefresh();
            return;
        }
        if (_editor is not null)
        {
            _editor.LayoutUpdated -= OnEditorLayoutUpdated;
        }
        _editor = editor;
        if (_editor is not null)
        {
            _editor.LayoutUpdated += OnEditorLayoutUpdated;
        }
        QueueRefresh();
    }

    private void OnEditorLayoutUpdated(object? sender, EventArgs e) => QueueRefresh();

    private void QueueRefresh()
    {
        if (_refreshQueued)
        {
            return;
        }
        _refreshQueued = true;
        Dispatcher.UIThread.Post(
            () =>
            {
                _refreshQueued = false;
                RefreshMarkers();
            },
            DispatcherPriority.Render);
    }

    private void RefreshMarkers()
    {
        var option = TaskColorPalette.Find(
            (Application.Current as App)?.Services?.Settings.CompletedTaskColor);
        var accent = Color.Parse(option.Accent);
        var fill = Color.Parse(option.Fill);
        var editor = _editor;
        var presenter = editor?.GetVisualDescendants()
            .OfType<TextPresenter>()
            .FirstOrDefault(candidate => candidate.Name == "PART_TextPresenter");
        var layout = presenter?.TextLayout;
        var origin = presenter?.TranslatePoint(default, this);
        if (editor is null || presenter is null || layout is null || origin is null)
        {
            ReplaceMarkers([], accent, fill);
            return;
        }

        var text = editor.Text ?? string.Empty;
        var placements = new List<MarkerPlacement>();
        var lineTop = 0d;
        foreach (var line in layout.TextLines)
        {
            var stateIndex = FindStateIndex(
                text,
                line.FirstTextSourceIndex,
                line.Length);
            if (stateIndex >= 0)
            {
                var slotBounds = line.GetTextBounds(stateIndex - 1, 1);
                if (slotBounds.Count > 0)
                {
                    var slot = slotBounds[0].Rectangle;
                    var left = origin.Value.X
                               + slot.X
                               + Math.Max(0, (slot.Width - ChecklistMarker.BoxSize) / 2);
                    var top = origin.Value.Y
                              + lineTop
                              + Math.Max(0, (line.Height - ChecklistMarker.BoxSize) / 2);
                    placements.Add(new MarkerPlacement(
                        stateIndex,
                        Math.Round(left),
                        Math.Round(top),
                        text[stateIndex] == ChecklistMarkdown.CheckedMarker));
                }
            }
            lineTop += line.Height;
        }
        ReplaceMarkers(placements, accent, fill);
    }

    private void ReplaceMarkers(
        IReadOnlyList<MarkerPlacement> placements,
        Color accent,
        Color fill)
    {
        if (_accentColor == accent
            && _fillColor == fill
            && _placements.SequenceEqual(placements))
        {
            return;
        }
        _accentColor = accent;
        _fillColor = fill;
        _placements.Clear();
        _placements.AddRange(placements);
        Children.Clear();
        foreach (var placement in placements)
        {
            var marker = new ChecklistMarker(
                placement.StateIndex,
                placement.IsChecked,
                accent,
                fill);
            marker.PointerPressed += OnMarkerPressed;
            SetLeft(marker, placement.Left);
            SetTop(marker, placement.Top);
            Children.Add(marker);
        }
    }

    private void OnMarkerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not ChecklistMarker marker
            || _editor is not { } editor
            || !e.GetCurrentPoint(marker).Properties.IsLeftButtonPressed)
        {
            return;
        }

        var edit = ChecklistMarkdown.ToggleMarkerAt(
            editor.Text ?? string.Empty,
            marker.StateIndex);
        if (!edit.Handled)
        {
            return;
        }

        e.Handled = true;
        if (editor.DataContext is DiaryModuleViewModel module)
        {
            module.EditorBody = edit.Text;
        }
        if (!string.Equals(editor.Text, edit.Text, StringComparison.Ordinal))
        {
            editor.Text = edit.Text;
        }
        editor.Focus();
        editor.CaretIndex = edit.CaretIndex;
        editor.SelectionStart = edit.CaretIndex;
        editor.SelectionEnd = edit.CaretIndex;
    }

    private static int FindStateIndex(string text, int start, int length)
    {
        var end = Math.Min(text.Length, start + length);
        var index = Math.Max(0, start);
        while (index < end && text[index] is ' ' or '\t')
        {
            index++;
        }
        return index + ChecklistMarkdown.TaskPrefixLength <= end
               && text[index] == ChecklistMarkdown.TaskSlot
               && text[index + 1] is ChecklistMarkdown.UncheckedMarker
                   or ChecklistMarkdown.CheckedMarker
               && text[index + 2] == ' '
            ? index + 1
            : -1;
    }

    private readonly record struct MarkerPlacement(
        int StateIndex,
        double Left,
        double Top,
        bool IsChecked);
}

internal sealed class ChecklistMarker : Control
{
    public const double BoxSize = 14;

    private static readonly IBrush IdleBorder =
        new SolidColorBrush(Color.Parse("#7C8790"));
    private static readonly IPen IdleOutline = new Pen(IdleBorder, 1.25);
    private static readonly Geometry CheckGeometry =
        StreamGeometry.Parse("M 3.2,7.1 L 5.9,9.8 L 10.8,4.7");

    private readonly IBrush _accentBrush;
    private readonly IBrush _fillBrush;
    private readonly IBrush _hoverFillBrush;
    private readonly IPen _accentOutline;
    private readonly IPen _checkOutline;
    private bool _isPointerOver;

    public ChecklistMarker(
        int stateIndex,
        bool isChecked,
        Color accent,
        Color fill)
    {
        StateIndex = stateIndex;
        IsChecked = isChecked;
        _accentBrush = new SolidColorBrush(accent);
        _fillBrush = new SolidColorBrush(fill);
        _hoverFillBrush = new SolidColorBrush(Color.FromArgb(
            20,
            accent.R,
            accent.G,
            accent.B));
        _accentOutline = new Pen(_accentBrush, 1.25);
        _checkOutline = new Pen(_accentBrush, 1.6);
        Width = BoxSize;
        Height = BoxSize;
        Focusable = false;
    }

    public int StateIndex { get; }
    public bool IsChecked { get; }

    public override void Render(DrawingContext context)
    {
        var fill = IsChecked
            ? _fillBrush
            : _isPointerOver ? _hoverFillBrush : Brushes.Transparent;
        var outline = IsChecked || _isPointerOver ? _accentOutline : IdleOutline;
        var frame = new Rect(0.75, 0.75, BoxSize - 1.5, BoxSize - 1.5);
        context.DrawRectangle(fill, outline, frame, 3, 3, default);
        if (IsChecked)
        {
            context.DrawGeometry(null, _checkOutline, CheckGeometry);
        }
    }

    protected override void OnPointerEntered(PointerEventArgs e)
    {
        base.OnPointerEntered(e);
        _isPointerOver = true;
        InvalidateVisual();
    }

    protected override void OnPointerExited(PointerEventArgs e)
    {
        base.OnPointerExited(e);
        _isPointerOver = false;
        InvalidateVisual();
    }
}
