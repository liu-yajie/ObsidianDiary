using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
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
    private bool _hidingAfterSave;
    private readonly DispatcherTimer _calendarTimer;

    public MainWindow(AppServices services)
    {
        _services = services;
        InitializeComponent();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty)
            {
                Classes.Set(
                    "maximized",
                    WindowState == WindowState.Maximized);
            }
        };
        AddHandler(
            KeyDownEvent,
            OnHeadingKeyDown,
            RoutingStrategies.Tunnel);
        AddHandler(
            PointerPressedEvent,
            OnWindowPointerPressed,
            RoutingStrategies.Tunnel);
        AddHandler(
            KeyDownEvent,
            OnBodyKeyDown,
            RoutingStrategies.Tunnel);
        AddHandler(
            TextInputEvent,
            OnBodyTextInput,
            RoutingStrategies.Tunnel);
        AddHandler(
            PointerPressedEvent,
            OnBodyPointerPressed,
            RoutingStrategies.Tunnel);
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
        _viewModel.DraftEditorRequested += OnDraftEditorRequested;
        DataContext = _viewModel;
        Icon = ApplicationIconFactory.Create();
        ApplyPinState();
        _calendarTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(15)
        };
        _calendarTimer.Tick += async (_, _) =>
            await _viewModel.CheckCalendarDayAsync();
        Closing += OnClosing;
        Opened += async (_, _) =>
        {
            _initialized = true;
            await _viewModel.InitializeAsync();
            _calendarTimer.Start();
        };
        Activated += async (_, _) =>
        {
            if (!_initialized || !IsActive)
            {
                return;
            }
            await _viewModel.OnActivatedAsync();
        };
    }

    public void AllowClose() => _allowClose = true;

    public void RefreshSettings()
    {
        _viewModel.RefreshSettings();
    }

    public void ReportError(string message) => _viewModel.ReportError(message);

    public void ShowSetup() => _viewModel.ForceSetupVisible();

    public Task<bool> FlushPendingSavesAsync() =>
        _viewModel.FlushPendingSavesAsync();

    public Task<bool> RefreshTodayFromQuickCaptureAsync() =>
        _viewModel.LoadDateAsync(MainWindowViewModel.Today);

    private void OnDraftEditorRequested(DiaryModuleViewModel module)
    {
        Dispatcher.UIThread.Post(() =>
        {
            var editor = this.GetVisualDescendants()
                .OfType<TextBox>()
                .FirstOrDefault(box =>
                    ReferenceEquals(box.DataContext, module)
                    && Equals(box.Tag, "regular-body")
                    && box.IsEffectivelyVisible);
            if (editor is null)
            {
                return;
            }
            editor.Focus();
            editor.CaretIndex = 0;
        }, DispatcherPriority.ContextIdle);
    }

    private void OnTitleBarPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        if (e.ClickCount == 2)
        {
            ToggleMaximized();
            e.Handled = true;
            return;
        }

        BeginMoveDrag(e);
    }

    private void OnPinClick(object? sender, RoutedEventArgs e)
    {
        try
        {
            _services.SaveWindowPinned(!Topmost);
            ApplyPinState();
        }
        catch (Exception exception)
        {
            _viewModel.ReportError(exception.Message);
        }
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) =>
        WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object? sender, RoutedEventArgs e) =>
        ToggleMaximized();

    private async void OnCloseClick(object? sender, RoutedEventArgs e) =>
        await HideAfterSaveAsync();

    private void ToggleMaximized() =>
        WindowState = WindowState == WindowState.Maximized
            ? WindowState.Normal
            : WindowState.Maximized;

    private void ApplyPinState()
    {
        var pinned = _services.Settings.PinWindowOnTop;
        Topmost = pinned;
        PinButton.IsChecked = pinned;
        var label = pinned ? "取消置顶" : "置顶窗口";
        ToolTip.SetTip(PinButton, label);
        AutomationProperties.SetName(PinButton, label);
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_allowClose)
        {
            return;
        }
        e.Cancel = true;
        await HideAfterSaveAsync();
    }

    private async Task HideAfterSaveAsync()
    {
        if (_hidingAfterSave)
        {
            return;
        }
        _hidingAfterSave = true;
        try
        {
            if (await _viewModel.FlushPendingSavesAsync())
            {
                Hide();
            }
        }
        finally
        {
            _hidingAfterSave = false;
        }
    }

    private async void OnSettingsClick(object? sender, RoutedEventArgs e)
    {
        if (Application.Current is App app)
        {
            await app.OpenSettingsAsync();
        }
    }

    private void OnBeginQuickThoughtClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { DataContext: DiaryModuleViewModel module } button)
        {
            return;
        }
        module.BeginQuickThought();
        if (button.Parent is Grid { Parent: StackPanel modulePanel }
            && modulePanel.GetVisualDescendants()
                .OfType<TextBox>()
                .FirstOrDefault(candidate => Equals(candidate.Tag, "inline-quick-thought"))
                is { } editor)
        {
            Dispatcher.UIThread.Post(() => editor.Focus());
        }
    }

    private void OnInlineQuickThoughtKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape
            && sender is TextBox { DataContext: DiaryModuleViewModel module })
        {
            module.CancelQuickThought();
            e.Handled = true;
        }
    }

    private void OnInlineQuickThoughtLostFocus(object? sender, RoutedEventArgs e)
    {
        if (sender is TextBox { DataContext: DiaryModuleViewModel module })
        {
            module.CancelQuickThoughtIfEmpty();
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

            if (!module.IsQuickThoughts)
            {
                var levelMenu = new MenuItem { Header = "标题层级" };
                foreach (var level in Enumerable.Range(2, 5))
                {
                    var targetLevel = level;
                    var levelItem = new MenuItem
                    {
                        Header = $"{ToChineseLevel(level)}标题",
                        IsChecked = level == module.Level,
                        Command = new RelayCommand(
                            () => _ = module.ChangeLevelAsync(targetLevel))
                    };
                    levelMenu.Items.Add(levelItem);
                }
                menu.Items.Add(levelMenu);
            }
        }

        if (!module.IsPreamble && !module.IsQuickThoughts)
        {
            menu.Items.Add(new Separator());
            AddMenuItem(
                menu,
                "上移",
                () => _ = _viewModel.MoveHeadingAsync(module, -1),
                enabled: _viewModel.CanMoveHeading(module, -1));
            AddMenuItem(
                menu,
                "下移",
                () => _ = _viewModel.MoveHeadingAsync(module, 1),
                enabled: _viewModel.CanMoveHeading(module, 1));
        }

        if (!module.IsPreamble && !module.IsQuickThoughts)
        {
            menu.Items.Add(new Separator());
            AddMenuItem(
                menu,
                "删除标题",
                async () => await _viewModel.DeleteHeadingAsync(module),
                danger: true);
        }

        button.Flyout = menu;
        menu.ShowAt(button);
    }

    private static string ToChineseLevel(int level) => level switch
    {
        2 => "二级",
        3 => "三级",
        4 => "四级",
        5 => "五级",
        _ => "六级"
    };

    private void OnDismissErrorClick(object? sender, RoutedEventArgs e) =>
        _viewModel.DismissError();

    private void OnHeadingKeyDown(object? sender, KeyEventArgs e)
    {
        if (_headingDrag?.IsDragging == true && e.Key == Key.Escape)
        {
            CancelHeadingDrag();
            e.Handled = true;
            return;
        }
        if (e.Key is not (Key.Enter or Key.Return)
            || e.Source is not TextBox
            {
                Classes: var classes,
                DataContext: DiaryModuleViewModel module
            } heading
            || !classes.Contains("heading")
            || heading.Parent is not Grid
            {
                Parent: StackPanel modulePanel
            })
        {
            return;
        }

        string editorTag;
        if (module.ShowRegularBody)
        {
            module.BeginBodyEdit();
            editorTag = "regular-body";
        }
        else if (module.IsQuickThoughts)
        {
            module.BeginQuickThought();
            editorTag = "inline-quick-thought";
        }
        else
        {
            return;
        }

        e.Handled = true;
        Dispatcher.UIThread.Post(() =>
        {
            var editor = modulePanel
                .GetVisualDescendants()
                .OfType<TextBox>()
                .FirstOrDefault(candidate =>
                    candidate.IsVisible
                    && Equals(candidate.Tag, editorTag));
            editor?.Focus();
            if (editor is not null)
            {
                editor.CaretIndex = editor.Text?.Length ?? 0;
            }
        }, DispatcherPriority.Input);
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
            module.EndBodyEditIfEmpty();
        }
    }

    private static void AddMenuItem(
        MenuFlyout menu,
        string header,
        Action action,
        bool danger = false,
        bool enabled = true)
    {
        var item = new MenuItem
        {
            Header = header,
            Command = new RelayCommand(action),
            IsEnabled = enabled
        };
        if (danger)
        {
            item.Foreground = new SolidColorBrush(Color.Parse("#B42318"));
        }
        menu.Items.Add(item);
    }

}
