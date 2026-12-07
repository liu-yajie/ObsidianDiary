using Avalonia;
using Avalonia.Controls;

namespace ObsidianDiary.App;

internal sealed class TrayIconService : IDisposable
{
    private readonly TrayIcons _icons;
    private readonly TrayIcon _trayIcon;

    public TrayIconService(Action open, Action quickCapture, Action exit)
    {
        var application = Application.Current
            ?? throw new InvalidOperationException("应用尚未初始化。");
        _icons = TrayIcon.GetIcons(application) ?? new TrayIcons();
        TrayIcon.SetIcons(application, _icons);

        var menu = new NativeMenu();
        var openItem = new NativeMenuItem("打开今天");
        openItem.Click += (_, _) => open();
        var captureItem = new NativeMenuItem("快速碎碎念");
        captureItem.Click += (_, _) => quickCapture();
        var exitItem = new NativeMenuItem("退出");
        exitItem.Click += (_, _) => exit();
        menu.Items.Add(openItem);
        menu.Items.Add(captureItem);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(exitItem);

        _trayIcon = new TrayIcon
        {
            Icon = ApplicationIconFactory.Create(),
            ToolTipText = "Obsidian 日记",
            Menu = menu,
            IsVisible = true
        };
        _trayIcon.Clicked += (_, _) => open();
        _icons.Add(_trayIcon);
    }

    public void Dispose()
    {
        _icons.Remove(_trayIcon);
        _trayIcon.Dispose();
    }
}
