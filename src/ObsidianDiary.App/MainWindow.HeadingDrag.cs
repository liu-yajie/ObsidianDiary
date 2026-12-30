using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ObsidianDiary.App;

internal sealed partial class MainWindow
{
    private const int HeadingDragHoldMilliseconds = 180;
    private HeadingDragState? _headingDrag;

    private void OnHeadingDragPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (sender is not Border
            {
                DataContext: DiaryModuleViewModel module
            } handle
            || !module.IsMovableHeading
            || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _headingDrag = new HeadingDragState(
            module,
            handle,
            e.Pointer,
            DateTime.UtcNow,
            e.GetPosition(this));
        e.Pointer.Capture(handle);
        e.Handled = true;
    }

    private void OnHeadingDragPointerMoved(object? sender, PointerEventArgs e)
    {
        var drag = _headingDrag;
        if (drag is null || !ReferenceEquals(e.Pointer, drag.Pointer))
        {
            return;
        }
        if (!drag.IsDragging)
        {
            if ((DateTime.UtcNow - drag.StartedAt).TotalMilliseconds
                < HeadingDragHoldMilliseconds)
            {
                return;
            }
            drag.IsDragging = true;
            drag.Handle.Classes.Add("dragging");
        }

        e.Handled = true;
        UpdateHeadingDropIndicator(drag.Module, e.GetPosition(this).Y);
    }

    private async void OnHeadingDragPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        var drag = _headingDrag;
        if (drag is null || !ReferenceEquals(e.Pointer, drag.Pointer))
        {
            return;
        }
        var wasDragging = drag.IsDragging;
        var targetIndex = wasDragging
            ? FindHeadingDropIndex(drag.Module, e.GetPosition(this).Y)
            : -1;
        EndHeadingDrag();
        e.Handled = wasDragging;
        if (!wasDragging)
        {
            return;
        }

        var siblings = _viewModel.GetHeadingSiblings(drag.Module);
        var currentIndex = siblings.ToList().IndexOf(drag.Module);
        var offset = targetIndex - currentIndex;
        if (offset != 0)
        {
            await _viewModel.MoveHeadingAsync(drag.Module, offset);
        }
    }

    private void OnHeadingDragPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_headingDrag is not null && ReferenceEquals(e.Pointer, _headingDrag.Pointer))
        {
            EndHeadingDrag();
        }
    }

    private void CancelHeadingDrag()
    {
        if (_headingDrag is null)
        {
            return;
        }
        EndHeadingDrag();
    }

    private void UpdateHeadingDropIndicator(DiaryModuleViewModel module, double pointerY)
    {
        var siblings = _viewModel.GetHeadingSiblings(module);
        var bounds = GetHeadingBounds(siblings);
        if (bounds.Count == 0)
        {
            HeadingDropIndicator.IsVisible = false;
            return;
        }

        var boundaryPositions = bounds.Select(item => item.Top).ToList();
        boundaryPositions.Add(bounds[^1].Bottom);
        var boundary = boundaryPositions
            .Select((position, index) => (position, index, distance: Math.Abs(pointerY - position)))
            .OrderBy(item => item.distance)
            .First();
        var left = bounds.Min(item => item.Left);
        var right = bounds.Max(item => item.Right);
        Canvas.SetLeft(HeadingDropIndicator, left);
        Canvas.SetTop(HeadingDropIndicator, boundary.position - 1);
        HeadingDropIndicator.Width = Math.Max(24, right - left);
        HeadingDropIndicator.IsVisible = true;
    }

    private int FindHeadingDropIndex(DiaryModuleViewModel module, double pointerY)
    {
        var siblings = _viewModel.GetHeadingSiblings(module);
        var bounds = GetHeadingBounds(siblings);
        if (bounds.Count == 0)
        {
            return -1;
        }
        var boundaries = bounds.Select(item => item.Top).Append(bounds[^1].Bottom).ToList();
        var boundaryIndex = boundaries
            .Select((position, index) => (position, index, distance: Math.Abs(pointerY - position)))
            .OrderBy(item => item.distance)
            .First().index;
        var currentIndex = siblings.ToList().IndexOf(module);
        return boundaryIndex > currentIndex ? boundaryIndex - 1 : boundaryIndex;
    }

    private List<HeadingBounds> GetHeadingBounds(
        IReadOnlyList<DiaryModuleViewModel> siblings)
    {
        var roots = this.GetVisualDescendants()
            .OfType<Control>()
            .Where(control => control.Classes.Contains("module"))
            .ToList();
        var result = new List<HeadingBounds>();
        foreach (var sibling in siblings)
        {
            var root = roots.FirstOrDefault(control =>
                ReferenceEquals(control.DataContext, sibling));
            if (root?.TranslatePoint(default, this) is not { } topLeft)
            {
                continue;
            }
            result.Add(new HeadingBounds(
                topLeft.X,
                topLeft.Y,
                topLeft.X + root.Bounds.Width,
                topLeft.Y + root.Bounds.Height));
        }
        return result;
    }

    private void EndHeadingDrag()
    {
        if (_headingDrag is not null)
        {
            _headingDrag.Handle.Classes.Remove("dragging");
            _headingDrag.Pointer.Capture(null);
            _headingDrag = null;
        }
        HeadingDropIndicator.IsVisible = false;
    }

    private sealed class HeadingDragState(
        DiaryModuleViewModel module,
        Border handle,
        IPointer pointer,
        DateTime startedAt,
        Point startPosition)
    {
        public DiaryModuleViewModel Module { get; } = module;
        public Border Handle { get; } = handle;
        public IPointer Pointer { get; } = pointer;
        public DateTime StartedAt { get; } = startedAt;
        public Point StartPosition { get; } = startPosition;
        public bool IsDragging { get; set; }
    }

    private sealed record HeadingBounds(
        double Left,
        double Top,
        double Right,
        double Bottom);
}
