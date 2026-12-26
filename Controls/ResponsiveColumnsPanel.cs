using System;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Foundation;

namespace OpenPatro.Controls;

/// <summary>
/// Lays children out in equal-width columns, using as many as fit. Each row is as tall
/// as its tallest child, so cards with more content are never clipped.
/// </summary>
public sealed class ResponsiveColumnsPanel : Panel
{
    public double MinColumnWidth { get; set; } = 250;

    public int MaxColumns { get; set; } = 4;

    public double Spacing { get; set; } = 12;

    internal static int GetColumnCount(double width, double minColumnWidth, double spacing, int maxColumns)
    {
        if (double.IsInfinity(width))
        {
            return maxColumns;
        }

        return Math.Clamp((int)((width + spacing) / (minColumnWidth + spacing)), 1, maxColumns);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var columns = GetColumnCount(availableSize.Width, MinColumnWidth, Spacing, MaxColumns);
        var width = double.IsInfinity(availableSize.Width)
            ? (columns * MinColumnWidth) + ((columns - 1) * Spacing)
            : availableSize.Width;
        var columnWidth = GetColumnWidth(width, columns);

        foreach (var child in Children)
        {
            child.Measure(new Size(columnWidth, double.PositiveInfinity));
        }

        var height = 0d;
        for (var first = 0; first < Children.Count; first += columns)
        {
            height += GetRowHeight(first, columns) + (first > 0 ? Spacing : 0);
        }

        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var columns = GetColumnCount(finalSize.Width, MinColumnWidth, Spacing, MaxColumns);
        var columnWidth = GetColumnWidth(finalSize.Width, columns);

        var y = 0d;
        for (var first = 0; first < Children.Count; first += columns)
        {
            var rowHeight = GetRowHeight(first, columns);
            for (var i = first; i < Math.Min(first + columns, Children.Count); i++)
            {
                Children[i].Arrange(new Rect((i - first) * (columnWidth + Spacing), y, columnWidth, rowHeight));
            }

            y += rowHeight + Spacing;
        }

        return finalSize;
    }

    private double GetColumnWidth(double width, int columns) =>
        Math.Max(0, (width - ((columns - 1) * Spacing)) / columns);

    private double GetRowHeight(int first, int columns)
    {
        var height = 0d;
        for (var i = first; i < Math.Min(first + columns, Children.Count); i++)
        {
            height = Math.Max(height, Children[i].DesiredSize.Height);
        }

        return height;
    }
}
