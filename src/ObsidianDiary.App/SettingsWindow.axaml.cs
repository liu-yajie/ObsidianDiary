using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed partial class SettingsWindow : Window
{
    private readonly AppServices _services;
    private IReadOnlyList<TemplateHeading> _template;

    public SettingsWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();
        Icon = ApplicationIconFactory.Create();
        var settings = services.Settings;
        _template = settings.Template
            .Select(item => new TemplateHeading(item.Level, item.Text))
            .ToList();
        VaultPathBox.Text = settings.VaultPath;
        DailyFolderBox.Text = settings.DailyFolder;
        MainWindowHotkeyBox.Text = settings.MainWindowHotkey;
        HotkeyBox.Text = settings.QuickCaptureHotkey;
        StartWithWindowsBox.IsChecked = settings.StartWithWindows;
        UpdateTemplatePreview();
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
        try
        {
            var settings = _services.Settings.Clone();
            settings.VaultPath = (VaultPathBox.Text ?? string.Empty).Trim();
            settings.DailyFolder = (DailyFolderBox.Text ?? string.Empty).Trim();
            settings.MainWindowHotkey = (MainWindowHotkeyBox.Text ?? string.Empty).Trim();
            settings.QuickCaptureHotkey = (HotkeyBox.Text ?? string.Empty).Trim();
            settings.StartWithWindows = StartWithWindowsBox.IsChecked == true;
            settings.Template = _template
                .Select(item => new TemplateHeading(item.Level, item.Text))
                .ToList();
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
            _services.SaveSettings(settings);
            Close();
        }
        catch (Exception exception)
        {
            AppLog.Write(exception, "Settings save failed");
            ErrorText.Text = exception.Message;
            ErrorText.IsVisible = true;
        }
    }

    private void OnResetTemplateClick(object? sender, RoutedEventArgs e)
    {
        _template = AppSettings.CreateDefaultTemplate();
        UpdateTemplatePreview();
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close();

    private void UpdateTemplatePreview()
    {
        TemplatePreviewBox.Text = string.Join(
            Environment.NewLine,
            _template.Select(item => new string('#', item.Level) + " " + item.Text));
    }
}
