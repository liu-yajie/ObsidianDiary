using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed class AppServices
{
    private AppSettings _settings;

    public AppServices(SettingsStore store)
    {
        Store = store;
        _settings = store.Load().Clone().Normalize();
        Diary = new DiaryFileService(() => _settings);
    }

    public SettingsStore Store { get; }
    public AppSettings Settings => _settings;
    public DiaryFileService Diary { get; }
    public event EventHandler<AppSettings>? SettingsChanged;

    public void SaveSettings(AppSettings settings)
    {
        var next = settings.Clone().Normalize();
        Store.Save(next);
        _settings = next;
        SettingsChanged?.Invoke(this, next);
    }

    public void SaveWindowPinned(bool pinned)
    {
        var next = _settings.Clone();
        next.PinWindowOnTop = pinned;
        Store.Save(next);
        _settings = next;
    }
}
