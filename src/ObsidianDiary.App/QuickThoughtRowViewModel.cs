using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed class QuickThoughtRowViewModel : ObservableObject
{
    private readonly Action _changed;
    private string _time;
    private string _text;

    public QuickThoughtRowViewModel(
        QuickThoughtEntry entry,
        Action changed)
    {
        IsStructured = entry.IsStructured;
        _time = entry.Time;
        _text = entry.Text;
        _changed = changed;
    }

    public bool IsStructured { get; }
    public bool IsUnstructured => !IsStructured;

    public string Time
    {
        get => _time;
        set
        {
            if (SetProperty(ref _time, value))
            {
                _changed();
            }
        }
    }

    public string Text
    {
        get => _text;
        set
        {
            if (SetProperty(ref _text, value))
            {
                _changed();
            }
        }
    }

    public QuickThoughtEntry ToEntry() =>
        new(IsStructured ? Time.Trim() : string.Empty, Text, Text);
}
