using System.Collections.ObjectModel;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ObsidianDiary.App;

internal sealed record CalendarDayViewModel(
    DateOnly Date,
    int DayNumber,
    bool IsOutsideMonth,
    bool IsSelected,
    bool IsToday,
    bool IsFuture,
    bool HasEntry)
{
    public string AccessibleName =>
        $"{Date:yyyy年M月d日}{(IsToday ? "，今天" : string.Empty)}{(HasEntry ? "，有日记" : string.Empty)}";
}

internal sealed partial class DiaryCalendar : UserControl
{
    private DateOnly _selectedDate;
    private DateOnly _displayMonth;
    private Func<DateOnly, bool> _hasEntry = _ => false;

    public DiaryCalendar()
    {
        InitializeComponent();
    }

    public ObservableCollection<CalendarDayViewModel> Days { get; } = [];
    public event Action<DateOnly>? DateSelected;

    public void Initialize(DateOnly selectedDate, Func<DateOnly, bool> hasEntry)
    {
        _selectedDate = selectedDate;
        _hasEntry = hasEntry;
        ShowMonth(new DateOnly(selectedDate.Year, selectedDate.Month, 1));
    }

    private void ShowMonth(DateOnly month)
    {
        _displayMonth = month;
        MonthLabel.Text = $"{month.Year}年{month.Month}月";
        NextMonthButton.IsEnabled = month < new DateOnly(DateTime.Today.Year, DateTime.Today.Month, 1);

        var firstOffset = ((int)month.DayOfWeek + 6) % 7;
        var start = month.AddDays(-firstOffset);
        var today = DateOnly.FromDateTime(DateTime.Today);
        Days.Clear();
        for (var index = 0; index < 42; index++)
        {
            var date = start.AddDays(index);
            Days.Add(new CalendarDayViewModel(
                date,
                date.Day,
                date.Month != month.Month,
                date == _selectedDate,
                date == today,
                date > today,
                _hasEntry(date)));
        }
        DayItems.ItemsSource = Days;
    }

    private void OnPreviousMonth(object? sender, RoutedEventArgs e) =>
        ShowMonth(_displayMonth.AddMonths(-1));

    private void OnNextMonth(object? sender, RoutedEventArgs e)
    {
        if (NextMonthButton.IsEnabled)
        {
            ShowMonth(_displayMonth.AddMonths(1));
        }
    }

    private void OnDayClick(object? sender, RoutedEventArgs e)
    {
        if (sender is not Button { Tag: DateOnly date })
        {
            return;
        }
        if (date > DateOnly.FromDateTime(DateTime.Today))
        {
            return;
        }
        _selectedDate = date;
        DateSelected?.Invoke(date);
        ShowMonth(new DateOnly(date.Year, date.Month, 1));
    }
}
