using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed class TimeGridCategoryOptionViewModel(TimeGridCategory category)
{
    public string Name { get; } = category.Name;
    public string Marker { get; } = category.Marker;
}
internal sealed class TimeGridRowViewModel : ObservableObject
{
    private readonly Action<TimeGridRowViewModel> _changed;
    private int _startMinutes;
    private string _marker;
    private string _category;
    private string _content;
    private bool _isDraft;
    private bool _isDirty;
    private int _version;

    public TimeGridRowViewModel(
        TimeGridEntry entry,
        bool isDraft,
        Action<TimeGridRowViewModel> changed)
    {
        _changed = changed;
        _startMinutes = entry.StartMinutes;
        _marker = entry.Marker;
        _category = entry.Category;
        _content = entry.Content;
        _isDraft = isDraft;
        _isDirty = isDraft;
    }

    public bool IsDraft => _isDraft;
    public bool IsDirty => _isDirty;
    public int Version => _version;
    public bool HasCategory => _category.Length > 0;
    public int StartMinutes => _startMinutes;
    public string TimeRangeLabel =>
        TimeGridMarkdown.FormatTime(_startMinutes) + "–"
        + TimeGridMarkdown.FormatTime(_startMinutes + 30);

    public string Marker
    {
        get => _marker;
        private set => SetProperty(ref _marker, value);
    }

    public string Category
    {
        get => _category;
        private set => SetProperty(ref _category, value);
    }

    public string Content
    {
        get => _content;
        set
        {
            if (!SetProperty(ref _content, value ?? string.Empty))
            {
                return;
            }
            Touch();
            _changed(this);
        }
    }

    internal void SetCategory(string marker, string category)
    {
        if (string.Equals(_marker, marker, StringComparison.Ordinal)
            && string.Equals(_category, category, StringComparison.Ordinal))
        {
            return;
        }
        _marker = marker;
        _category = category;
        OnPropertyChanged(nameof(Marker));
        OnPropertyChanged(nameof(Category));
        OnPropertyChanged(nameof(HasCategory));
        Touch();
    }

    internal void SetStartMinutes(int startMinutes)
    {
        if (_startMinutes == startMinutes)
        {
            return;
        }
        _startMinutes = startMinutes;
        OnPropertyChanged(nameof(StartMinutes));
        OnPropertyChanged(nameof(TimeRangeLabel));
        Touch();
    }

    internal void MarkSaved(int savedVersion)
    {
        if (_isDraft)
        {
            _isDraft = false;
            OnPropertyChanged(nameof(IsDraft));
        }
        if (_version == savedVersion && _isDirty)
        {
            _isDirty = false;
            OnPropertyChanged(nameof(IsDirty));
        }
    }

    internal TimeGridEntry ToEntry() => new(
        Marker,
        StartMinutes,
        Category,
        Content,
        string.Empty);

    private void Touch()
    {
        _version++;
        if (!_isDirty)
        {
            _isDirty = true;
            OnPropertyChanged(nameof(IsDirty));
        }
    }
}
