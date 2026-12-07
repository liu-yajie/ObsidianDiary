using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using Avalonia.Threading;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed class MainWindowViewModel : ObservableObject
{
    private readonly AppServices _services;
    private readonly Dictionary<DiaryModuleViewModel, CancellationTokenSource> _bodySaves = [];
    private DateOnly _selectedDate;
    private bool _isEmptyNote;
    private string _errorMessage = string.Empty;

    public MainWindowViewModel(AppServices services)
    {
        _services = services;
        _selectedDate = DateOnly.FromDateTime(DateTime.Today);
        Modules = [];
        PreviousDayCommand = new AsyncRelayCommand(() => MoveDaysAsync(-1));
        NextDayCommand = new AsyncRelayCommand(() => MoveDaysAsync(1));
        TodayCommand = new AsyncRelayCommand(GoToTodayAsync);
        CreateTodayCommand = new AsyncRelayCommand(() => LoadDateAsync(
            SelectedDate,
            createIfMissing: true));
        AddTopLevelHeadingCommand = new AsyncRelayCommand(AddTopLevelHeadingAsync);
        DismissErrorCommand = new RelayCommand(() => DismissError());
    }

    public ObservableCollection<DiaryModuleViewModel> Modules { get; }
    public ICommand PreviousDayCommand { get; }
    public ICommand NextDayCommand { get; }
    public ICommand TodayCommand { get; }
    public ICommand CreateTodayCommand { get; }
    public ICommand AddTopLevelHeadingCommand { get; }
    public ICommand DismissErrorCommand { get; }

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);
    public bool HasVault => !string.IsNullOrWhiteSpace(_services.Settings.VaultPath);
    public bool ShowSetup => !HasVault;
    public bool ShowEditor => HasVault;
    public bool IsToday => SelectedDate == Today;
    public bool CanGoNext => SelectedDate < Today;
    public bool ShowEmptyState => HasVault && _isEmptyNote && Modules.Count == 0;
    public string EmptyTitle => IsToday ? "今天还没有日记" : "这一天还没有日记";

    public DateOnly SelectedDate
    {
        get => _selectedDate;
        private set
        {
            if (SetProperty(ref _selectedDate, value))
            {
                NotifyDateProperties();
            }
        }
    }

    public string DateLabel => SelectedDate.ToString(
        "yyyy.MM.dd",
        CultureInfo.GetCultureInfo("zh-CN"));

    public string ErrorMessage
    {
        get => _errorMessage;
        private set
        {
            if (SetProperty(ref _errorMessage, value))
            {
                if (value.Length > 0)
                {
                    AppLog.Write(value);
                }
                OnPropertyChanged(nameof(HasError));
            }
        }
    }

    public bool HasError => ErrorMessage.Length > 0;

    public async Task InitializeAsync() =>
        await LoadDateAsync(Today, createIfMissing: true);

    public async Task ReloadAsync() =>
        await LoadDateAsync(SelectedDate, createIfMissing: false);

    public async Task LoadDateAsync(
        DateOnly date,
        bool createIfMissing = false)
    {
        if (date > Today)
        {
            return;
        }

        SelectedDate = date;
        if (!HasVault)
        {
            Modules.Clear();
            NotifyShellProperties();
            return;
        }

        ErrorMessage = string.Empty;
        try
        {
            var snapshot = await _services.Diary.LoadAsync(
                date,
                createIfMissing || date == Today);
            Modules.Clear();
            if (!snapshot.Existed)
            {
                _isEmptyNote = true;
                NotifyShellProperties();
                return;
            }

            _isEmptyNote = string.IsNullOrWhiteSpace(snapshot.Content);
            var document = snapshot.Document;
            foreach (var section in document.Sections)
            {
                Modules.Add(CreateModule(section, document.EditorBody(section)));
            }
            NotifyShellProperties();
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Load diary failed");
            ErrorMessage = exception.Message;
            Modules.Clear();
            _isEmptyNote = true;
            NotifyShellProperties();
        }
    }

    public async Task SaveBodyNowAsync(DiaryModuleViewModel module)
    {
        if (_bodySaves.Remove(module, out var cancellation))
        {
            cancellation.Cancel();
            cancellation.Dispose();
        }
        try
        {
            await _services.Diary.ReplaceBodyAsync(
                SelectedDate,
                module.Identity,
                module.Body);
            module.ClearError();
            ErrorMessage = string.Empty;
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Save diary body failed");
            module.SetError(exception.Message);
            ErrorMessage = exception.Message;
        }
    }

    public async Task CommitTitleAsync(DiaryModuleViewModel module)
    {
        if (module.IsPreamble)
        {
            return;
        }
        var original = module.Title;
        var title = module.Title.Trim();
        if (title.Length == 0)
        {
            module.ResetTitle(original);
            return;
        }

        try
        {
            var snapshot = await _services.Diary.ReplaceHeadingAsync(
                SelectedDate,
                module.Identity,
                module.Level,
                title);
            var section = snapshot.Document.Sections.FirstOrDefault(item =>
                item.Order == module.Identity.Order);
            if (section is not null)
            {
                module.Identity = section.Identity;
            }
            module.ResetTitle(title);
            module.ClearError();
            ErrorMessage = string.Empty;
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Save diary title failed");
            module.ResetTitle(original);
            module.SetError(exception.Message);
            ErrorMessage = exception.Message;
        }
    }

    public async Task ChangeLevelAsync(DiaryModuleViewModel module, int level)
    {
        var original = module.Level;
        try
        {
            var snapshot = await _services.Diary.ReplaceHeadingAsync(
                SelectedDate,
                module.Identity,
                level,
                module.Title);
            var section = snapshot.Document.Sections.FirstOrDefault(item =>
                item.Order == module.Identity.Order);
            if (section is not null)
            {
                module.Identity = section.Identity;
                module.Level = section.Level;
            }
            ErrorMessage = string.Empty;
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Save diary title level failed");
            module.Level = original;
            module.SetError(exception.Message);
            ErrorMessage = exception.Message;
        }
    }

    public async Task DeleteHeadingAsync(DiaryModuleViewModel module)
    {
        try
        {
            await _services.Diary.DeleteHeadingAsync(SelectedDate, module.Identity);
            await ReloadAsync();
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Delete diary title failed");
            ErrorMessage = exception.Message;
        }
    }

    public async Task AddHeadingAsync(DiaryModuleViewModel? anchor, bool child)
    {
        try
        {
            await _services.Diary.InsertHeadingAsync(
                SelectedDate,
                anchor?.Identity,
                child,
                "新标题");
            await ReloadAsync();
            ErrorMessage = string.Empty;
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Add diary title failed");
            ErrorMessage = exception.Message;
        }
    }

    public void SetTemplateMembership(DiaryModuleViewModel module, bool included)
    {
        if (module.IsPreamble || module.IsQuickThoughts || !HasVault)
        {
            return;
        }

        var settings = _services.Settings.Clone();
        if (included)
        {
            AddHeadingAndAncestors(settings.Template, module);
        }
        else
        {
            RemoveTemplateHeading(settings.Template, module);
        }

        _services.SaveSettings(settings);
    }

    public bool IsInTemplate(DiaryModuleViewModel module) =>
        _services.Settings.Template.Any(item =>
            item.Level == module.Level
            && string.Equals(item.Text, module.Title, StringComparison.Ordinal));

    public void SetVaultPath(string path)
    {
        var settings = _services.Settings.Clone();
        settings.VaultPath = path;
        _services.SaveSettings(settings);
        OnPropertyChanged(nameof(HasVault));
        OnPropertyChanged(nameof(ShowSetup));
        OnPropertyChanged(nameof(ShowEditor));
        _ = InitializeAsync();
    }

    public bool HasEntry(DateOnly date)
    {
        try
        {
            return File.Exists(new DiaryPathResolver().Resolve(_services.Settings, date));
        }
        catch
        {
            return false;
        }
    }

    public void RefreshSettings()
    {
        OnPropertyChanged(nameof(HasVault));
        OnPropertyChanged(nameof(ShowSetup));
        OnPropertyChanged(nameof(ShowEditor));
        if (HasVault)
        {
            _ = LoadDateAsync(SelectedDate);
        }
        else
        {
            Modules.Clear();
            NotifyShellProperties();
        }
    }

    public void ReportError(string message) => ErrorMessage = message;

    public void ForceSetupVisible()
    {
        OnPropertyChanged(nameof(HasVault));
        OnPropertyChanged(nameof(ShowSetup));
        OnPropertyChanged(nameof(ShowEditor));
    }

    public void DismissError() => ErrorMessage = string.Empty;

    private DiaryModuleViewModel CreateModule(DiarySection section, string body) =>
        new(
            section,
            body,
            ScheduleBodySave,
            CommitTitleAsync,
            ChangeLevelAsync);

    private async Task MoveDaysAsync(int offset)
    {
        if (HasError)
        {
            return;
        }
        var next = SelectedDate.AddDays(offset);
        if (next > Today)
        {
            return;
        }
        await LoadDateAsync(next);
    }

    private async Task GoToTodayAsync()
    {
        if (HasError)
        {
            return;
        }
        await LoadDateAsync(Today);
    }

    private async Task AddTopLevelHeadingAsync()
    {
        if (!HasVault)
        {
            return;
        }
        await LoadDateAsync(SelectedDate, createIfMissing: true);
        await AddHeadingAsync(null, false);
    }

    private void ScheduleBodySave(DiaryModuleViewModel module)
    {
        if (_bodySaves.Remove(module, out var previous))
        {
            previous.Cancel();
            previous.Dispose();
        }
        var cancellation = new CancellationTokenSource();
        _bodySaves[module] = cancellation;
        _ = DebouncedSaveAsync(module, cancellation.Token);
    }

    private async Task DebouncedSaveAsync(
        DiaryModuleViewModel module,
        CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(600, cancellationToken);
            await Dispatcher.UIThread.InvokeAsync(() => SaveBodyNowAsync(module));
        }
        catch (OperationCanceledException)
        {
        }
    }

    private void NotifyDateProperties()
    {
        OnPropertyChanged(nameof(DateLabel));
        OnPropertyChanged(nameof(IsToday));
        OnPropertyChanged(nameof(CanGoNext));
        NotifyShellProperties();
    }

    private void NotifyShellProperties()
    {
        OnPropertyChanged(nameof(ShowEmptyState));
        OnPropertyChanged(nameof(EmptyTitle));
        OnPropertyChanged(nameof(IsToday));
        OnPropertyChanged(nameof(CanGoNext));
    }

    private static void RemoveTemplateHeading(
        ICollection<TemplateHeading> template,
        DiaryModuleViewModel module)
    {
        var list = template.ToList();
        var index = list.FindIndex(item =>
            item.Level == module.Level
            && string.Equals(item.Text, module.Title, StringComparison.Ordinal));
        if (index < 0)
        {
            return;
        }

        var removeThrough = list.FindIndex(index + 1, item => item.Level <= module.Level);
        if (removeThrough < 0)
        {
            removeThrough = list.Count;
        }
        for (var current = removeThrough - 1; current >= index; current--)
        {
            list.RemoveAt(current);
        }
        template.Clear();
        foreach (var item in list)
        {
            template.Add(item);
        }
    }

    private void AddHeadingAndAncestors(
        ICollection<TemplateHeading> template,
        DiaryModuleViewModel module)
    {
        var path = BuildHeadingPath(module);
        var list = template.ToList();
        for (var pathIndex = 0; pathIndex < path.Count; pathIndex++)
        {
            var heading = path[pathIndex];
            var existingIndex = list.FindIndex(item =>
                item.Level == heading.Level
                && string.Equals(item.Text, heading.Text, StringComparison.Ordinal));
            if (existingIndex >= 0)
            {
                continue;
            }

            var parentIndex = -1;
            if (pathIndex > 0)
            {
                var parent = path[pathIndex - 1];
                parentIndex = list.FindIndex(item =>
                    item.Level == parent.Level
                    && string.Equals(item.Text, parent.Text, StringComparison.Ordinal));
            }

            var insertAt = parentIndex >= 0
                ? FindEndOfTemplateSubtree(list, parentIndex)
                : list.FindIndex(item =>
                    item.Level == 2
                    && string.Equals(
                        item.Text,
                        AppSettings.QuickThoughtsHeading,
                        StringComparison.Ordinal));
            if (insertAt < 0)
            {
                insertAt = list.Count;
            }
            list.Insert(insertAt, heading);
        }

        template.Clear();
        foreach (var item in list)
        {
            template.Add(item);
        }
    }

    private List<TemplateHeading> BuildHeadingPath(DiaryModuleViewModel module)
    {
        var moduleIndex = Modules.IndexOf(module);
        if (moduleIndex < 0)
        {
            return [new TemplateHeading(module.Level, module.Title)];
        }

        var path = new List<DiaryModuleViewModel> { module };
        var currentLevel = module.Level;
        for (var index = moduleIndex - 1; index >= 0 && currentLevel > 2; index--)
        {
            var candidate = Modules[index];
            if (candidate.IsPreamble || candidate.Level >= currentLevel)
            {
                continue;
            }
            path.Add(candidate);
            currentLevel = candidate.Level;
        }
        path.Reverse();
        return path
            .Select(item => new TemplateHeading(item.Level, item.Title))
            .ToList();
    }

    private static int FindEndOfTemplateSubtree(
        IReadOnlyList<TemplateHeading> template,
        int headingIndex)
    {
        var level = template[headingIndex].Level;
        for (var index = headingIndex + 1; index < template.Count; index++)
        {
            if (template[index].Level <= level)
            {
                return index;
            }
        }
        return template.Count;
    }
}
