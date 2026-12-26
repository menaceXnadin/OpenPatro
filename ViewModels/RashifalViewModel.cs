using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Input;
using OpenPatro.Infrastructure;
using OpenPatro.Models;
using OpenPatro.Services;

namespace OpenPatro.ViewModels;

/// <summary>
/// ViewModel for the Rashifal (horoscope) feature.
/// Fetches from the NepaliPatro API, caches for the session, supports refresh.
/// </summary>
public sealed class RashifalViewModel : BindableBase
{
    private const string SignSettingKey = "RashifalSign";

    private readonly AppServices _services;
    private RashifalResponse? _cachedResponse;
    private bool _savedSignLoaded;

    private string _selectedType = "D";
    private ZodiacInfo _selectedSign = ZodiacSigns[0];
    private string _periodText = string.Empty;
    private string _mainText = string.Empty;
    private string _authorText = string.Empty;
    private bool _isBusy;
    private string _errorMessage = string.Empty;

    public RashifalViewModel(AppServices services)
    {
        _services = services;
        RefreshCommand = new AsyncRelayCommand(RefreshAsync, () => !IsBusy);
    }

    /// <summary>
    /// The 12 signs in order. The letters are the traditional first syllables of a name
    /// for each sign, which is how most people in Nepal find theirs.
    /// </summary>
    public static ReadOnlyCollection<ZodiacInfo> ZodiacSigns { get; } = new(new List<ZodiacInfo>
    {
        new("aries",       "मेष",     "Aries",       "\u2648", "चु, चे, चो, ला, लि, लु, ले, लो, अ"),
        new("taurus",      "वृष",     "Taurus",      "\u2649", "इ, उ, ए, ओ, वा, वि, वु, वे, वो"),
        new("gemini",      "मिथुन",   "Gemini",      "\u264A", "का, कि, कु, घ, ङ, छ, के, को, हा"),
        new("cancer",      "कर्कट",   "Cancer",      "\u264B", "हि, हु, हे, हो, डा, डि, डु, डे, डो"),
        new("leo",         "सिंह",    "Leo",         "\u264C", "मा, मि, मु, मे, मो, टा, टि, टु, टे"),
        new("virgo",       "कन्या",   "Virgo",       "\u264D", "टो, पा, पि, पु, ष, ण, ठ, पे, पो"),
        new("libra",       "तुला",    "Libra",       "\u264E", "रा, रि, रु, रे, रो, ता, ति, तु, ते"),
        new("scorpio",     "वृश्चिक", "Scorpio",     "\u264F", "तो, ना, नि, नु, ने, नो, या, यि, यु"),
        new("sagittarius", "धनु",     "Sagittarius", "\u2650", "ये, यो, भा, भि, भु, धा, फा, ढा, भे"),
        new("capricorn",   "मकर",     "Capricorn",   "\u2651", "भो, जा, जि, खि, खु, खे, खो, गा, गि"),
        new("aquarius",    "कुम्भ",   "Aquarius",    "\u2652", "गु, गे, गो, सा, सि, सु, से, सो, दा"),
        new("pisces",      "मीन",     "Pisces",      "\u2653", "दि, दु, थ, झ, ञ, दे, दो, चा, चि")
    });

    public ICommand RefreshCommand { get; }

    public ReadOnlyCollection<ZodiacInfo> AvailableZodiacSigns => ZodiacSigns;

    /// <summary>D, W, M or Y.</summary>
    public string SelectedType
    {
        get => _selectedType;
        set
        {
            if (SetProperty(ref _selectedType, value))
            {
                UpdateReading();
            }
        }
    }

    public ZodiacInfo SelectedSign
    {
        get => _selectedSign;
        private set
        {
            if (SetProperty(ref _selectedSign, value))
            {
                RaisePropertyChanged(nameof(SelectedSignIndex));
                UpdateReading();
            }
        }
    }

    /// <summary>The user's pick; remembered for next time.</summary>
    public int SelectedSignIndex
    {
        get => ZodiacSigns.IndexOf(_selectedSign);
        set
        {
            // The list reports -1 while it is being (re)populated.
            if (value < 0 || value >= ZodiacSigns.Count || value == SelectedSignIndex)
            {
                return;
            }

            _savedSignLoaded = true; // a pick made while loading wins over the saved one
            SelectedSign = ZodiacSigns[value];
            _ = SaveSignAsync(SelectedSign.Key);
        }
    }

    /// <summary>The date, week, month or year the reading is for.</summary>
    public string PeriodText
    {
        get => _periodText;
        private set => SetProperty(ref _periodText, value);
    }

