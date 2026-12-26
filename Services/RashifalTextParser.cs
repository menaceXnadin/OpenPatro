using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace OpenPatro.Services;

/// <summary>A labelled fact from the heading, e.g. तिथि / पौष कृष्ण पक्ष तृतीया.</summary>
public sealed record RashifalDetail(string Label, string Value);

/// <summary>One topic of a reading, e.g. health or work.</summary>
public sealed record RashifalTopic(string Heading, string Text);

/// <summary>
/// Splits the API's plain text into parts the page can lay out. Anything it does not
/// recognise stays in the main text, so a format change never hides content.
/// </summary>
public static class RashifalTextParser
{
    private const string OverallHeading = "समग्र";
    private const int MaxHeadingLength = 30;

    // Visarga (ः) is what the source types as a colon.
    private static readonly char[] HeadingEnd = { '\u0903', ':' };

    /// <summary>Separates the period ("२०८३ पुस ११ गते …") from labelled lines ("तिथि– …").</summary>
    public static (string Period, IReadOnlyList<RashifalDetail> Details) ParseTitle(string title)
    {
        var period = new List<string>();
        var details = new List<RashifalDetail>();
        foreach (var line in SplitLines(title))
        {
            // The space matters: "पुस ५–११" is a date range, not a label.
            var dash = line.IndexOf("– ", StringComparison.Ordinal);
            if (dash > 0)
            {
                details.Add(new RashifalDetail(line[..dash].Trim(), line[(dash + 1)..].Trim().TrimEnd('।').Trim()));
            }
            else
            {
                period.Add(line);
            }
        }

        // "साप्ताहिक राशिफल" only repeats the selected tab when a date follows it.
        if (period.Count > 1)
        {
            period.RemoveAll(static line => line.EndsWith("राशिफल", StringComparison.Ordinal));
        }

        return (string.Join(", ", period), details);
    }

    /// <summary>Separates headed blocks (monthly readings) from the main text.</summary>
    public static (string MainText, IReadOnlyList<RashifalTopic> Topics) ParsePrediction(string text)
    {
        var main = new List<string>();
        var topics = new List<RashifalTopic>();
        foreach (var block in Regex.Split(text.Replace("\r", string.Empty), @"\n\s*\n"))
        {
            var lines = SplitLines(block);
            if (lines.Count == 0)
            {
                continue;
            }

            var isHeaded = lines.Count > 1
                && lines[0].Length <= MaxHeadingLength
                && lines[0].IndexOfAny(HeadingEnd, lines[0].Length - 1) >= 0;
            if (!isHeaded)
            {
                main.Add(string.Join("\n", lines));
                continue;
            }

            var heading = lines[0].TrimEnd(HeadingEnd).Trim();
            var body = string.Join("\n", lines.Skip(1));
            if (heading == OverallHeading)
            {
                main.Add(body);
            }
            else
            {
                topics.Add(new RashifalTopic(heading, body));
            }
        }

        return (string.Join("\n\n", main), topics);
    }

    private static List<string> SplitLines(string text) =>
        FixSplitVowels(text).Split('\n').Select(static line => line.Trim()).Where(static line => line.Length > 0).ToList();

    /// <summary>
    /// The source often types ो and ौ as two vowel signs, which fonts draw with a dotted circle.
    /// </summary>
    private static string FixSplitVowels(string text) => text
        .Replace("\u093E\u0947", "\u094B", StringComparison.Ordinal)
        .Replace("\u093E\u0948", "\u094C", StringComparison.Ordinal);
}
