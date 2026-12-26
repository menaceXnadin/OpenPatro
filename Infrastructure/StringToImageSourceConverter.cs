using Microsoft.UI.Xaml.Data;
using Microsoft.UI.Xaml.Media.Imaging;
using System;

namespace OpenPatro.Infrastructure;

public sealed class StringToImageSourceConverter : IValueConverter
{
    public object? Convert(object value, Type targetType, object parameter, string language)
    {
        if (value is string urlString && !string.IsNullOrWhiteSpace(urlString))
        {
            try
            {
                var image = new BitmapImage();

                // Optional decode width in physical pixels. Without it the full-size
                // bitmap stays in memory however small the image is drawn. It has to be
                // set before UriSource to take effect.
                if (parameter is string widthText && int.TryParse(widthText, out var decodeWidth))
                {
                    image.DecodePixelWidth = decodeWidth;
                }

                image.UriSource = new Uri(urlString);
                return image;
            }
            catch
            {
                // Return null if URL is invalid
                return null;
            }
        }
        return null;
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}