    public string MainText
    {
        get => _mainText;
        private set => SetProperty(ref _mainText, value);
    }

    public string AuthorText
    {
        get => _authorText;
        private set => SetProperty(ref _authorText, value);
    }

    public BulkObservableCollection<RashifalDetail> Details { get; } = new();

    public BulkObservableCollection<RashifalTopicViewModel> Topics { get; } = new();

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

    /// <summary>
    /// Called once on page load. Fetches and caches data, then updates display.
    /// </summary>
    public async Task InitializeAsync()
    {
        await LoadSavedSignAsync();
        if (_cachedResponse is not null)
        {
            return;
        }

        await FetchAndCacheAsync();
    }

    /// <summary>
    /// Force-refresh: clears session cache and re-fetches from the network.
    /// </summary>
    private async Task RefreshAsync()
    {
        _cachedResponse = null;
        await FetchAndCacheAsync();
    }

    private async Task FetchAndCacheAsync()
    {
        IsBusy = true;
        ErrorMessage = string.Empty;

        try
        {
            _cachedResponse = await _services.NepaliPatroApi.FetchRashifalAsync();
            UpdateReading();
        }
        catch (Exception ex)
        {
            ErrorMessage = $"Failed to load Rashifal: {ex.Message}";
            Debug.WriteLine($"RashifalViewModel fetch error: {ex}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void UpdateReading()
    {
        if (_cachedResponse is null)
        {
            return;
        }

        var entry = _cachedResponse.Np.FirstOrDefault(e => e.Type == SelectedType);
        var (period, details) = RashifalTextParser.ParseTitle(entry?.Title ?? string.Empty);
        var (mainText, topics) = RashifalTextParser.ParsePrediction(entry?.GetPrediction(SelectedSign.Key) ?? string.Empty);

        PeriodText = period;
        Details.ReplaceAll(details);
        MainText = mainText.Length == 0 && topics.Count == 0 ? "No reading is available for this period." : mainText;
        Topics.ReplaceAll(topics.Select(static topic => new RashifalTopicViewModel(topic)));
        AuthorText = entry?.Author ?? string.Empty;
    }

    private async Task LoadSavedSignAsync()
    {
        if (_savedSignLoaded)
        {
            return;
        }

        try
        {
            var key = await _services.UserRepository.GetSettingAsync(SignSettingKey);
            if (!_savedSignLoaded && ZodiacSigns.FirstOrDefault(sign => sign.Key == key) is { } saved)
            {
                SelectedSign = saved;
            }
        }
        catch (Exception ex)
        {
            App.Log($"Rashifal: loading the saved sign FAILED: {ex}");
        }

        _savedSignLoaded = true;
    }

    private async Task SaveSignAsync(string key)
    {
        try
        {
            await _services.UserRepository.SetSettingAsync(SignSettingKey, key);
        }
        catch (Exception ex)
        {
            App.Log($"Rashifal: saving the sign FAILED: {ex}");
        }
    }
}

/// <summary>A topic card with its icon.</summary>
public sealed class RashifalTopicViewModel
{
    private const string DefaultGlyph = "\uE946"; // Info

    private static readonly Dictionary<string, string> Glyphs = new()
    {
        ["स्वास्थ्य"] = "\uE95E", // Health
        ["पेसा"] = "\uE821",     // Work
        ["अर्थ"] = "\uE8C7",     // PaymentCard
        ["शिक्षा"] = "\uE7BE",    // Education
        ["परिवार"] = "\uE716",   // People
        ["उपलब्धि"] = "\uE734",   // FavoriteStar
        ["सावधानी"] = "\uE7BA"   // Warning
    };

    public RashifalTopicViewModel(RashifalTopic topic)
    {
        Heading = topic.Heading;
        Text = topic.Text;
        Glyph = Glyphs.GetValueOrDefault(topic.Heading, DefaultGlyph);
    }

    public string Heading { get; }
    public string Text { get; }
    public string Glyph { get; }
}

/// <summary>
/// Represents a zodiac sign for UI binding.
/// </summary>
public sealed class ZodiacInfo
{
    public ZodiacInfo(string key, string nepaliName, string englishName, string glyph, string nameLetters)
    {
        Key = key;
        NepaliName = nepaliName;
        EnglishName = englishName;
        Glyph = glyph;
        NameLetters = nameLetters;
    }

    public string Key { get; }
    public string NepaliName { get; }
    public string EnglishName { get; }
    public string Glyph { get; }
    public string NameLetters { get; }

    // Read by screen readers for the tile.
    public override string ToString() => $"{NepaliName} ({EnglishName})";
}
