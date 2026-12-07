using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed partial class MainWindow : Window
{
    private readonly AppServices _services;
    private readonly MainWindowViewModel _viewModel;
    private DiaryCalendar? _calendar;
    private Flyout? _calendarFlyout;
    private bool _allowClose;
    private bool _initialized;

    public MainWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();
        if (double.TryParse(
                Environment.GetEnvironmentVariable("OBSIDIAN_DIARY_WINDOW_WIDTH"),
                out var testWidth))
        {
            Width = Math.Max(MinWidth, testWidth);
        }
        if (double.TryParse(
                Environment.GetEnvironmentVariable("OBSIDIAN_DIARY_WINDOW_HEIGHT"),
                out var testHeight))
        {
            Height = Math.Max(MinHeight, testHeight);
        }
        _viewModel = new MainWindowViewModel(services);
        DataContext = _viewModel;
        Icon = ApplicationIconFactory.Create();
        Closing += OnClosing;
        Opened += async (_, _) =>
        {
            _initialized = true;
            await _viewModel.InitializeAsync();
        };
        Activated += async (_, _) =>
        {
            if (!_initialized || !IsActive)
            {
                return;
            }
            await _viewModel.ReloadAsync();
        };
    }

    public void AllowClose() => _allowClose = true;

    public void RefreshSettings()
    {
        _viewModel.RefreshSettings();
    }

    public void ReportError(string message) => _viewModel.ReportError(message);

    public void ShowSetup() => _viewModel.ForceSetupVisible();

    public Task RefreshTodayFromQuickCaptureAsync() =>
        _viewModel.LoadDateAsync(MainWindowViewModel.Today);

    private void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }
        e.Cancel = true;
        Hide();
    }

    private async void OnSettingsClick(object? sender, RoutedEventArgs e)
    {
        if (Application.Current is App app)
        {
            await app.OpenSettingsAsync();
        }
    }

    private async void OnChooseVaultClick(object? sender, RoutedEventArgs e)
    {
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择 Obsidian vault",
            AllowMultiple = false
        });
        var folder = folders.FirstOrDefault();
        if (folder is null)
        {
            return;
        }
        _viewModel.SetVaultPath(folder.Path.LocalPath);
    }

    private void OnCalendarClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel.HasError || sender is not Button button)
        {
            return;
        }
        _calendar ??= CreateCalendar();
        _calendar.Initialize(_viewModel.SelectedDate, _viewModel.HasEntry);
        _calendarFlyout ??= new Flyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight,
            PlacementConstraintAdjustment =
                PopupPositionerConstraintAdjustment.SlideX
                | PopupPositionerConstraintAdjustment.SlideY
                | PopupPositionerConstraintAdjustment.FlipX
                | PopupPositionerConstraintAdjustment.FlipY
                | PopupPositionerConstraintAdjustment.ResizeY,
            Content = _calendar
        };
        _calendarFlyout.ShowAt(button);
    }

    private DiaryCalendar CreateCalendar()
    {
        var calendar = new DiaryCalendar();
        calendar.DateSelected += async date =>
        {
            _calendarFlyout?.Hide();
            await _viewModel.LoadDateAsync(date);
        };
        return calendar;
    }

    private async void OnModuleMenuClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: DiaryModuleViewModel module } button)
        {
            return;
        }

        var menu = new MenuFlyout
        {
            Placement = PlacementMode.BottomEdgeAlignedRight
        };

        if (!module.IsPreamble)
        {
            AddMenuItem(menu, "新增同级标题", () => _ = _viewModel.AddHeadingAsync(module, false));
            AddMenuItem(menu, "新增子标题", () => _ = _viewModel.AddHeadingAsync(module, true));

            foreach (var level in Enumerable.Range(2, 5))
            {
                if (level == module.Level || module.IsQuickThoughts)
                {
                    continue;
                }
                var targetLevel = level;
                AddMenuItem(
                    menu,
                    $"改为 {new string('#', targetLevel)} 标题",
                    () => _ = module.ChangeLevelAsync(targetLevel));
            }
        }

        if (!module.IsPreamble && !module.IsQuickThoughts)
        {
            var inTemplate = _viewModel.IsInTemplate(module);
            AddMenuItem(
                menu,
                inTemplate ? "从默认模板移除" : "设为默认模板",
                () => _viewModel.SetTemplateMembership(module, !inTemplate));
        }

        if (!module.IsPreamble && !module.IsQuickThoughts)
        {
            menu.Items.Add(new Separator());
            AddMenuItem(
                menu,
                "删除标题（正文保留）",
                async () =>
                {
                    if (await ConfirmHeadingDeleteAsync(module))
                    {
                        await _viewModel.DeleteHeadingAsync(module);
                    }
                },
                danger: true);
        }

        button.Flyout = menu;
        menu.ShowAt(button);
    }

    private async void OnHeadingLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: DiaryModuleViewModel module })
        {
            await module.CommitTitleAsync();
        }
    }

    private async void OnBodyLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: DiaryModuleViewModel module })
        {
            await _viewModel.SaveBodyNowAsync(module);
        }
    }

    private static void AddMenuItem(
        MenuFlyout menu,
        string header,
        Action action,
        bool danger = false)
    {
        var item = new MenuItem
        {
            Header = header,
            Command = new RelayCommand(action)
        };
        if (danger)
        {
            item.Foreground = new SolidColorBrush(Color.Parse("#B42318"));
        }
        menu.Items.Add(item);
    }

    private async Task<bool> ConfirmHeadingDeleteAsync(DiaryModuleViewModel module)
    {
        var dialog = new Window
        {
            Title = "删除标题",
            Width = 420,
            Height = 220,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = CreateConfirmContent(module.Title, out var confirm, out var cancel)
        };
        var result = false;
        confirm.Click += (_, _) =>
        {
            result = true;
            dialog.Close();
        };
        cancel.Click += (_, _) => dialog.Close();
        await dialog.ShowDialog(this);
        return result;
    }

    private static Control CreateConfirmContent(
        string title,
        out Button confirm,
        out Button cancel)
    {
        confirm = new Button
        {
            Content = "删除标题",
            Classes = { "primary" }
        };
        cancel = new Button
        {
            Content = "取消",
            Classes = { "secondary" }
        };
        return new Border
        {
            Padding = new Avalonia.Thickness(24),
            Child = new StackPanel
            {
                Spacing = 18,
                Children =
                {
                    new TextBlock
                    {
                        Text = $"删除“{title}”这个标题？",
                        FontSize = 20,
                        FontWeight = Avalonia.Media.FontWeight.SemiBold,
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap
                    },
                    new TextBlock
                    {
                        Text = "标题下的正文和子标题都会保留，并归入上一个有效标题。",
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap,
                        Classes = { "secondary" }
                    },
                    new StackPanel
                    {
                        Orientation = Avalonia.Layout.Orientation.Horizontal,
                        Spacing = 8,
                        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                        Children = { cancel, confirm }
                    }
                }
            }
        };
    }
}
