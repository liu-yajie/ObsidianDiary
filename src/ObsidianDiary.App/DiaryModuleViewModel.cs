using System.Collections.ObjectModel;
using System.Windows.Input;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed class DiaryModuleViewModel : ObservableObject
{
    private readonly Action<DiaryModuleViewModel> _scheduleBodySave;
    private readonly Func<DiaryModuleViewModel, Task> _commitTitle;
    private readonly Func<DiaryModuleViewModel, int, Task> _changeLevel;
    private string _title;
    private string _body;
    private int _level;
    private bool _loading;
    private bool _isEditingEmptyBody;
    private bool _isDraftRecordingModule;
    private string _newQuickThought = string.Empty;
    private bool _isAddingQuickThought;

    public DiaryModuleViewModel(
        DiarySection section,
        string editorBody,
        Action<DiaryModuleViewModel> scheduleBodySave,
        Func<DiaryModuleViewModel, Task> commitTitle,
        Func<DiaryModuleViewModel, int, Task> changeLevel)
    {
        Identity = section.Identity;
        IsPreamble = section.IsPreamble;
        IsQuickThoughts = section.IsQuickThoughts;
        _title = section.Title;
        _body = section.IsQuickThoughts
            ? editorBody
            : ChecklistMarkdown.ToEditorText(editorBody);
        _level = section.Level;
        _scheduleBodySave = scheduleBodySave;
        _commitTitle = commitTitle;
        _changeLevel = changeLevel;
        QuickThoughts = [];
        AddQuickThoughtCommand = new RelayCommand(AddQuickThought);
        BuildQuickThoughts(section.Body);
    }

    public SectionIdentity Identity { get; set; }
    public bool IsPreamble { get; }
    public bool IsQuickThoughts { get; }
    public bool IsMovableHeading => !IsPreamble && !IsQuickThoughts;
    public bool ShowHeading => !IsPreamble;
    public bool ShowRegularBody => !IsQuickThoughts;
    public bool ShowQuickThoughts => IsQuickThoughts;
    public bool HasBody => !string.IsNullOrWhiteSpace(_body);
    public bool IsBodyEditorVisible =>
        ShowRegularBody && (HasBody || _isEditingEmptyBody);
    public bool IsCompactModule =>
        ShowRegularBody && !HasBody && !_isEditingEmptyBody;
    public ObservableCollection<QuickThoughtRowViewModel> QuickThoughts { get; }
    public ICommand AddQuickThoughtCommand { get; }
    public string ErrorText { get; private set; } = string.Empty;
    public bool HasError => ErrorText.Length > 0;

    public string Title
    {
        get => _title;
        set => SetProperty(ref _title, value);
    }

    public string Body => IsQuickThoughts
        ? _body
        : ChecklistMarkdown.ToMarkdownText(_body);

    public string EditorBody
    {
        get => _body;
        set
        {
            if (!SetProperty(ref _body, value))
            {
                return;
            }

            NotifyBodyLayout();
            if (!_loading)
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
                OnPropertyChanged(nameof(LevelLabel));
            }
        }
    }

    public double TitleFontSize => Level switch
    {
        <= 2 => 17,
        3 => 16,
        _ => 15
    };

    public string LevelLabel => new string('#', Math.Clamp(Level, 1, 6));

    public string NewQuickThought
    {
        get => _newQuickThought;
        set => SetProperty(ref _newQuickThought, value);
    }

    public bool IsAddingQuickThought
    {
        get => _isAddingQuickThought;
        private set => SetProperty(ref _isAddingQuickThought, value);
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
            EditorBody = body;
        }
        finally
        {
            _loading = false;
        }
        _scheduleBodySave(this);
        await Task.CompletedTask;
    }

    public void BeginQuickThought() => IsAddingQuickThought = true;

    public void BeginBodyEdit()
    {
        if (!ShowRegularBody)
        {
            return;
        }
        _isEditingEmptyBody = true;
        NotifyBodyLayout();
    }

    public void BeginDraftEdit()
    {
        if (!ShowRegularBody)
        {
            return;
        }
        _isDraftRecordingModule = true;
        _isEditingEmptyBody = true;
        NotifyBodyLayout();
    }

    public void EndBodyEditIfEmpty()
    {
        if (HasBody || _isDraftRecordingModule)
        {
            return;
        }
        _isEditingEmptyBody = false;
        NotifyBodyLayout();
    }

    public void CancelQuickThought()
    {
        NewQuickThought = string.Empty;
        IsAddingQuickThought = false;
    }

    public void CancelQuickThoughtIfEmpty()
    {
        if (string.IsNullOrWhiteSpace(NewQuickThought))
        {
            CancelQuickThought();
        }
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
            OnQuickThoughtChanged,
            RemoveQuickThought));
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
                QuickThoughts.Add(new QuickThoughtRowViewModel(
                    entry,
                    OnQuickThoughtChanged,
                    RemoveQuickThought));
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

    private void NotifyBodyLayout()
    {
        OnPropertyChanged(nameof(HasBody));
        OnPropertyChanged(nameof(IsBodyEditorVisible));
        OnPropertyChanged(nameof(IsCompactModule));
    }
}
