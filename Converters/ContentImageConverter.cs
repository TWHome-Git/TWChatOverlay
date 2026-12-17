using System;
using System.Globalization;
using System.Windows.Data;
using TWChatOverlay.Services;

namespace TWChatOverlay.Converters
{
    /// <summary>컨텐츠 이름을 그림으로 바꾼다. 매개변수가 "Gray"면 색을 뺀 그림.</summary>
    public sealed class ContentImageConverter : IValueConverter
    {
        public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is string name ? ContentImageCatalog.Get(name, parameter as string == "Gray") : null;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => Binding.DoNothing;
    }
}
