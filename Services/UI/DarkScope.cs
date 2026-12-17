using System.Windows;

namespace TWChatOverlay.Services
{
    /// <summary>
    /// 밝은 테마에서도 어두운 바탕으로 남길 자리: 게임 위에 글을 띄우는 창(채팅 · 알림 · 던전 안내)과, 글자색을 사용자가 고르는 칸.
    /// 켠 요소 아래의 DynamicResource는 <see cref="Palette"/>를 먼저 본다. 어두운 테마에서는 비어 있어 앱의 색이 그대로 보인다.
    /// </summary>
    public static class DarkScope
    {
        /// <summary>켠 요소들이 함께 쓰는 사전. 내용은 테마(ThemeService)와 투명도(OverlayOpacityService)가 채운다.</summary>
        internal static readonly ResourceDictionary Palette = new();

        public static readonly DependencyProperty IsOnProperty = DependencyProperty.RegisterAttached(
            "IsOn", typeof(bool), typeof(DarkScope), new PropertyMetadata(false, OnIsOnChanged));

        public static bool GetIsOn(DependencyObject element) => (bool)element.GetValue(IsOnProperty);
        public static void SetIsOn(DependencyObject element, bool value) => element.SetValue(IsOnProperty, value);

        private static void OnIsOnChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            if (d is not FrameworkElement element)
                return;

            if ((bool)e.NewValue)
                element.Resources.MergedDictionaries.Add(Palette);
            else
                element.Resources.MergedDictionaries.Remove(Palette);
        }
    }
}
