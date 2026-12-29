using System.Collections.ObjectModel;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed class TimeGridViewModel : ObservableObject
{
    private const int AutoSaveDelayMilliseconds = 600;
    private readonly Func<DateOnly> _getSelectedDate;
    private readonly Func<AppSettings> _getSettings;
    private readonly Func<DateOnly, string, Task<bool>> _saveBody;
    private readonly Func<DateTime> _getNow;
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private readonly List<string> _preservedLines = [];
    private CancellationTokenSource? _autoSaveCancellation;
    private string _notice = string.Empty;
    private string _heading = AppSettings.DefaultTimeGridHeading;

    public TimeGridViewModel(
        Func<DateOnly> getSelectedDate,
        Func<AppSettings> getSettings,
        Func<DateOnly, string, Task<bool>> saveBody,
        Func<DateTime>? getNow = null)
    {
        _getSelectedDate = getSelectedDate;
        _getSettings = getSettings;
        _saveBody = saveBody;
        _getNow = getNow ?? (() => DateTime.Now);
        Rows = [];
        Categories = [];
        RefreshCategories();
    }

    public ObservableCollection<TimeGridRowViewModel> Rows { get; }
    public ObservableCollection<TimeGridCategoryOptionViewModel> Categories { get; }

    public string Heading
    {
        get => _heading;
        private set => SetProperty(ref _heading, value);
    }

    public string Notice
    {
        get => _notice;
        private set
        {
            if (SetProperty(ref _notice, value))
            {
                OnPropertyChanged(nameof(HasNotice));
            }
        }
    }

    public bool HasNotice => Notice.Length > 0;

    public void Load(IEnumerable<TimeGridEntry> entries, string heading)
    {
        Heading = string.IsNullOrWhiteSpace(heading)
            ? AppSettings.DefaultTimeGridHeading
            : heading;
        _autoSaveCancellation?.Cancel();
        _autoSaveCancellation?.Dispose();
        _autoSaveCancellation = null;
        _preservedLines.Clear();
        Rows.Clear();
        foreach (var entry in entries)
        {
            if (entry.IsStructured)
            {
                Rows.Add(new TimeGridRowViewModel(entry, false, ScheduleAutoSave));
            }
            else if (entry.Raw.Length > 0)
            {
                _preservedLines.Add(entry.Raw);
            }
        }
        SortRows();
        Notice = string.Empty;
    }

    public void RefreshCategories()
    {
        Categories.Clear();
        foreach (var category in _getSettings().TimeGridCategories)
        {
            Categories.Add(new TimeGridCategoryOptionViewModel(category));
        }
    }

    public async Task AddEntryAsync()
    {
        await _writeGate.WaitAsync();
        try
        {
            if (!await CommitDirtyCoreAsync(Rows.Where(row => row.IsDirty).ToList()))
            {
                return;
            }

            Notice = string.Empty;
            var start = TimeGridMarkdown.FindNearestAvailableStart(
                _getNow(),
                Rows.Where(row => !row.IsDraft).Select(row => row.StartMinutes));
            if (start < 0)
            {
                Notice = "当前时刻及之前的时段都已记录。";
                return;
            }

            var draft = new TimeGridRowViewModel(
                new TimeGridEntry(
                    string.Empty,
                    start,
                    string.Empty,
                    string.Empty,
                    string.Empty),
                isDraft: true,
                changed: ScheduleAutoSave);
            Rows.Add(draft);
            SortRows();
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public async Task<bool> CommitRowAsync(TimeGridRowViewModel row)
    {
        await _writeGate.WaitAsync();
        try
        {
            if (!Rows.Contains(row) || !row.IsDirty)
            {
                return true;
            }
            return await CommitDirtyCoreAsync([row]);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public async Task<bool> CommitDirtyAsync()
    {
        await _writeGate.WaitAsync();
        try
        {
            return await CommitDirtyCoreAsync(Rows.Where(row => row.IsDirty).ToList());
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public async Task<bool> DeleteRowAsync(TimeGridRowViewModel row)
    {
        await _writeGate.WaitAsync();
        try
        {
            if (!Rows.Contains(row))
            {
                return true;
            }
            if (row.IsDraft)
            {
                Rows.Remove(row);
                Notice = string.Empty;
                return true;
            }

            var index = Rows.IndexOf(row);
            var snapshot = Rows.Where(candidate => !ReferenceEquals(candidate, row)).ToList();
            var versions = snapshot.ToDictionary(item => item, item => item.Version);
            Rows.Remove(row);
            if (!await _saveBody(_getSelectedDate(), BuildBody()))
            {
                Rows.Insert(Math.Min(index, Rows.Count), row);
                return false;
            }
            foreach (var item in snapshot)
            {
                item.MarkSaved(versions[item]);
            }
            Notice = string.Empty;
            return true;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public void SelectCategory(TimeGridRowViewModel row, string name)
    {
        if (!Rows.Contains(row))
        {
            return;
        }
        var option = Categories.FirstOrDefault(category =>
            string.Equals(category.Name, name, StringComparison.Ordinal));
        if (option is null)
        {
            return;
        }
        row.SetCategory(option.Marker, option.Name);
        ScheduleAutoSave(row);
        Notice = string.Empty;
    }

    public bool SetRowStart(TimeGridRowViewModel row, int startMinutes)
    {
        if (!Rows.Contains(row)
            || startMinutes is < TimeGridMarkdown.FirstSlotStart
                or > TimeGridMarkdown.LastSlotStart
            || startMinutes % 30 != 0
            || Rows.Any(other =>
                !ReferenceEquals(other, row)
                && !other.IsDraft
                && other.StartMinutes == startMinutes))
        {
            return false;
        }
        row.SetStartMinutes(startMinutes);
        ScheduleAutoSave(row);
        Notice = string.Empty;
        return true;
    }

    public void CancelDraft(TimeGridRowViewModel row)
    {
        if (row.IsDraft && Rows.Contains(row))
        {
            Rows.Remove(row);
            Notice = string.Empty;
        }
    }

    public bool IsSlotOccupied(int startMinutes, TimeGridRowViewModel forRow) =>
        Rows.Any(row =>
            !ReferenceEquals(row, forRow)
            && !row.IsDraft
            && row.StartMinutes == startMinutes);

    private void ScheduleAutoSave(TimeGridRowViewModel row)
    {
        if (!Rows.Contains(row) || !row.IsDirty)
        {
            return;
        }
        _autoSaveCancellation?.Cancel();
        _autoSaveCancellation?.Dispose();
        var cancellation = new CancellationTokenSource();
        _autoSaveCancellation = cancellation;
        _ = AutoSaveAsync(row, cancellation.Token);
    }

    private async Task AutoSaveAsync(
        TimeGridRowViewModel row,
        CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(AutoSaveDelayMilliseconds, cancellationToken);
            await CommitRowAsync(row);
        }
        catch (OperationCanceledException)
        {
        }
    }

    private async Task<bool> CommitDirtyCoreAsync(
        IReadOnlyList<TimeGridRowViewModel> dirtyRows)
    {
        foreach (var invalidDraft in dirtyRows
                     .Where(row => row.IsDraft && !row.HasCategory)
                     .ToList())
        {
            Rows.Remove(invalidDraft);
        }

        var toPersist = Rows
            .Where(row => !row.IsDraft || row.HasCategory)
            .ToList();
        if (!toPersist.Any(row => row.IsDirty))
        {
            Notice = string.Empty;
            return true;
        }

        var versions = toPersist.ToDictionary(row => row, row => row.Version);
        if (!await _saveBody(_getSelectedDate(), BuildBody()))
        {
            return false;
        }
        foreach (var row in toPersist)
        {
            row.MarkSaved(versions[row]);
        }
        SortRows();
        Notice = string.Empty;
        return true;
    }

    private string BuildBody()
    {
        var entries = Rows
            .Where(row => !row.IsDraft || row.HasCategory)
            .OrderBy(row => row.StartMinutes)
            .Select(row => row.ToEntry())
            .Concat(_preservedLines.Select(line => new TimeGridEntry(
                string.Empty,
                -1,
                string.Empty,
                string.Empty,
                line)));
        return TimeGridMarkdown.Serialize(entries);
    }

    private void SortRows()
    {
        var ordered = Rows.OrderBy(row => row.StartMinutes).ToList();
        if (Rows.SequenceEqual(ordered))
        {
            return;
        }
        Rows.Clear();
        foreach (var row in ordered)
        {
            Rows.Add(row);
        }
    }
}
