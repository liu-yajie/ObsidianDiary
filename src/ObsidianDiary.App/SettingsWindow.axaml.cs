using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed partial class SettingsWindow : Window
{
    private readonly AppServices _services;
    private readonly string _registeredMainHotkey;
    private readonly string _registeredQuickHotkey;
    private IReadOnlyList<TemplateHeading> _template;
    private TextBox? _recordingHotkeyBox;
    private TextBox? _invalidHotkeyBox;
    private string _recordingOriginalText = string.Empty;
    private bool _initializing = true;

    public SettingsWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();
        Icon = ApplicationIconFactory.Create();
        var settings = services.Settings;
        _registeredMainHotkey = settings.MainWindowHotkey;
        _registeredQuickHotkey = settings.QuickCaptureHotkey;
        _template = settings.Template
            .Select(item => new TemplateHeading(item.Level, item.Text))
            .ToList();
        VaultPathBox.Text = settings.VaultPath;
        DailyFolderBox.Text = settings.DailyFolder;
        QuickThoughtsHeadingBox.Text = settings.QuickThoughtsHeading;
        TimeGridHeadingBox.Text = settings.TimeGridHeading;
        MainWindowHotkeyBox.Text = settings.MainWindowHotkey;
        HotkeyBox.Text = settings.QuickCaptureHotkey;
        StartWithWindowsBox.IsChecked = settings.StartWithWindows;
        foreach (var category in settings.TimeGridCategories)
        {
            AddTimeGridCategoryRow(category);
        }
        UpdateTemplatePreview();
        _initializing = false;
        ValidateHotkeys(checkAvailability: false);
    }

    private async void OnBrowseVaultClick(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择 Obsidian vault",
            AllowMultiple = false
        });
        var folder = folders.FirstOrDefault();
        if (folder is not null)
        {
            VaultPathBox.Text = folder.Path.LocalPath;
        }
    }

    private async void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        ErrorText.IsVisible = false;
        SaveStatusText.IsVisible = false;
        if (!ValidateHotkeys(checkAvailability: true))
        {
            _invalidHotkeyBox?.Focus();
            return;
        }
        var settingsSaved = false;
        var settingsNotified = false;
        try
        {
            var settings = _services.Settings.Clone();
            var sourceNames = _services.Settings.ModuleNames;
            var quickThoughtsHeading = (QuickThoughtsHeadingBox.Text ?? string.Empty).Trim();
            var timeGridHeading = (TimeGridHeadingBox.Text ?? string.Empty).Trim();
            ValidateModuleHeadings(
                quickThoughtsHeading,
                timeGridHeading);
            settings.VaultPath = (VaultPathBox.Text ?? string.Empty).Trim();
            settings.DailyFolder = (DailyFolderBox.Text ?? string.Empty).Trim();
            settings.MainWindowHotkey = (MainWindowHotkeyBox.Text ?? string.Empty).Trim();
            settings.QuickCaptureHotkey = (HotkeyBox.Text ?? string.Empty).Trim();
            settings.StartWithWindows = StartWithWindowsBox.IsChecked == true;
            settings.Template = _template
                .Select(item => new TemplateHeading(item.Level, item.Text))
                .ToList();
            settings.RenameQuickThoughtsHeading(quickThoughtsHeading);
            settings.RenameTimeGridHeading(timeGridHeading);
            ValidateModuleHeadingsAgainstTemplate(
                quickThoughtsHeading,
                timeGridHeading,
                settings.Template);
            var timeGridCategories = _timeGridCategoryRows
                .Select(row => new TimeGridCategory(
                    (row.NameBox.Text ?? string.Empty).Trim(),
                    (string?)row.ColorButton.Content ?? string.Empty))
                .ToList();
            ValidateTimeGridCategories(timeGridCategories);
            settings.TimeGridCategories = timeGridCategories;
            settings.Normalize();

            if (settings.VaultPath.Length > 0)
            {
                if (!Directory.Exists(settings.VaultPath))
                {
                    throw new InvalidOperationException("Vault 文件夹不存在。");
                }
                if (Path.IsPathRooted(settings.DailyFolder))
                {
                    throw new InvalidOperationException("日记基础目录必须是相对路径。");
                }
                new DiaryPathResolver().Resolve(
                    settings,
                    DateOnly.FromDateTime(DateTime.Today));
            }

            var mainHotkey = HotkeyGesture.Parse(settings.MainWindowHotkey);
            var quickHotkey = HotkeyGesture.Parse(settings.QuickCaptureHotkey);
            if (mainHotkey.Modifiers == quickHotkey.Modifiers
                && mainHotkey.VirtualKey == quickHotkey.VirtualKey)
            {
                throw new InvalidOperationException("两个快捷键不能相同。");
            }
            _services.SaveSettings(settings, notify: false);
            settingsSaved = true;
            _template = settings.Template
                .Select(item => new TemplateHeading(item.Level, item.Text))
                .ToList();
            SetSavingState(true, "正在保存设置…");
            var migration = new DiaryModuleMigrationResult(0, 0, [], []);
            if (settings.VaultPath.Length > 0)
            {
                var migrationProgress = new Progress<DiaryMigrationProgress>(value =>
                {
                    SaveStatusText.Text =
                        $"正在更新历史日记：已检查 {value.ScannedFiles} 篇，已更新 {value.UpdatedFiles} 篇…";
                });
                migration = await _services.ModuleMigration.RenameAsync(
                    settings,
                    sourceNames,
                    migrationProgress);
            }
            _services.NotifySettingsChanged();
            settingsNotified = true;
            SetSavingState(false, null);
            if (migration.Conflicts.Count > 0 || migration.Failures.Count > 0)
            {
                ErrorText.Text = FormatMigrationIssues(migration);
                ErrorText.IsVisible = true;
                return;
            }
            Close();
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Settings save failed");
            if (settingsSaved && !settingsNotified)
            {
                _services.NotifySettingsChanged();
            }
            SetSavingState(false, null);
            ErrorText.Text = exception.Message;
            ErrorText.IsVisible = true;
        }
    }

    private void SetSavingState(bool saving, string? status)
    {
        SaveButton.IsEnabled = !saving;
        CancelButton.IsEnabled = !saving;
        SaveStatusText.Text = status ?? string.Empty;
        SaveStatusText.IsVisible = saving;
    }

    private static string FormatMigrationIssues(DiaryModuleMigrationResult migration)
    {
        var issues = migration.Conflicts
            .Concat(migration.Failures)
            .Select(issue =>
                $"{Path.GetFileNameWithoutExtension(issue.Path)}：{issue.Reason}")
            .ToList();
        var visible = issues.Take(6).ToList();
        return $"设置已保存并更新 {migration.UpdatedFiles} 篇日记，但以下文件未自动更新：\n"
               + string.Join("\n", visible)
               + (issues.Count > visible.Count
                   ? $"\n另有 {issues.Count - visible.Count} 个文件未列出。"
                   : string.Empty);
    }

    private void OnResetTemplateClick(object? sender, RoutedEventArgs e)
    {
        _template = AppSettings.CreateDefaultTemplate();
        UpdateTemplatePreview();
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close();

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            BeginMoveDrag(e);
        }
    }

    private void OnTitleBarCloseClick(object? sender, RoutedEventArgs e) => Close();

    private static void ValidateModuleHeadings(
        string quickThoughtsHeading,
        string timeGridHeading)
    {
        if (quickThoughtsHeading.Length == 0 || timeGridHeading.Length == 0)
        {
            throw new InvalidOperationException("固定模块名称不能为空。");
        }
        if (quickThoughtsHeading.Length > 30 || timeGridHeading.Length > 30)
        {
            throw new InvalidOperationException("固定模块名称不能超过 30 个字符。");
        }
        if (quickThoughtsHeading.IndexOfAny(['#', '\r', '\n']) >= 0
            || timeGridHeading.IndexOfAny(['#', '\r', '\n']) >= 0)
        {
            throw new InvalidOperationException("固定模块名称不能包含 # 或换行。");
        }
        if (string.Equals(
                quickThoughtsHeading,
                timeGridHeading,
                StringComparison.Ordinal)
            || string.Equals(
                quickThoughtsHeading,
                AppSettings.DefaultTimeGridHeading,
                StringComparison.Ordinal)
            || string.Equals(
                timeGridHeading,
                AppSettings.DefaultQuickThoughtsHeading,
                StringComparison.Ordinal))
        {
            throw new InvalidOperationException("碎碎念和时间格必须使用不同且不冲突的名称。");
        }
    }

    private static void ValidateModuleHeadingsAgainstTemplate(
        string quickThoughtsHeading,
        string timeGridHeading,
        IReadOnlyList<TemplateHeading> template)
    {
        var levelTwoHeadings = template
            .Where(item => item.Level == 2)
            .Select(item => item.Text)
            .ToList();
        if (levelTwoHeadings.Count(title => string.Equals(
                title,
                quickThoughtsHeading,
                StringComparison.Ordinal)) != 1)
        {
            throw new InvalidOperationException("碎碎念名称与模板中的其他标题冲突。");
        }
        if (levelTwoHeadings.Contains(timeGridHeading, StringComparer.Ordinal))
        {
            throw new InvalidOperationException("时间格名称与模板中的其他标题冲突。");
        }
    }

    private void OnHotkeyBoxGotFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox box || _recordingHotkeyBox == box)
        {
            return;
        }

        EndHotkeyRecording();
        _recordingHotkeyBox = box;
        _recordingOriginalText = box.Text ?? string.Empty;
        box.Text = string.Empty;
        box.PlaceholderText = "请按下新的组合键";
        SetFieldStatus(GetHotkeyStatus(box), "等待按键…", isError: false);
    }

    private void OnHotkeyBoxLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is not TextBox box || _recordingHotkeyBox != box)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(box.Text))
        {
            box.Text = _recordingOriginalText;
        }
        EndHotkeyRecording();
        ValidateHotkeys(checkAvailability: false);
    }

    private void OnHotkeyBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox box || _recordingHotkeyBox != box)
        {
            return;
        }

        if (e.Key == Key.Escape)
        {
            box.Text = _recordingOriginalText;
            EndHotkeyRecording();
            ValidateHotkeys(checkAvailability: false);
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Tab)
        {
            return;
        }

        if ((e.Key == Key.Back || e.Key == Key.Delete)
            && e.KeyModifiers == KeyModifiers.None)
        {
            box.Text = _recordingOriginalText;
            EndHotkeyRecording();
            ValidateHotkeys(checkAvailability: false);
            e.Handled = true;
            return;
        }

        if (IsModifierKey(e.Key))
        {
            SetFieldStatus(
                GetHotkeyStatus(box),
                "继续按下主键…",
                isError: false);
            return;
        }

        if (!TryFormatRecordedHotkey(e, out var display, out var error))
        {
            SetFieldStatus(GetHotkeyStatus(box), error, isError: true);
            e.Handled = true;
            return;
        }

        box.Text = display;
        SetFieldStatus(GetHotkeyStatus(box), null, isError: false);
        ValidateHotkeys(checkAvailability: true);
        e.Handled = true;
    }

    private void OnHotkeyTextChanged(object? sender, TextChangedEventArgs e)
    {
        if (_initializing
            || sender is not TextBox box
            || _recordingHotkeyBox == box)
        {
            return;
        }
        ValidateHotkeys(checkAvailability: false);
    }

    private bool ValidateHotkeys(bool checkAvailability)
    {
        if (_initializing)
        {
            return true;
        }

        _invalidHotkeyBox = null;
        var mainValid = TryParseHotkeyField(
            MainWindowHotkeyBox,
            MainWindowHotkeyStatus,
            out var mainGesture);
        var quickValid = TryParseHotkeyField(
            HotkeyBox,
            QuickHotkeyStatus,
            out var quickGesture);
        var valid = mainValid && quickValid;

        if (mainGesture is not null
            && quickGesture is not null
            && mainGesture.Modifiers == quickGesture.Modifiers
            && mainGesture.VirtualKey == quickGesture.VirtualKey)
        {
            const string duplicate = "两个快捷键不能相同。";
            SetFieldStatus(MainWindowHotkeyStatus, duplicate, isError: true);
            SetFieldStatus(QuickHotkeyStatus, duplicate, isError: true);
            _invalidHotkeyBox ??= HotkeyBox;
            valid = false;
        }
        else if (valid && checkAvailability)
        {
            valid &= CheckHotkeyAvailability(
                MainWindowHotkeyBox,
                MainWindowHotkeyStatus,
                mainGesture,
                _registeredMainHotkey);
            valid &= CheckHotkeyAvailability(
                HotkeyBox,
                QuickHotkeyStatus,
                quickGesture,
                _registeredQuickHotkey);
        }

        return valid;
    }

    private bool TryParseHotkeyField(
        TextBox box,
        TextBlock status,
        out HotkeyGesture? gesture)
    {
        try
        {
            gesture = HotkeyGesture.Parse(box.Text ?? string.Empty);
            SetFieldStatus(status, null, isError: false);
            return true;
        }
        catch (Exception exception)
        {
            gesture = null;
            SetFieldStatus(status, exception.Message, isError: true);
            _invalidHotkeyBox ??= box;
            return false;
        }
    }

    private bool CheckHotkeyAvailability(
        TextBox box,
        TextBlock status,
        HotkeyGesture? gesture,
        string registeredText)
    {
        if (gesture is null)
        {
            return false;
        }

        try
        {
            var registered = HotkeyGesture.Parse(registeredText);
            if (registered.Modifiers == gesture.Modifiers
                && registered.VirtualKey == gesture.VirtualKey)
            {
                return true;
            }
        }
        catch
        {
        }

        var error = GlobalHotkeyService.CheckAvailability(gesture);
        if (string.IsNullOrWhiteSpace(error))
        {
            return true;
        }

        SetFieldStatus(status, error, isError: true);
        _invalidHotkeyBox ??= box;
        return false;
    }

    private void EndHotkeyRecording()
    {
        if (_recordingHotkeyBox is not null)
        {
            _recordingHotkeyBox.PlaceholderText = "点击后按下快捷键";
        }
        _recordingHotkeyBox = null;
        _recordingOriginalText = string.Empty;
    }

    private TextBlock GetHotkeyStatus(TextBox box) =>
        box == MainWindowHotkeyBox
            ? MainWindowHotkeyStatus
            : QuickHotkeyStatus;

    private static void SetFieldStatus(
        TextBlock status,
        string? message,
        bool isError)
    {
        status.Classes.Set("error", isError);
        status.Text = message ?? string.Empty;
        status.IsVisible = !string.IsNullOrWhiteSpace(message);
    }

    private static bool IsModifierKey(Key key) =>
        key is Key.LeftCtrl
            or Key.RightCtrl
            or Key.LeftShift
            or Key.RightShift
            or Key.LeftAlt
            or Key.RightAlt
            or Key.LWin
            or Key.RWin;

    private static bool TryFormatRecordedHotkey(
        KeyEventArgs e,
        out string display,
        out string error)
    {
        display = string.Empty;
        error = string.Empty;
        var modifiers = new List<string>();
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control))
        {
            modifiers.Add("Ctrl");
        }
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt))
        {
            modifiers.Add("Alt");
        }
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            modifiers.Add("Shift");
        }
        if (e.KeyModifiers.HasFlag(KeyModifiers.Meta))
        {
            modifiers.Add("Win");
        }

        if (modifiers.Count == 0)
        {
            error = "快捷键至少需要一个修饰键和一个按键。";
            return false;
        }

        var key = FormatKey(e.Key);
        if (key is null)
        {
            error = "快捷键只支持字母、数字、空格、Enter 和 F1-F24。";
            return false;
        }

        display = string.Join("+", modifiers.Append(key));
        return true;
    }

    private static string? FormatKey(Key key)
    {
        if (key == Key.Space)
        {
            return "Space";
        }
        if (key is Key.Return or Key.Enter)
        {
            return "Enter";
        }

        var value = (int)key;
        if (value >= (int)Key.A && value <= (int)Key.Z)
        {
            return ((char)('A' + value - (int)Key.A)).ToString();
        }
        if (value >= (int)Key.D0 && value <= (int)Key.D9)
        {
            return (value - (int)Key.D0).ToString();
        }
        if (value >= (int)Key.F1 && value <= (int)Key.F24)
        {
            return $"F{value - (int)Key.F1 + 1}";
        }
        return null;
    }

    private void UpdateTemplatePreview()
    {
        TemplatePreviewBox.Text = string.Join(
            Environment.NewLine,
            _template.Select(item => new string('#', item.Level) + " " + item.Text));
    }

}
