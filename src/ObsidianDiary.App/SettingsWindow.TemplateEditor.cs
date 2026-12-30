using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.VisualTree;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed partial class SettingsWindow
{
    private const int TemplateDragHoldMilliseconds = 180;
    private readonly List<TemplateEditorRow> _templateRows = [];
    private TemplateDragState? _templateDrag;

    private void InitializeTemplateEditor(
        IEnumerable<TemplateHeading> headings,
        DiaryModuleNames moduleNames)
    {
        _templateRows.Clear();
        foreach (var heading in headings)
        {
            if (moduleNames.MatchesQuickThoughts(heading.Level, heading.Text)
                || moduleNames.MatchesTimeGrid(heading.Level, heading.Text))
            {
                continue;
            }
            _templateRows.Add(CreateTemplateRow(heading.Level, heading.Text));
        }
        RebuildTemplateEditor();
        UpdateTemplateFixedPreview();
    }

    private List<TemplateHeading> CommitTemplateEditor(string quickThoughtsHeading)
    {
        foreach (var row in _templateRows)
        {
            row.Title = (row.NameBox.Text ?? string.Empty).Trim();
        }
        if (_templateRows.Any(row => row.Title.Length == 0))
        {
            throw new InvalidOperationException("模板标题不能为空。");
        }
        for (var index = 0; index < _templateRows.Count; index++)
        {
            var row = _templateRows[index];
            if (index == 0 && row.Level != 2)
            {
                throw new InvalidOperationException("模板的第一个标题必须是二级标题。");
            }
            if (row.Level > 2 && GetTemplateParent(row, row.Level) is null)
            {
                throw new InvalidOperationException("模板子标题缺少父标题。");
            }
        }
        var result = _templateRows
            .Select(row => new TemplateHeading(row.Level, row.Title))
            .ToList();
        result.Add(new TemplateHeading(2, quickThoughtsHeading));
        return result;
    }

    private void RebuildTemplateEditor()
    {
        TemplateEditorList.Children.Clear();
        foreach (var row in _templateRows)
        {
            row.Root.Margin = new Thickness(Math.Max(0, row.Level - 2) * 16, 0, 0, 0);
            row.LevelButton.Content = new string('#', row.Level);
            TemplateEditorList.Children.Add(row.Root);
        }
    }

    private TemplateEditorRow CreateTemplateRow(int level, string title)
    {
        var handleText = new TextBlock
        {
            Text = new string('#', level),
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 12,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };
        handleText.Classes.Add("muted");
        var handle = new Border
        {
            Width = 32,
            MinHeight = 32,
            Child = handleText,
            Cursor = new Cursor(StandardCursorType.SizeAll)
        };
        handle.Classes.Add("template-drag-handle");

        var nameBox = new TextBox
        {
            Text = title,
            FontSize = 13,
            MinHeight = 32,
            Height = 32,
            Padding = new Thickness(8, 4)
        };
        nameBox.Classes.Add("field");

        var levelButton = new Button
        {
            Width = 40,
            MinHeight = 32,
            Height = 32,
            Padding = new Thickness(0),
            FontFamily = new FontFamily("Cascadia Mono, Consolas"),
            FontSize = 12
        };
        levelButton.Classes.Add("secondary");

        var addChildButton = new Button
        {
            Content = "+",
            Width = 32,
            MinHeight = 32,
            Height = 32,
            Padding = new Thickness(0),
            FontSize = 18
        };
        addChildButton.Classes.Add("secondary");
        ToolTip.SetTip(addChildButton, "添加子标题");

        var deleteButton = new Button
        {
            Content = "×",
            Width = 32,
            MinHeight = 32,
            Height = 32,
            Padding = new Thickness(0),
            FontSize = 17
        };
        deleteButton.Classes.Add("template-row-delete");
        ToolTip.SetTip(deleteButton, "删除标题");

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("32,*,40,32,32"),
            ColumnSpacing = 4
        };
        grid.Children.Add(handle);
        Grid.SetColumn(nameBox, 1);
        grid.Children.Add(nameBox);
        Grid.SetColumn(levelButton, 2);
        grid.Children.Add(levelButton);
        Grid.SetColumn(addChildButton, 3);
        grid.Children.Add(addChildButton);
        Grid.SetColumn(deleteButton, 4);
        grid.Children.Add(deleteButton);

        var row = new TemplateEditorRow(level, title, handle, nameBox, levelButton, grid);
        var levelMenu = new MenuFlyout();
        for (var option = 2; option <= 6; option++)
        {
            var targetLevel = option;
            var item = new MenuItem
            {
                Header = new string('#', targetLevel),
                IsChecked = targetLevel == level
            };
            item.Click += (_, _) => ChangeTemplateRowLevel(row, targetLevel);
            levelMenu.Items.Add(item);
        }
        levelButton.Flyout = levelMenu;
        addChildButton.Click += (_, _) => AddTemplateChild(row);
        deleteButton.Click += (_, _) => DeleteTemplateRow(row);
        handle.PointerPressed += (_, args) => OnTemplateDragPressed(row, args);
        handle.PointerMoved += OnTemplateDragMoved;
        handle.PointerReleased += OnTemplateDragReleased;
        handle.PointerCaptureLost += OnTemplateDragCaptureLost;
        return row;
    }

    private void OnAddTopLevelTemplateHeadingClick(object? sender, RoutedEventArgs e)
    {
        ErrorText.IsVisible = false;
        _templateRows.Add(CreateTemplateRow(2, "新标题"));
        RebuildTemplateEditor();
    }

    private void AddTemplateChild(TemplateEditorRow row)
    {
        ErrorText.IsVisible = false;
        var insertAt = GetTemplateSubtreeEndIndex(row);
        var childLevel = Math.Min(6, row.Level + 1);
        _templateRows.Insert(insertAt, CreateTemplateRow(childLevel, "新标题"));
        RebuildTemplateEditor();
    }

    private void DeleteTemplateRow(TemplateEditorRow row)
    {
        ErrorText.IsVisible = false;
        var start = _templateRows.IndexOf(row);
        if (start < 0)
        {
            return;
        }
        var end = GetTemplateSubtreeEndIndex(row);
        _templateRows.RemoveRange(start, end - start);
        RebuildTemplateEditor();
    }

    private void ChangeTemplateRowLevel(TemplateEditorRow row, int targetLevel)
    {
        ErrorText.IsVisible = false;
        var start = _templateRows.IndexOf(row);
        if (start < 0)
        {
            return;
        }
        var delta = targetLevel - row.Level;
        var end = GetTemplateSubtreeEndIndex(row);
        var shifted = _templateRows.Skip(start).Take(end - start)
            .Select(item => item.Level + delta)
            .ToList();
        if (shifted.Any(level => level is < 2 or > 6))
        {
            ShowTemplateError("标题层级必须在二级到六级之间，子树不能超出范围。");
            return;
        }
        if (targetLevel > 2 && GetTemplateParent(row, targetLevel) is null)
        {
            ShowTemplateError("该标题没有合适的父标题，不能设置为这个层级。");
            return;
        }
        for (var index = start; index < end; index++)
        {
            _templateRows[index].Level += delta;
        }
        RebuildTemplateEditor();
    }

    private void ShowTemplateError(string message)
    {
        ErrorText.Text = message;
        ErrorText.IsVisible = true;
    }

    private List<TemplateEditorRow> GetTemplateSiblings(TemplateEditorRow row)
    {
        var parent = GetTemplateParent(row, row.Level);
        return _templateRows
            .Where(candidate => candidate.Level == row.Level)
            .Where(candidate => ReferenceEquals(GetTemplateParent(candidate, candidate.Level), parent))
            .ToList();
    }

    private TemplateEditorRow? GetTemplateParent(TemplateEditorRow row, int level)
    {
        var index = _templateRows.IndexOf(row);
        for (var cursor = index - 1; cursor >= 0; cursor--)
        {
            if (_templateRows[cursor].Level < level)
            {
                return _templateRows[cursor];
            }
        }
        return null;
    }

    private int GetTemplateSubtreeEndIndex(TemplateEditorRow row)
    {
        var start = _templateRows.IndexOf(row);
        if (start < 0)
        {
            return -1;
        }
        for (var index = start + 1; index < _templateRows.Count; index++)
        {
            if (_templateRows[index].Level <= row.Level)
            {
                return index;
            }
        }
        return _templateRows.Count;
    }

    private void MoveTemplateRow(TemplateEditorRow row, int siblingOffset)
    {
        var step = Math.Sign(siblingOffset);
        for (var moved = 0; moved < Math.Abs(siblingOffset); moved++)
        {
            var siblings = GetTemplateSiblings(row);
            var siblingIndex = siblings.IndexOf(row);
            var adjacentIndex = siblingIndex + step;
            if (siblingIndex < 0 || adjacentIndex < 0 || adjacentIndex >= siblings.Count)
            {
                return;
            }
            var start = _templateRows.IndexOf(row);
            var end = GetTemplateSubtreeEndIndex(row);
            var adjacent = siblings[adjacentIndex];
            var adjacentStart = _templateRows.IndexOf(adjacent);
            var adjacentEnd = GetTemplateSubtreeEndIndex(adjacent);
            var block = _templateRows.GetRange(start, end - start);
            _templateRows.RemoveRange(start, end - start);
            var insertAt = step < 0 ? adjacentStart : adjacentEnd - block.Count;
            _templateRows.InsertRange(insertAt, block);
        }
        RebuildTemplateEditor();
    }

    private void OnTemplateDragPressed(TemplateEditorRow row, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }
        _templateDrag = new TemplateDragState(
            row,
            row.Handle,
            e.Pointer,
            DateTime.UtcNow);
        e.Pointer.Capture(row.Handle);
        e.Handled = true;
    }

    private void OnTemplateDragMoved(object? sender, PointerEventArgs e)
    {
        var drag = _templateDrag;
        if (drag is null || !ReferenceEquals(e.Pointer, drag.Pointer))
        {
            return;
        }
        if (!drag.IsDragging)
        {
            if ((DateTime.UtcNow - drag.StartedAt).TotalMilliseconds
                < TemplateDragHoldMilliseconds)
            {
                return;
            }
            drag.IsDragging = true;
            drag.Row.Root.Opacity = 0.45;
        }
        e.Handled = true;
        UpdateTemplateDropIndicator(drag.Row, e.GetPosition(TemplateDragOverlay).Y);
    }

    private void OnTemplateDragReleased(object? sender, PointerReleasedEventArgs e)
    {
        var drag = _templateDrag;
        if (drag is null || !ReferenceEquals(e.Pointer, drag.Pointer))
        {
            return;
        }
        var wasDragging = drag.IsDragging;
        var targetIndex = wasDragging
            ? FindTemplateDropIndex(drag.Row, e.GetPosition(TemplateDragOverlay).Y)
            : -1;
        EndTemplateDrag();
        e.Handled = wasDragging;
        if (!wasDragging)
        {
            return;
        }
        var siblings = GetTemplateSiblings(drag.Row);
        var current = siblings.IndexOf(drag.Row);
        if (targetIndex >= 0 && targetIndex != current)
        {
            MoveTemplateRow(drag.Row, targetIndex - current);
        }
    }

    private void OnTemplateDragCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_templateDrag is not null && ReferenceEquals(e.Pointer, _templateDrag.Pointer))
        {
            EndTemplateDrag();
        }
    }

    private void CancelTemplateDrag()
    {
        if (_templateDrag is not null)
        {
            EndTemplateDrag();
        }
    }

    private void OnSettingsWindowKeyDown(object? sender, KeyEventArgs e)
    {
        if (_templateDrag?.IsDragging == true && e.Key == Key.Escape)
        {
            CancelTemplateDrag();
            e.Handled = true;
        }
    }

    private void UpdateTemplateDropIndicator(TemplateEditorRow row, double pointerY)
    {
        var siblings = GetTemplateSiblings(row);
        var bounds = GetTemplateRowBounds(siblings);
        if (bounds.Count == 0)
        {
            TemplateDropIndicator.IsVisible = false;
            return;
        }
        var boundaries = bounds.Select(item => item.Top).ToList();
        var last = siblings[^1];
        var lastRow = _templateRows[GetTemplateSubtreeEndIndex(last) - 1];
        boundaries.Add(GetTemplateRowBounds([lastRow])[0].Bottom);
        var selected = boundaries
            .Select((position, index) => (position, index, distance: Math.Abs(pointerY - position)))
            .OrderBy(item => item.distance)
            .First();
        Canvas.SetLeft(TemplateDropIndicator, bounds.Min(item => item.Left));
        Canvas.SetTop(TemplateDropIndicator, selected.position - 1);
        TemplateDropIndicator.Width = bounds.Max(item => item.Right) - bounds.Min(item => item.Left);
        TemplateDropIndicator.IsVisible = true;
    }

    private int FindTemplateDropIndex(TemplateEditorRow row, double pointerY)
    {
        var siblings = GetTemplateSiblings(row);
        var bounds = GetTemplateRowBounds(siblings);
        if (bounds.Count == 0)
        {
            return -1;
        }
        var boundaries = bounds.Select(item => item.Top).ToList();
        var lastRow = _templateRows[GetTemplateSubtreeEndIndex(siblings[^1]) - 1];
        boundaries.Add(GetTemplateRowBounds([lastRow])[0].Bottom);
        var boundary = boundaries
            .Select((position, index) => (position, index, distance: Math.Abs(pointerY - position)))
            .OrderBy(item => item.distance)
            .First().index;
        var current = siblings.IndexOf(row);
        return boundary > current ? boundary - 1 : boundary;
    }

    private List<TemplateRowBounds> GetTemplateRowBounds(
        IReadOnlyList<TemplateEditorRow> rows)
    {
        var result = new List<TemplateRowBounds>();
        foreach (var row in rows)
        {
            if (row.Root.TranslatePoint(default, TemplateDragOverlay) is not { } topLeft)
            {
                continue;
            }
            result.Add(new TemplateRowBounds(
                topLeft.X,
                topLeft.Y,
                topLeft.X + row.Root.Bounds.Width,
                topLeft.Y + row.Root.Bounds.Height));
        }
        return result;
    }

    private void EndTemplateDrag()
    {
        if (_templateDrag is not null)
        {
            _templateDrag.Row.Root.Opacity = 1;
            _templateDrag.Pointer.Capture(null);
            _templateDrag = null;
        }
        TemplateDropIndicator.IsVisible = false;
    }

    private void OnModuleHeadingTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (!_initializing)
        {
            UpdateTemplateFixedPreview();
        }
    }

    private void UpdateTemplateFixedPreview()
    {
        var quick = string.IsNullOrWhiteSpace(QuickThoughtsHeadingBox.Text)
            ? AppSettings.DefaultQuickThoughtsHeading
            : QuickThoughtsHeadingBox.Text.Trim();
        var timeGrid = string.IsNullOrWhiteSpace(TimeGridHeadingBox.Text)
            ? AppSettings.DefaultTimeGridHeading
            : TimeGridHeadingBox.Text.Trim();
        TemplateFixedPreview.Text =
            $"## {quick}　　固定\n## {timeGrid}　　固定";
    }

    private sealed class TemplateEditorRow(
        int level,
        string title,
        Border handle,
        TextBox nameBox,
        Button levelButton,
        Grid root)
    {
        public int Level { get; set; } = level;
        public string Title { get; set; } = title;
        public Border Handle { get; } = handle;
        public TextBox NameBox { get; } = nameBox;
        public Button LevelButton { get; } = levelButton;
        public Grid Root { get; } = root;
    }

    private sealed class TemplateDragState(
        TemplateEditorRow row,
        Border handle,
        IPointer pointer,
        DateTime startedAt)
    {
        public TemplateEditorRow Row { get; } = row;
        public Border Handle { get; } = handle;
        public IPointer Pointer { get; } = pointer;
        public DateTime StartedAt { get; } = startedAt;
        public bool IsDragging { get; set; }
    }

    private sealed record TemplateRowBounds(
        double Left,
        double Top,
        double Right,
        double Bottom);
}
