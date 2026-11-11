using System;
using System.Globalization;
using System.Windows.Data;
using System.Windows.Media.Imaging;

namespace uYouWin.Views
{
    public sealed class BoundedImageConverter : IValueConverter
    {
        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        {
            string source = value as string;
            if (value is Models.Video video)
            {
                source = video.ThumbnailUrl;
                if (string.IsNullOrWhiteSpace(source))
                {
                    string id = video.Id;
                    if (id == null || id.Length != 11) return null;
                    foreach (char c in id)
                        if (!((c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') ||
                              (c >= '0' && c <= '9') || c == '_' || c == '-')) return null;
                    source = $"https://i.ytimg.com/vi/{id}/mqdefault.jpg";
                }
            }
            if (!Uri.TryCreate(source, UriKind.Absolute, out Uri uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps &&
                 uri.Scheme != Uri.UriSchemeFile && uri.Scheme != "pack")) return null;
            if (!int.TryParse(parameter as string, NumberStyles.Integer, CultureInfo.InvariantCulture, out int width) || width <= 0)
                width = 320;
            try
            {
                var image = new BitmapImage();
                image.BeginInit();
                image.DecodePixelWidth = width;
                image.UriSource = uri;
                image.EndInit();
                return image;
            }
            catch (Exception) { return null; }
        }

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        {
            return Binding.DoNothing;
        }
    }
}
