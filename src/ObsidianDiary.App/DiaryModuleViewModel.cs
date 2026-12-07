using System.Collections.ObjectModel;
using System.Windows.Input;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed class DiaryModuleViewModel : ObservableObject
{
    private readonly Action<DiaryModuleViewModel> _scheduleBodySave;
    private readonly Func<DiaryModuleViewModel, Task> _commitTitle;
    private readonly Func<DiaryModuleViewModel, int, Task> _changeLevel;
    private readonly Action<DiaryModuleViewModel, bool> _insertHeading;
    private string _title;
    private string _body;
    private int _level;
    private bool _loading;
    private string _newQuickThought = string.Empty;

    public DiaryModuleViewModel(
        DiarySection section,
        string editorBody,
        Action<DiaryModuleViewModel> scheduleBodySave,
        Func<DiaryModuleViewModel, Task> commitTitle,
        Func<DiaryModuleViewModel, int, Task> changeLevel,
        Action<DiaryModuleViewModel, bool> insertHeading)
    {
        Identity = section.Identity;
        IsPreamble = section.IsPreamble;
        IsQuickThoughts = section.IsQuickThoughts;
        _title = section.Title;
        _body = editorBody;
        _level = section.Level;
        _scheduleBodySave = scheduleBodySave;
        _commitTitle = commitTitle;
        _changeLevel = changeLevel;
        _insertHeading = insertHeading;
        QuickThoughts = [];
        AddQuickThoughtCommand = new RelayCommand(AddQuickThought);
        RemoveQuickThoughtCommand = new RelayCommand<QuickThoughtRowViewModel>(RemoveQuickThought);
        AddSiblingCommand = new RelayCommand(() => _insertHeading(this, false));
        AddChildCommand = new RelayCommand(() => _insertHeading(this, true));
        CommitTitleCommand = new AsyncRelayCommand(CommitTitleAsync);
        BuildQuickThoughts(section.Body);
    }

    public SectionIdentity Identity { get; set; }
    public bool IsPreamble { get; }
    public bool IsQuickThoughts { get; }
    public bool IsRegular => !IsPreamble && !IsQuickThoughts;
    public bool ShowHeading => !IsPreamble;
    public bool ShowRegularBody => !IsQuickThoughts;
    public bool ShowQuickThoughts => IsQuickThoughts;
    public ObservableCollection<QuickThoughtRowViewModel> QuickThoughts { get; }
    public ICommand AddQuickThoughtCommand { get; }
    public ICommand RemoveQuickThoughtCommand { get; }
    public ICommand AddSiblingCommand { get; }
    public ICommand AddChildCommand { get; }
    public ICommand CommitTitleCommand { get; }
    public string ErrorText { get; private set; } = string.Empty;
    public bool HasError => ErrorText.Length > 0;

    public string Title
    {
        get => _title;
        set
        {
            if (SetProperty(ref _title, value))
            {
                OnPropertyChanged(nameof(DisplayTitle));
            }
        }
    }

    public string DisplayTitle =>
        string.IsNullOrWhiteSpace(Title) ? "未命名标题" : Title;

    public string Body
    {
        get => _body;
        set
        {
            if (SetProperty(ref _body, value) && !_loading)
            {
                _scheduleBodySave(this);
            }
        }
    }

    public int Level
    {
        get => _level;
        set
        {
            if (SetProperty(ref _level, value))
            {
                OnPropertyChanged(nameof(TitleFontSize));
            }
        }
    }

    public double TitleFontSize => Level switch
    {
        <= 2 => 23,
        3 => 19,
        4 => 17,
        _ => 16
    };

    public string LevelLabel => new string('#', Math.Clamp(Level, 1, 6));

    public string NewQuickThought
    {
        get => _newQuickThought;
        set => SetProperty(ref _newQuickThought, value);
    }

    public void SetError(string error)
    {
        ErrorText = error;
        OnPropertyChanged(nameof(ErrorText));
        OnPropertyChanged(nameof(HasError));
    }

    public void ClearError()
    {
        if (ErrorText.Length == 0)
        {
            return;
        }
        ErrorText = string.Empty;
        OnPropertyChanged(nameof(ErrorText));
        OnPropertyChanged(nameof(HasError));
    }

    public Task CommitTitleAsync() => _commitTitle(this);

    public Task ChangeLevelAsync(int level)
    {
        if (level == Level)
        {
            return Task.CompletedTask;
        }
        return _changeLevel(this, level);
    }

    public void ResetTitle(string title)
    {
        Title = title;
    }

    public async Task CommitQuickThoughtsAsync()
    {
        var body = QuickThoughtMarkdown.Serialize(QuickThoughts.Select(row => row.ToEntry()));
        _loading = true;
        try
        {
            Body = body;
        }
        finally
        {
            _loading = false;
        }
        _scheduleBodySave(this);
        await Task.CompletedTask;
    }

    private void AddQuickThought()
    {
        var text = NewQuickThought.TrimEnd();
        if (text.Length == 0)
        {
            return;
        }
        QuickThoughts.Add(new QuickThoughtRowViewModel(
            new QuickThoughtEntry(DateTime.Now.ToString("HH:mm"), text, text),
            OnQuickThoughtChanged));
        NewQuickThought = string.Empty;
        OnQuickThoughtChanged();
    }

    private void RemoveQuickThought(QuickThoughtRowViewModel row)
    {
        QuickThoughts.Remove(row);
        OnQuickThoughtChanged();
    }

    private void BuildQuickThoughts(string body)
    {
        _loading = true;
        try
        {
            QuickThoughts.Clear();
            foreach (var entry in QuickThoughtMarkdown.Parse(body))
            {
                QuickThoughts.Add(new QuickThoughtRowViewModel(entry, OnQuickThoughtChanged));
            }
        }
        finally
        {
            _loading = false;
        }
    }

    private void OnQuickThoughtChanged()
    {
        if (_loading)
        {
            return;
        }
        _ = CommitQuickThoughtsAsync();
    }
}
