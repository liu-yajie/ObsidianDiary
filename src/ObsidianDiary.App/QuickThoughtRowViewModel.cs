using System.Windows.Input;
using ObsidianDiary.Core;

namespace ObsidianDiary.App;

internal sealed class QuickThoughtRowViewModel : ObservableObject
{
    private readonly Action _changed;
    private string _time;
    private string _text;

    public QuickThoughtRowViewModel(
        QuickThoughtEntry entry,
        Action changed,
        Action<QuickThoughtRowViewModel> remove)
    {
        IsStructured = entry.IsStructured;
        _time = entry.Time;
        _text = entry.Text;
        _changed = changed;
        RemoveCommand = new RelayCommand(() => remove(this));
    }

    public bool IsStructured { get; }
    public bool IsUnstructured => !IsStructured;
    public ICommand RemoveCommand { get; }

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
