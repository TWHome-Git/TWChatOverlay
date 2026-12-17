using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// 알림 창의 공통 틀: 왼쪽 색 띠 + 가운데 놓인 작은 종류 이름(Header) · 본문(Content). 모양은 Styles.xaml의 ToastCardStyle.
    /// 띠 색은 BorderBrush, 종류 이름 색은 따로 정하지 않으면 띠 색을 따른다.
    /// </summary>
    public sealed class ToastCard : HeaderedContentControl
    {
        public static readonly DependencyProperty HeaderBrushProperty = DependencyProperty.Register(
            nameof(HeaderBrush), typeof(Brush), typeof(ToastCard), new PropertyMetadata(null));

        public static readonly DependencyProperty HeaderFontSizeProperty = DependencyProperty.Register(
            nameof(HeaderFontSize), typeof(double), typeof(ToastCard), new PropertyMetadata(12.0));

        public static readonly DependencyProperty LeadingProperty = DependencyProperty.Register(
            nameof(Leading), typeof(object), typeof(ToastCard), new PropertyMetadata(null));

        public static readonly DependencyProperty TrailingProperty = DependencyProperty.Register(
            nameof(Trailing), typeof(object), typeof(ToastCard), new PropertyMetadata(null));

        public ToastCard()
        {
            SetResourceReference(StyleProperty, "ToastCardStyle");
        }

        /// <summary>종류 이름의 색.</summary>
        public Brush? HeaderBrush
        {
            get => (Brush?)GetValue(HeaderBrushProperty);
            set => SetValue(HeaderBrushProperty, value);
        }

        public double HeaderFontSize
        {
            get => (double)GetValue(HeaderFontSizeProperty);
            set => SetValue(HeaderFontSizeProperty, value);
        }

        /// <summary>글 왼쪽에 놓는 것 (아이템 그림).</summary>
        public object? Leading
        {
            get => GetValue(LeadingProperty);
            set => SetValue(LeadingProperty, value);
        }

        /// <summary>오른쪽 끝에 놓는 것 (버튼).</summary>
        public object? Trailing
        {
            get => GetValue(TrailingProperty);
            set => SetValue(TrailingProperty, value);
        }
    }
}
