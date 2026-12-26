using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Input;
using OpenPatro.Infrastructure;
using OpenPatro.Models;

namespace OpenPatro.ViewModels;

/// <summary>
/// ViewModel for the Shubha Sait (auspicious dates) feature.
/// Fetches encrypted data from the NepaliPatro API, decrypts it, and exposes
/// year → category → month → auspicious days navigation.
/// </summary>
public sealed class ShubhaSaitViewModel : BindableBase
{
    private readonly AppServices _services;

    // Parsed data: Year → CategoryFullKey → Month → list of day strings
    private Dictionary<string, Dictionary<string, Dictionary<string, List<string>>>>? _cachedData;

    // Calendar details (weekday, AD date) for the years in _cachedData.
    private Dictionary<(int Year, int Month, int Day), CalendarDayRecord> _calendarDays = new();
    private CalendarDayRecord? _today;

    private string? _selectedYear;
    private string? _selectedCategoryKey;
    private string? _selectedMonth;
    private bool _isBusy;
    private string _errorMessage = string.Empty;
    private string _nextDateText = string.Empty;

    public ShubhaSaitViewModel(AppServices services)
    {
        _services = services;
        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !IsBusy);
    }

    /// <summary>BS month numbers to Nepali month names.</summary>
    public static ReadOnlyDictionary<string, string> BsMonthNames { get; } = new(new Dictionary<string, string>
    {
        ["01"] = "बैशाख",
        ["02"] = "जेठ",
        ["03"] = "असार",
        ["04"] = "श्रावण",
        ["05"] = "भदौ",
        ["06"] = "असोज",
        ["07"] = "कार्तिक",
        ["08"] = "मंसिर",
        ["09"] = "पौष",
        ["10"] = "माघ",
        ["11"] = "फाल्गुण",
        ["12"] = "चैत"
    });

    public ICommand RefreshCommand { get; }

    /// <summary>Available BS year strings from the data.</summary>
    public BulkObservableCollection<string> AvailableYears { get; } = new();

    /// <summary>Available category display info for the selected year.</summary>
    public BulkObservableCollection<SaitCategoryInfo> AvailableCategories { get; } = new();

    /// <summary>Available months for the selected year + category.</summary>
    public BulkObservableCollection<SaitMonthInfo> AvailableMonths { get; } = new();

    /// <summary>Auspicious day numbers for the current selection.</summary>
    public BulkObservableCollection<string> AuspiciousDays { get; } = new();

    /// <summary>Month-wise auspicious day groups for the current year + category.</summary>
    public BulkObservableCollection<SaitMonthDaysInfo> MonthWiseAuspiciousDays { get; } = new();

    public string? SelectedYear
    {
        get => _selectedYear;
        set
        {
            if (SetProperty(ref _selectedYear, value))
            {
                PopulateCategories();
            }
        }
    }

    public string? SelectedCategoryKey
    {
        get => _selectedCategoryKey;
        set
        {
            if (SetProperty(ref _selectedCategoryKey, value))
            {
                PopulateMonths();
            }
        }
    }

    public string? SelectedMonth
    {
        get => _selectedMonth;
        set
        {
            if (SetProperty(ref _selectedMonth, value))
            {
                PopulateDays();
            }
        }
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetProperty(ref _isBusy, value))
            {
                ((AsyncRelayCommand)RefreshCommand).NotifyCanExecuteChanged();
            }
        }
    }

    public string ErrorMessage
    {
        get => _errorMessage;
        private set => SetProperty(ref _errorMessage, value);
    }

    /// <summary>The first auspicious day from today on in the selected category, or empty.</summary>
    public string NextDateText
    {
        get => _nextDateText;
        private set => SetProperty(ref _nextDateText, value);
    }

    /// <summary>
    /// Called on every page visit; only the first one goes to the network. Fetches, decrypts, parses, and caches the data.
    /// </summary>
    public async Task InitializeAsync()
    {
        if (_cachedData is not null)
        {
            // Keep the user's year and category; "today" may have moved on since.
            await LoadCalendarDetailsAsync(_cachedData.Keys);
            PopulateMonths();
            return;
        }

        await FetchAndCacheAsync();
    }

    /// <summary>
    /// Force-refresh: clears session cache and re-fetches.
    /// </summary>
    public async Task RefreshAsync()
    {
        _cachedData = null;
        await FetchAndCacheAsync();
    }

    private async Task FetchAndCacheAsync()
    {
        IsBusy = true;
        ErrorMessage = string.Empty;

        try
        {
            using var cts = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(20));
            var json = await _services.NepaliPatroApi.FetchShubhaSaitRawJsonAsync(cts.Token);
            var data = await Task.Run(() => ParseShubhaSaitJson(json), cts.Token);
            await LoadCalendarDetailsAsync(data.Keys);
            _cachedData = data;
            PopulateYears();
        }
        catch (OperationCanceledException)
        {
            ErrorMessage = "Shubha Sait request timed out. Please try again.";
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to load Shubha Sait: {ex.Message}";
            Debug.WriteLine($"ShubhaSaitViewModel fetch error: {ex}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>
    /// Reads weekdays and AD dates from the local calendar. They are extras: on failure
    /// the page still shows the plain day numbers.
    /// </summary>
    private async Task LoadCalendarDetailsAsync(IEnumerable<string> years)
    {
        try
        {
            _today = await _services.CalendarRepository.GetTodayAsync();
            foreach (var yearText in years.ToList())
            {
                if (!int.TryParse(yearText, out var year) || _calendarDays.ContainsKey((year, 1, 1)))
                {
                    continue;
                }

                for (var month = 1; month <= 12; month++)
                {
                    foreach (var day in await _services.CalendarRepository.GetMonthDaysAsync(year, month))
                    {
                        _calendarDays[(day.BsYear, day.BsMonth, day.BsDay)] = day;
                    }
                }
            }
        }
        catch (Exception ex)
        {
            App.Log($"ShubhaSait: calendar details FAILED: {ex}");
        }
    }

    /// <summary>
    /// Parses the decrypted JSON into a structured dictionary.
    /// Structure: Year → CategoryFullKey → Month → List of day strings (the keys of the innermost objects).
    /// </summary>
    private static Dictionary<string, Dictionary<string, Dictionary<string, List<string>>>> ParseShubhaSaitJson(string json)
    {
        var result = new Dictionary<string, Dictionary<string, Dictionary<string, List<string>>>>();

        using var doc = JsonDocument.Parse(json);
        foreach (var yearProp in doc.RootElement.EnumerateObject())
        {
            var yearKey = yearProp.Name;
            var categories = new Dictionary<string, Dictionary<string, List<string>>>();

            foreach (var categoryProp in yearProp.Value.EnumerateObject())
            {
                var categoryKey = categoryProp.Name;
                var months = new Dictionary<string, List<string>>();

                foreach (var monthProp in categoryProp.Value.EnumerateObject())
                {
                    var monthKey = monthProp.Name;
                    var days = new List<string>();

                    foreach (var dayProp in monthProp.Value.EnumerateObject())
                    {
                        days.Add(dayProp.Name);
                    }

                    days.Sort(static (a, b) => ParseSortableInt(a).CompareTo(ParseSortableInt(b)));
                    months[monthKey] = days;
                }

                categories[categoryKey] = months;
            }

            result[yearKey] = categories;
        }

        return result;
    }

    private void PopulateYears()
    {
        // Reset backing fields so SetProperty always detects a change
        // and triggers the downstream cascade (PopulateCategories etc.).
        // Without this, a prior background-thread run can leave stale
        // values that cause SetProperty to return false.
        _selectedYear = null;
        _selectedCategoryKey = null;
        _selectedMonth = null;

        if (_cachedData is null)
        {
            AvailableYears.ReplaceAll(Array.Empty<string>());
            AvailableCategories.ReplaceAll(Array.Empty<SaitCategoryInfo>());
            AvailableMonths.ReplaceAll(Array.Empty<SaitMonthInfo>());
            AuspiciousDays.ReplaceAll(Array.Empty<string>());
            MonthWiseAuspiciousDays.ReplaceAll(Array.Empty<SaitMonthDaysInfo>());
            return;
        }

        AvailableYears.ReplaceAll(_cachedData.Keys.OrderByDescending(y => y));
        AvailableCategories.ReplaceAll(Array.Empty<SaitCategoryInfo>());
        AvailableMonths.ReplaceAll(Array.Empty<SaitMonthInfo>());
        AuspiciousDays.ReplaceAll(Array.Empty<string>());
        MonthWiseAuspiciousDays.ReplaceAll(Array.Empty<SaitMonthDaysInfo>());

        // Start on the current year; the data can already include the next one.
        var currentYear = _today?.BsYear.ToString(CultureInfo.InvariantCulture);
        SelectedYear = AvailableYears.FirstOrDefault(y => y == currentYear) ?? AvailableYears.FirstOrDefault();
    }

    private void PopulateCategories()
    {
        _selectedCategoryKey = null;
        _selectedMonth = null;

        if (_cachedData is null || SelectedYear is null || !_cachedData.ContainsKey(SelectedYear))
        {
            AvailableCategories.ReplaceAll(Array.Empty<SaitCategoryInfo>());
            AvailableMonths.ReplaceAll(Array.Empty<SaitMonthInfo>());
            AuspiciousDays.ReplaceAll(Array.Empty<string>());
            MonthWiseAuspiciousDays.ReplaceAll(Array.Empty<SaitMonthDaysInfo>());
            return;
        }

        var yearData = _cachedData[SelectedYear];
        AvailableCategories.ReplaceAll(yearData.Keys.Select(key => new SaitCategoryInfo(key)));
        AvailableMonths.ReplaceAll(Array.Empty<SaitMonthInfo>());
        AuspiciousDays.ReplaceAll(Array.Empty<string>());
        MonthWiseAuspiciousDays.ReplaceAll(Array.Empty<SaitMonthDaysInfo>());

        // Auto-select the first category
        SelectedCategoryKey = AvailableCategories.FirstOrDefault()?.FullKey;
    }

    private void PopulateMonths()
    {
        _selectedMonth = null;
        NextDateText = BuildNextDateText();

        if (_cachedData is null || SelectedYear is null || SelectedCategoryKey is null)
        {
            AvailableMonths.ReplaceAll(Array.Empty<SaitMonthInfo>());
            AuspiciousDays.ReplaceAll(Array.Empty<string>());
            MonthWiseAuspiciousDays.ReplaceAll(Array.Empty<SaitMonthDaysInfo>());
            return;
        }

        if (!_cachedData.TryGetValue(SelectedYear, out var yearData) ||
            !yearData.TryGetValue(SelectedCategoryKey, out var monthData))
        {
            AvailableMonths.ReplaceAll(Array.Empty<SaitMonthInfo>());
            AuspiciousDays.ReplaceAll(Array.Empty<string>());
            MonthWiseAuspiciousDays.ReplaceAll(Array.Empty<SaitMonthDaysInfo>());
            return;
        }

        var months = new List<SaitMonthInfo>();
        var monthWise = new List<SaitMonthDaysInfo>();
        foreach (var monthKey in monthData.Keys.OrderBy(static m => ParseSortableInt(m)))
        {
            var displayName = BsMonthNames.TryGetValue(NormalizeMonthKey(monthKey), out var name) ? name : $"Month {monthKey}";
            months.Add(new SaitMonthInfo(monthKey, displayName));
            if (monthData.TryGetValue(monthKey, out var days))
            {
                monthWise.Add(CreateMonthCard(monthKey, displayName, days));
            }
        }

        AvailableMonths.ReplaceAll(months);
        AuspiciousDays.ReplaceAll(Array.Empty<string>());
        MonthWiseAuspiciousDays.ReplaceAll(monthWise);

        // Keep first-month behavior for API/helper compatibility.
        SelectedMonth = AvailableMonths.FirstOrDefault()?.MonthKey;
    }

    private SaitMonthDaysInfo CreateMonthCard(string monthKey, string displayName, IEnumerable<string> days)
    {
        var year = ParseSortableInt(SelectedYear ?? string.Empty);
        var month = ParseSortableInt(monthKey);
        var isCurrent = _today is not null && _today.BsYear == year && _today.BsMonth == month;

        return new SaitMonthDaysInfo(monthKey, displayName, isCurrent, days.Select(dayText =>
        {
            var day = ParseSortableInt(dayText);
            _calendarDays.TryGetValue((year, month, day), out var record);
            var order = _today is null ? 1 : (year, month, day).CompareTo((_today.BsYear, _today.BsMonth, _today.BsDay));
            return new SaitDayInfo(dayText, record, isPast: order < 0, isToday: order == 0);
        }));
    }

    private string BuildNextDateText()
    {
        if (_cachedData is null || SelectedCategoryKey is null || _today is null)
        {
            return string.Empty;
        }

        var today = (_today.BsYear, _today.BsMonth, _today.BsDay);
        (int Year, int Month, int Day)? next = null;
        foreach (var (yearText, categories) in _cachedData)
        {
            if (!categories.TryGetValue(SelectedCategoryKey, out var months))
            {
                continue;
            }

            foreach (var (monthText, days) in months)
            {
                foreach (var dayText in days)
                {
                    var date = (ParseSortableInt(yearText), ParseSortableInt(monthText), ParseSortableInt(dayText));
                    if (date.CompareTo(today) >= 0 && (next is null || date.CompareTo(next.Value) < 0))
                    {
                        next = date;
                    }
                }
            }
        }

        if (next is null || !_calendarDays.TryGetValue(next.Value, out var record))
        {
            return string.Empty;
        }

        return $"{record.BsFullDate}  ·  {FormatAdDate(record)}  ·  {DescribeDaysUntil(record, _today)}";
    }

    private static string DescribeDaysUntil(CalendarDayRecord date, CalendarDayRecord today)
    {
        if (!TryParseAdDate(date, out var target) || !TryParseAdDate(today, out var from))
        {
            return string.Empty;
        }

        return (target.DayNumber - from.DayNumber) switch
        {
            0 => "today",
            1 => "tomorrow",
            var count => $"in {count} days"
        };
    }

    internal static string FormatAdDate(CalendarDayRecord record) =>
        TryParseAdDate(record, out var date)
            ? date.ToString("ddd, d MMM yyyy", CultureInfo.InvariantCulture)
            : record.AdDateText;

    private static bool TryParseAdDate(CalendarDayRecord record, out DateOnly date) =>
        DateOnly.TryParseExact(record.AdDateIso, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out date);

    private void PopulateDays()
    {
        if (_cachedData is null || SelectedYear is null || SelectedCategoryKey is null || SelectedMonth is null)
        {
            AuspiciousDays.ReplaceAll(Array.Empty<string>());
            return;
        }

        if (!_cachedData.TryGetValue(SelectedYear, out var yearData) ||
            !yearData.TryGetValue(SelectedCategoryKey, out var monthData) ||
            !monthData.TryGetValue(SelectedMonth, out var days))
        {
            AuspiciousDays.ReplaceAll(Array.Empty<string>());
            return;
        }

        AuspiciousDays.ReplaceAll(days);
    }

    private static string NormalizeMonthKey(string monthKey)
    {
        return int.TryParse(monthKey, out var month) && month is >= 1 and <= 12
            ? month.ToString("00", System.Globalization.CultureInfo.InvariantCulture)
            : monthKey;
    }

    private static int ParseSortableInt(string value)
    {
        return int.TryParse(value, out var parsed) ? parsed : int.MaxValue;
    }
}

/// <summary>
/// Represents a Shubha Sait category for UI binding.
/// The full key is like "Hom~होम गर्ने साइत" — the part after ~ is the Nepali display name.
/// </summary>
public sealed class SaitCategoryInfo
{
    public SaitCategoryInfo(string fullKey)
    {
        FullKey = fullKey;
        var parts = fullKey.Split('~', 2);
        NepaliName = parts.Length > 1 ? parts[1] : fullKey;
        EnglishSlug = parts.Length > 1 ? parts[0] : fullKey;
    }

    public string FullKey { get; }
    public string NepaliName { get; }
    public string EnglishSlug { get; }
}

/// <summary>
/// Represents a BS month for the Shubha Sait month picker.
/// </summary>
public sealed class SaitMonthInfo
{
    public SaitMonthInfo(string monthKey, string displayName)
    {
        MonthKey = monthKey;
        DisplayName = displayName;
    }

    public string MonthKey { get; }
    public string DisplayName { get; }
}

/// <summary>One month card: its name and auspicious days.</summary>
public sealed class SaitMonthDaysInfo
{
    public SaitMonthDaysInfo(string monthKey, string displayName, bool isCurrentMonth, IEnumerable<SaitDayInfo> days)
    {
        MonthKey = monthKey;
        DisplayName = displayName;
        IsCurrentMonth = isCurrentMonth;
        Days = days.ToList();
    }

    public string MonthKey { get; }
    public string DisplayName { get; }
    public bool IsCurrentMonth { get; }
    public IReadOnlyList<SaitDayInfo> Days { get; }
    public string CountText => Days.Count == 1 ? "1 day" : $"{Days.Count} days";
}

/// <summary>One auspicious day inside a month card.</summary>
public sealed class SaitDayInfo
{
    private const string WeekdaySuffix = "वार";

    public SaitDayInfo(string dayText, CalendarDayRecord? record, bool isPast, bool isToday)
    {
        DayText = record?.BsDayText ?? dayText.TrimStart('0');
        WeekdayText = record is null ? string.Empty : ShortenWeekday(record.NepaliWeekday);
        ToolTipText = record is null ? DayText : $"{record.BsFullDate}\n{ShubhaSaitViewModel.FormatAdDate(record)}";
        IsPast = isPast;
        IsToday = isToday;
    }

    public string DayText { get; }
    public string WeekdayText { get; }
    public string ToolTipText { get; }
    public bool IsPast { get; }
    public bool IsToday { get; }

    /// <summary>Past days stay readable but recede, so upcoming ones stand out.</summary>
    public double ChipOpacity => IsPast ? 0.4 : 1;

    private static string ShortenWeekday(string weekday) =>
        weekday.EndsWith(WeekdaySuffix, StringComparison.Ordinal) ? weekday[..^WeekdaySuffix.Length] : weekday;
}
