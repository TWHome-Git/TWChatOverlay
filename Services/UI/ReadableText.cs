using System;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;

namespace TWChatOverlay.Services
{
    /// <summary>
    /// 자료가 정하는 글자색(채팅 탭 · 아이템 등급 · 컨텐츠 진행)을 지금 바탕에서 읽히게 건다.
    /// 어두운 바탕에서는 준 색 그대로이고, 밝은 테마에서는 같은 색조로 어둡게 낮춘다.
    /// 바탕색을 리소스로 걸어 두어 테마가 바뀌면 저절로 다시 계산한다.
    /// </summary>
    public static class ReadableText
    {
        // 타일(F7F7F4)에서 이만큼이면 창 바탕 · 고른 탭처럼 조금 더 어두운 바탕에서도 4.5쯤 된다
        private const double MinContrast = 6.0;

        public static readonly DependencyProperty BrushProperty = DependencyProperty.RegisterAttached(
            "Brush", typeof(Brush), typeof(ReadableText), new PropertyMetadata(null, OnBrushChanged));

        private static readonly DependencyProperty BackdropProperty = DependencyProperty.RegisterAttached(
            "Backdrop", typeof(Brush), typeof(ReadableText), new PropertyMetadata(null, (d, _) => Apply(d)));

        public static Brush? GetBrush(DependencyObject element) => (Brush?)element.GetValue(BrushProperty);
        public static void SetBrush(DependencyObject element, Brush? value) => element.SetValue(BrushProperty, value);

        private static void OnBrushChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (e.OldValue == null && d is FrameworkElement element)
                element.SetResourceReference(BackdropProperty, "OverlayTileBackgroundBrush");
            Apply(d);
        }

        private static void Apply(DependencyObject d)
        {
            if (d is not FrameworkElement element || GetBrush(d) is not Brush brush)
                return;

            if (brush is not SolidColorBrush { Color: var color } || d.GetValue(BackdropProperty) is not SolidColorBrush { Color: var backdrop }
                || Luminance(backdrop) < 0.4 || Contrast(color, backdrop) >= MinContrast)
            {
                element.SetValue(TextElement.ForegroundProperty, brush);
                return;
            }

            // 흰색 · 회색은 "특별한 색이 아님"이라는 뜻이므로 본문색으로 둔다
            if (Math.Max(color.R, Math.Max(color.G, color.B)) - Math.Min(color.R, Math.Min(color.G, color.B)) < 24)
            {
                element.SetResourceReference(TextElement.ForegroundProperty, "TextBrush");
                return;
            }

            double scale = 1;
            Color darker = color;
            while (scale > 0.1 && Contrast(darker, backdrop) < MinContrast)
            {
                scale -= 0.04;
                darker = Color.FromRgb((byte)(color.R * scale), (byte)(color.G * scale), (byte)(color.B * scale));
            }
            var readable = new SolidColorBrush(darker);
            readable.Freeze();
            element.SetValue(TextElement.ForegroundProperty, readable);
        }

        private static double Contrast(Color a, Color b)
        {
            double x = Luminance(a), y = Luminance(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }

        private static double Luminance(Color c)
        {
            static double Linear(byte v)
            {
                double s = v / 255.0;
                return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
            }
            return 0.2126 * Linear(c.R) + 0.7152 * Linear(c.G) + 0.0722 * Linear(c.B);
        }
    }
}
