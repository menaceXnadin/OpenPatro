using System.Threading.Tasks;
using OpenPatro.Infrastructure;

namespace OpenPatro.ViewModels;

public sealed class MainViewModel : BindableBase
{
    private readonly AppServices _services;
    private ShellSection _selectedSection = ShellSection.Calendar;

    public MainViewModel(AppServices services)
    {
        _services = services;
        Calendar = new CalendarViewModel(services);
        Search = new SearchViewModel(services);
        StockMarket = new StockMarketViewModel(services);
        Settings = new SettingsViewModel(services);
        Rashifal = new RashifalViewModel(services);
        ShubhaSait = new ShubhaSaitViewModel(services);
        DateConverter = new DateConverterViewModel(services);
        Bullion = new BullionViewModel(services);
        Forex = new ForexViewModel(services);
    }

    public CalendarViewModel Calendar { get; }

    public SearchViewModel Search { get; }

    public StockMarketViewModel StockMarket { get; private set; }

    public SettingsViewModel Settings { get; }

    public RashifalViewModel Rashifal { get; private set; }

    public ShubhaSaitViewModel ShubhaSait { get; private set; }

    public DateConverterViewModel DateConverter { get; private set; }

    public BullionViewModel Bullion { get; private set; }

    public ForexViewModel Forex { get; private set; }

    public ShellSection SelectedSection
    {
        get => _selectedSection;
        set
        {
            if (value == ShellSection.Search)
            {
                value = ShellSection.Calendar;
            }

            if (SetProperty(ref _selectedSection, value))
            {
                RaisePropertyChanged(nameof(IsCalendarVisible));
                RaisePropertyChanged(nameof(IsSearchVisible));
                RaisePropertyChanged(nameof(IsStockMarketVisible));
                RaisePropertyChanged(nameof(IsSettingsVisible));
                RaisePropertyChanged(nameof(IsRashifalVisible));
                RaisePropertyChanged(nameof(IsShubhaSaitVisible));
                RaisePropertyChanged(nameof(IsDateConverterVisible));
                RaisePropertyChanged(nameof(IsBullionVisible));
                RaisePropertyChanged(nameof(IsForexVisible));
            }
        }
    }

    public bool IsCalendarVisible => SelectedSection == ShellSection.Calendar;

    public bool IsSearchVisible => false;

    public bool IsStockMarketVisible => SelectedSection == ShellSection.StockMarket;

    public bool IsSettingsVisible => SelectedSection == ShellSection.Settings;

    public bool IsRashifalVisible => SelectedSection == ShellSection.Rashifal;

    public bool IsShubhaSaitVisible => SelectedSection == ShellSection.ShubhaSait;

    public bool IsDateConverterVisible => SelectedSection == ShellSection.DateConverter;

    public bool IsBullionVisible => SelectedSection == ShellSection.Bullion;

    public bool IsForexVisible => SelectedSection == ShellSection.Forex;

    public async Task InitializeAsync()
    {
        SelectedSection = ShellSection.Calendar;
        await Calendar.InitializeAsync();
        await Settings.InitializeAsync();
    }

    /// <summary>
    /// Drops everything the online sections have loaded by replacing their view models.
    /// Only call this when no window is bound to them (the main window was closed).
    /// Replacing, rather than clearing, also discards requests still in flight.
    /// </summary>
    public void ReleaseSectionData()
    {
        StockMarket = new StockMarketViewModel(_services);
        Rashifal = new RashifalViewModel(_services);
        ShubhaSait = new ShubhaSaitViewModel(_services);
        DateConverter = new DateConverterViewModel(_services);
        Bullion = new BullionViewModel(_services);
        Forex = new ForexViewModel(_services);
    }

    /// <summary>
    /// Loads the online sections ahead of use. Only worthwhile while the main window
    /// is open; in the tray this data would just sit in memory.
    /// </summary>
    public void PrefetchSections()
    {
        // Fire-and-forget: pre-fetch the online sections in the background.
        // These run on the UI thread (the HTTP calls are async/non-blocking),
        // so ObservableCollection mutations are safe for WinUI data bindings.
        _ = SafeInitializeAsync(Rashifal);
        _ = SafeInitializeAsync(ShubhaSait);
        _ = SafeInitializeAsync(StockMarket);
        _ = SafeInitializeAsync(Bullion);
        _ = SafeInitializeAsync(Forex);
    }

    public async Task SelectCalendarDateAsync(int year, int month, int day)
    {
        SelectedSection = ShellSection.Calendar;
        await Calendar.SelectCalendarDateAsync(year, month, day);
    }

    private static async Task SafeInitializeAsync(RashifalViewModel vm)
    {
        try { await vm.InitializeAsync(); } catch { /* Network failure during pre-fetch is OK */ }
    }

    private static async Task SafeInitializeAsync(ShubhaSaitViewModel vm)
    {
        try { await vm.InitializeAsync(); } catch { /* Network failure during pre-fetch is OK */ }
    }

    private static async Task SafeInitializeAsync(StockMarketViewModel vm)
    {
        try { await vm.InitializeAsync(); } catch { /* Network failure during pre-fetch is OK */ }
    }

    private static async Task SafeInitializeAsync(BullionViewModel vm)
    {
        try { await vm.InitializeAsync(); } catch { /* Network failure during pre-fetch is OK */ }
    }

    private static async Task SafeInitializeAsync(ForexViewModel vm)
    {
        try { await vm.InitializeAsync(); } catch { /* Network failure during pre-fetch is OK */ }
    }
}