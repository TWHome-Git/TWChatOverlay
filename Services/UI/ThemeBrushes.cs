using System.Windows;
using System.Windows.Media;

namespace TWChatOverlay.Services
{
    /// <summary>테마 팔레트 브러시를 코드비하인드에서 조회합니다. 꺼낸 붓은 테마가 바뀌어도 그대로이므로 오래 두는 요소에는 <see cref="Themed"/>를 쓴다.</summary>
    public static class ThemeBrushes
    {
        public static Brush Get(string key, Brush? fallback = null)
            => Application.Current?.TryFindResource(key) as Brush ?? fallback ?? Brushes.Gray;

        /// <summary>단색 브러시의 색만 꺼낸다. 알파를 섞거나 펜을 만들 때 쓴다.</summary>
        public static Color GetColor(string key)
            => Application.Current?.TryFindResource(key) is SolidColorBrush brush ? brush.Color : Colors.Gray;

        /// <summary>앱 강조색: 민트, 밝은 테마에서는 파랑. 글자 · 선에도 쓰므로 채움색(AccentBrush)이 아니라 더 진한 글자색 쪽을 준다.</summary>
        public static Color Accent => GetColor("OverlayAccentTextBrush");

        /// <summary>색을 리소스로 걸어 테마가 바뀌면 따라가게 한다. 코드로 짜는 요소를 만들면서 이어 쓴다.</summary>
        public static T Themed<T>(this T element, DependencyProperty property, string key) where T : FrameworkElement
        {
            element.SetResourceReference(property, key);
            return element;
        }
    }
}
