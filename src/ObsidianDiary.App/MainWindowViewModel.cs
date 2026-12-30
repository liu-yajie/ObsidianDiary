using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Input;
using Avalonia.Threading;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed partial class MainWindowViewModel : ObservableObject
{
    private const int BodySaveDelayMilliseconds = 600;

    private readonly AppServices _services;
    private readonly Dictionary<
        DiaryModuleViewModel,
        (DateOnly Date, CancellationTokenSource Cancellation)> _bodySaves = [];
    private readonly HashSet<DiaryModuleViewModel> _pendingTitleSaves = [];
    private readonly Dictionary<DiaryModuleViewModel, DateOnly> _moduleDates = [];
    private readonly SemaphoreSlim _writeGate = new(1, 1);
    private DateOnly _selectedDate;
    private string _errorMessage = string.Empty;
    private string _workingContent = string.Empty;
    private Func<Task<bool>>? _retryOperation;
    private DateOnly _calendarDate;
    private DateOnly? _failedRolloverDate;

    public MainWindowViewModel(AppServices services)
    {
        _services = services;
        _selectedDate = DateOnly.FromDateTime(DateTime.Today);
        Modules = [];
        TimeGrid = new TimeGridViewModel(
            () => SelectedDate,
            () => _services.Settings,
            SaveTimeGridBodyAsync);
        PreviousDayCommand = new AsyncRelayCommand(() => MoveDaysAsync(-1));
        NextDayCommand = new AsyncRelayCommand(() => MoveDaysAsync(1));
        TodayCommand = new AsyncRelayCommand(GoToTodayAsync);
        AddTopLevelHeadingCommand = new AsyncRelayCommand(AddTopLevelHeadingAsync);
        DismissErrorCommand = new RelayCommand(() => DismissError());
        RetryErrorCommand = new AsyncRelayCommand(
            RetryErrorAsync,
            () => _retryOperation is not null);
    }

    public ObservableCollection<DiaryModuleViewModel> Modules { get; }
    public TimeGridViewModel TimeGrid { get; }
    public ICommand PreviousDayCommand { get; }
    public ICommand NextDayCommand { get; }
    public ICommand TodayCommand { get; }
    public ICommand AddTopLevelHeadingCommand { get; }
    public ICommand DismissErrorCommand { get; }
    public ICommand RetryErrorCommand { get; }

    public static DateOnly Today => DateOnly.FromDateTime(DateTime.Today);
    public bool HasVault => !string.IsNullOrWhiteSpace(_services.Settings.VaultPath);
    public bool ShowSetup => !HasVault;
    public bool ShowEditor => HasVault;
    public bool IsToday => SelectedDate == Today;
    public bool CanGoNext => SelectedDate < Today;
    public bool ShowTimeGrid => ShowEditor;

    public event Action<DiaryModuleViewModel>? DraftEditorRequested;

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
    public bool CanRetryError => _retryOperation is not null;

    public async Task InitializeAsync()
    {
        var today = Today;
        _calendarDate = today;
        _failedRolloverDate = null;
        string? rolloverError = null;
        if (HasVault)
        {
            try
            {
                await _services.Diary.DeleteEmptyDiariesAsync();
            }
            catch (Exception exception)
            {
                AppLog.Write(exception, "Delete empty diaries failed");
            }
            try
            {
                await _services.TaskRollover.RolloverAsync(today);
            }
            catch (Exception exception)
            {
                AppLog.Write(exception, "Move unfinished tasks on startup failed");
                _failedRolloverDate = today;
                _calendarDate = today.AddDays(-1);
                rolloverError = exception.Message;
            }
        }

        if (await LoadDateAsync(today) && rolloverError is not null)
        {
            ShowError(
                rolloverError,
                () => RetryTaskRolloverAsync(today));
        }
    }

    public async Task ReloadAsync() =>
        await LoadDateAsync(SelectedDate);

    public async Task OnActivatedAsync()
    {
        var today = Today;
        if (today > _calendarDate)
        {
            await CheckCalendarDayAsync();
            return;
        }
        await ReloadAsync();
    }

    public async Task CheckCalendarDayAsync()
    {
        var today = Today;
        if (today <= _calendarDate
            || !HasVault
            || _failedRolloverDate == today)
        {
            return;
        }
        if (!await FlushPendingSavesAsync())
        {
            return;
        }

        var previousCalendarDate = _calendarDate;
        try
        {
            await _services.TaskRollover.RolloverAsync(today);
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Move unfinished tasks at midnight failed");
            _failedRolloverDate = today;
            ShowError(
                exception.Message,
                () => RetryTaskRolloverAsync(today));
            return;
        }

        _calendarDate = today;
        _failedRolloverDate = null;
        var nextDate = SelectedDate == previousCalendarDate
            ? today
            : SelectedDate;
        await LoadDateAsync(nextDate);
    }

    public async Task<bool> LoadDateAsync(DateOnly date)
    {
        if (date > Today)
        {
            return false;
        }

        if (!await FlushPendingSavesAsync())
        {
            return false;
        }

        SelectedDate = date;
        if (!HasVault)
        {
            Modules.Clear();
            TimeGrid.Load([], _services.Settings.TimeGridHeading);
            ApplyMetadata(DiaryMetadata.Empty);
            NotifyShellProperties();
            return true;
        }

        _metadataSaveFailed = false;
        ClearError();
        await _writeGate.WaitAsync();
        try
        {
            var snapshot = await _services.Diary.LoadAsync(
                date,
                createIfMissing: true);
            ClearModuleState();
            Modules.Clear();
            _workingContent = snapshot.Content;
            ApplyMetadata(snapshot.Metadata);
            var document = snapshot.Document;
            foreach (var section in document.Sections)
            {
                if (section.IsTimeGrid)
                {
                    continue;
                }
                Modules.Add(CreateModule(
                    date,
                    section,
                    document.EditorBody(section)));
            }
            var timeGridSection = document.Sections.FirstOrDefault(
                section => section.IsTimeGrid);
            TimeGrid.Load(timeGridSection is null
                ? []
                : TimeGridMarkdown.Parse(document.EditorBody(timeGridSection)),
                timeGridSection?.Title ?? _services.Settings.TimeGridHeading);
            if (!snapshot.Existed)
            {
                var firstEditor = Modules.FirstOrDefault(module =>
                    module.ShowRegularBody && !module.IsPreamble);
                if (firstEditor is not null)
                {
                    firstEditor.BeginDraftEdit();
                    DraftEditorRequested?.Invoke(firstEditor);
                }
            }
            NotifyShellProperties();
            return true;
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Load diary failed");
            ShowError(
                exception.Message,
                () => LoadDateAsync(date));
            ClearModuleState();
            Modules.Clear();
            TimeGrid.Load([], _services.Settings.TimeGridHeading);
            _workingContent = string.Empty;
            ApplyMetadata(DiaryMetadata.Empty);
            NotifyShellProperties();
            return false;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public async Task<bool> SaveBodyNowAsync(DiaryModuleViewModel module)
    {
        if (_bodySaves.Remove(module, out var pending))
        {
            pending.Cancellation.Cancel();
            pending.Cancellation.Dispose();
        }

        var date = GetModuleDate(module);
        var draftContent = date == SelectedDate ? _workingContent : null;
        await _writeGate.WaitAsync();
        try
        {
            var snapshot = await _services.Diary.ReplaceBodyAsync(
                date,
                module.Identity,
                module.Body,
                draftContent);
            if (date == SelectedDate)
            {
                _workingContent = snapshot.Content;
            }
            module.ClearError();
            ClearErrorWhenAllModulesSaved();
            return true;
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Save diary body failed");
            module.SetError(exception.Message);
            _bodySaves[module] = (date, new CancellationTokenSource());
            ShowError(
                exception.Message,
                () => SaveBodyNowAsync(module));
            return false;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public async Task<bool> FlushPendingSavesAsync()
    {
        if (!HasVault)
        {
            return true;
        }

        if (!await CommitDiaryTitleAsync())
        {
            return false;
        }

        if (!await TimeGrid.CommitDirtyAsync())
        {
            return false;
        }

        foreach (var module in _pendingTitleSaves.ToList())
        {
            await CommitTitleAsync(module);
            if (_pendingTitleSaves.Contains(module))
            {
                return false;
            }
        }

        foreach (var module in _bodySaves.Keys.ToList())
        {
            if (!await SaveBodyNowAsync(module))
            {
                return false;
            }
        }
        return true;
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

        var date = GetModuleDate(module);
        var draftContent = date == SelectedDate ? _workingContent : null;
        await _writeGate.WaitAsync();
        try
        {
            var snapshot = await _services.Diary.ReplaceHeadingAsync(
                date,
                module.Identity,
                module.Level,
                title,
                draftContent);
            if (date == SelectedDate)
            {
                _workingContent = snapshot.Content;
            }
            var section = snapshot.Document.Sections.FirstOrDefault(item =>
                item.Order == module.Identity.Order);
            if (section is not null)
            {
                module.Identity = section.Identity;
            }
            module.ResetTitle(title);
            module.ClearError();
            _pendingTitleSaves.Remove(module);
            ClearErrorWhenAllModulesSaved();
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Save diary title failed");
            module.SetError(exception.Message);
            _pendingTitleSaves.Add(module);
            ShowError(
                exception.Message,
                async () =>
                {
                    await CommitTitleAsync(module);
                    return !HasError;
                });
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public async Task ChangeLevelAsync(DiaryModuleViewModel module, int level)
    {
        if (!await FlushPendingSavesAsync())
        {
            return;
        }

        var original = module.Level;
        var date = GetModuleDate(module);
        var draftContent = date == SelectedDate ? _workingContent : null;
        await _writeGate.WaitAsync();
        try
        {
            var snapshot = await _services.Diary.ReplaceHeadingAsync(
                date,
                module.Identity,
                level,
                module.Title,
                draftContent);
            if (date == SelectedDate)
            {
                _workingContent = snapshot.Content;
            }
            var section = snapshot.Document.Sections.FirstOrDefault(item =>
                item.Order == module.Identity.Order);
            if (section is not null)
            {
                module.Identity = section.Identity;
                module.Level = section.Level;
            }
            ClearErrorWhenAllModulesSaved();
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Save diary title level failed");
            module.Level = original;
            module.SetError(exception.Message);
            ShowError(exception.Message);
        }
        finally
        {
            _writeGate.Release();
        }
    }

    public async Task DeleteHeadingAsync(DiaryModuleViewModel module)
    {
        if (!await FlushPendingSavesAsync())
        {
            return;
        }

        var date = SelectedDate;
        DiarySnapshot snapshot;
        await _writeGate.WaitAsync();
        try
        {
            snapshot = await _services.Diary.DeleteHeadingAsync(
                date,
                module.Identity,
                _workingContent);
            ClearErrorWhenAllModulesSaved();
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Delete diary title failed");
            ShowError(exception.Message);
            return;
        }
        finally
        {
            _writeGate.Release();
        }
        ApplySnapshot(date, snapshot);
    }

    public async Task AddHeadingAsync(DiaryModuleViewModel? anchor, bool child)
    {
        if (!await FlushPendingSavesAsync())
        {
            return;
        }

        var date = SelectedDate;
        DiarySnapshot snapshot;
        await _writeGate.WaitAsync();
        try
        {
            snapshot = await _services.Diary.InsertHeadingAsync(
                date,
                anchor?.Identity,
                child,
                "新标题",
                _workingContent);
            ClearErrorWhenAllModulesSaved();
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Add diary title failed");
            ShowError(exception.Message);
            return;
        }
        finally
        {
            _writeGate.Release();
        }
        ApplySnapshot(date, snapshot);
    }

    public async Task<bool> MoveHeadingAsync(
        DiaryModuleViewModel module,
        int siblingOffset)
    {
        if (module.IsPreamble || module.IsQuickThoughts || siblingOffset == 0)
        {
            return false;
        }
        if (!await FlushPendingSavesAsync())
        {
            return false;
        }

        var date = SelectedDate;
        DiarySnapshot snapshot;
        await _writeGate.WaitAsync();
        try
        {
            snapshot = await _services.Diary.MoveHeadingAsync(
                date,
                module.Identity,
                siblingOffset,
                _workingContent);
            _workingContent = snapshot.Content;
            ClearErrorWhenAllModulesSaved();
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Move diary heading failed");
            ShowError(exception.Message);
            return false;
        }
        finally
        {
            _writeGate.Release();
        }
        ApplySnapshot(date, snapshot);
        return true;
    }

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
            TimeGrid.RefreshCategories();
            _ = ReloadAsync();
        }
        else
        {
            Modules.Clear();
            NotifyShellProperties();
        }
    }

    public void ReportError(string message) => ShowError(message);

    public void ForceSetupVisible()
    {
        OnPropertyChanged(nameof(HasVault));
        OnPropertyChanged(nameof(ShowSetup));
        OnPropertyChanged(nameof(ShowEditor));
    }

    public void DismissError() => ClearError();

    private DiaryModuleViewModel CreateModule(
        DateOnly date,
        DiarySection section,
        string body)
    {
        var module = new DiaryModuleViewModel(
            section,
            body,
            ScheduleBodySave,
            CommitTitleAsync,
            ChangeLevelAsync);
        _moduleDates[module] = date;
        return module;
    }

    private async Task MoveDaysAsync(int offset)
    {
        var next = SelectedDate.AddDays(offset);
        if (next > Today)
        {
            return;
        }
        await LoadDateAsync(next);
    }

    private async Task GoToTodayAsync()
    {
        await LoadDateAsync(Today);
    }

    private async Task AddTopLevelHeadingAsync()
    {
        if (!HasVault)
        {
            return;
        }
        if (Modules.Count == 0 && !await LoadDateAsync(SelectedDate))
        {
            return;
        }
        await AddHeadingAsync(null, false);
    }

    private void ApplySnapshot(DateOnly date, DiarySnapshot snapshot)
    {
        ClearModuleState();
        Modules.Clear();
        _workingContent = snapshot.Content;
        ApplyMetadata(snapshot.Metadata);
        var document = snapshot.Document;
        foreach (var section in document.Sections)
        {
            if (section.IsTimeGrid)
            {
                continue;
            }
            Modules.Add(CreateModule(
                date,
                section,
                document.EditorBody(section)));
        }
        var timeGridSection = document.Sections.FirstOrDefault(
            section => section.IsTimeGrid);
        TimeGrid.Load(timeGridSection is null
            ? []
            : TimeGridMarkdown.Parse(document.EditorBody(timeGridSection)),
            timeGridSection?.Title ?? _services.Settings.TimeGridHeading);
        NotifyShellProperties();
    }

    private async Task<bool> SaveTimeGridBodyAsync(DateOnly date, string body)
    {
        var draftContent = date == SelectedDate ? _workingContent : null;
        await _writeGate.WaitAsync();
        try
        {
            var snapshot = await _services.Diary.ReplaceTimeGridAsync(
                date,
                body,
                draftContent);
            if (date == SelectedDate)
            {
                _workingContent = snapshot.Content;
                NotifyShellProperties();
            }
            ClearErrorWhenAllModulesSaved();
            return true;
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Save time grid failed");
            ShowError(exception.Message);
            return false;
        }
        finally
        {
            _writeGate.Release();
        }
    }

    private void ScheduleBodySave(DiaryModuleViewModel module)
    {
        if (_bodySaves.Remove(module, out var previous))
        {
            previous.Cancellation.Cancel();
            previous.Cancellation.Dispose();
        }
        var cancellation = new CancellationTokenSource();
        _bodySaves[module] = (GetModuleDate(module), cancellation);
        _ = DebouncedSaveAsync(module, cancellation.Token);
    }

    private async Task DebouncedSaveAsync(
        DiaryModuleViewModel module,
        CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(BodySaveDelayMilliseconds, cancellationToken);
            await Dispatcher.UIThread.InvokeAsync(
                () => SaveBodyNowAsync(module));
        }
        catch (OperationCanceledException)
        {
        }
    }

    private DateOnly GetModuleDate(DiaryModuleViewModel module) =>
        _moduleDates.TryGetValue(module, out var date)
            ? date
            : SelectedDate;

    private void ClearModuleState()
    {
        foreach (var module in Modules)
        {
            _moduleDates.Remove(module);
            _pendingTitleSaves.Remove(module);
        }
    }

    private void ShowError(
        string message,
        Func<Task<bool>>? retryOperation = null)
    {
        _retryOperation = retryOperation;
        ErrorMessage = message;
        OnPropertyChanged(nameof(CanRetryError));
        (RetryErrorCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }

    private void ClearError()
    {
        _retryOperation = null;
        ErrorMessage = string.Empty;
        OnPropertyChanged(nameof(CanRetryError));
        (RetryErrorCommand as AsyncRelayCommand)?.RaiseCanExecuteChanged();
    }

    private void ClearErrorWhenAllModulesSaved()
    {
        if (!_metadataSaveFailed
            && _pendingTitleSaves.Count == 0
            && !Modules.Any(module => module.HasError))
        {
            ClearError();
        }
    }

    private async Task RetryErrorAsync()
    {
        var retryOperation = _retryOperation;
        if (retryOperation is not null)
        {
            await retryOperation();
        }
    }

    private async Task<bool> RetryTaskRolloverAsync(DateOnly expectedDate)
    {
        if (Today != expectedDate)
        {
            _failedRolloverDate = null;
            await CheckCalendarDayAsync();
            return !HasError;
        }
        _failedRolloverDate = null;
        await CheckCalendarDayAsync();
        return !HasError;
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
        OnPropertyChanged(nameof(ShowTimeGrid));
        OnPropertyChanged(nameof(IsToday));
        OnPropertyChanged(nameof(CanGoNext));
    }

}
