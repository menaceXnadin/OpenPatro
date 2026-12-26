using OpenPatro.Services;
using OpenPatro.ViewModels;
using Xunit;

namespace OpenPatro.Tests;

public sealed class RashifalTextParserTests
{
    [Fact]
    public void Daily_title_splits_into_date_and_labelled_details()
    {
        var (period, details) = RashifalTextParser.ParseTitle(
            "२०८३ पुस ११ गते (२६ डिसेम्बर २०२६) शनिवार\nतिथि– पाैष कृष्ण पक्ष तृतीया।\nनक्षत्र– तिष्य।");

        Assert.Equal("२०८३ पुस ११ गते (२६ डिसेम्बर २०२६) शनिवार", period);
        Assert.Equal(
            new[] { new RashifalDetail("तिथि", "पौष कृष्ण पक्ष तृतीया"), new RashifalDetail("नक्षत्र", "तिष्य") },
            details);
    }

    [Theory]
    [InlineData("साप्ताहिक राशिफल\nपुस ५–११, २०८३", "पुस ५–११, २०८३")] // a date range is not a label
    [InlineData("२०८३ सालको वार्षिक राशिफल", "२०८३ सालको वार्षिक राशिफल")] // the only line is kept
    public void Period_drops_only_a_repeated_type_name(string title, string expected)
    {
        var (period, details) = RashifalTextParser.ParseTitle(title);

        Assert.Equal(expected, period);
        Assert.Empty(details);
    }

    [Fact]
    public void Monthly_text_becomes_a_summary_and_topics()
    {
        var (main, topics) = RashifalTextParser.ParsePrediction(
            "समग्रः \nसामान्य फलदायी।\n\nस्वास्थ्यः \nआराम गर्नुहोला।\n\nपेसाः \nचुनौती आउनेछन्। \n");

        Assert.Equal("सामान्य फलदायी।", main);
        Assert.Equal(
            new[] { new RashifalTopic("स्वास्थ्य", "आराम गर्नुहोला।"), new RashifalTopic("पेसा", "चुनौती आउनेछन्।") },
            topics);
    }

    [Fact]
    public void Text_without_headings_is_kept_whole()
    {
        var (main, topics) = RashifalTextParser.ParsePrediction("पहिलो अनुच्छेद।\u00a0\nदोस्रो लाइन।\n\nअर्को अनुच्छेद।");

        Assert.Equal("पहिलो अनुच्छेद।\nदोस्रो लाइन।\n\nअर्को अनुच्छेद।", main);
        Assert.Empty(topics);
    }

    [Fact]
    public void Vowels_typed_as_two_signs_are_joined()
    {
        var (main, _) = RashifalTextParser.ParsePrediction("\u0915\u093E\u0947 \u092A\u093E\u0948\u0937");

        Assert.Equal("\u0915\u094B \u092A\u094C\u0937", main);
    }

    [Fact]
    public void Every_sign_matches_a_prediction_key()
    {
        Assert.Equal(OpenPatro.Models.RashifalEntry.ZodiacKeys, RashifalViewModel.ZodiacSigns.Select(sign => sign.Key));
    }
}
