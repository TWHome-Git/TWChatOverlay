using System;
using System.Windows;
using System.Windows.Media;

namespace TWChatOverlay.Services
{
    /// <summary>
    /// 배경색 테마(설정 > 화면 > 배경색). 남색은 Styles.xaml 그대로이고, 다른 테마는 Resources/Themes의 사전을 그 위에 얹는다.
    /// 차콜 · 검정 · 갈색은 바탕 · 테두리 · 무채색 글자만 바꾸고 민트 강조와 뜻이 있는 색은 남색과 같다.
    /// 밝은 테마 '게임 창'은 모든 붓을 바꾸고, 게임 위에 글을 띄우는 자리는 어둡게 남긴다(<see cref="DarkScope"/>).
    /// DynamicResource · SetResourceReference로 건 색은 저절로 따라온다. 색을 한 번 꺼내 쓰는 곳은 <see cref="Changed"/>에서 다시 칠한다.
    /// </summary>
    public static class ThemeService
    {
        public const string Navy = "Navy";
        /// <summary>게임의 창을 닮은 밝은 테마.</summary>
        public const string GameWindow = "GameWindow";
        private static readonly string[] Names = { Navy, "Charcoal", "Black", "Brown", GameWindow };

        private static ResourceDictionary? _applied;

        /// <summary>테마가 바뀌어 새 색을 꺼낼 수 있게 된 뒤 UI 스레드에서 발생한다.</summary>
        public static event Action? Changed;

        /// <summary>지금 적용된 테마.</summary>
        public static string Current { get; private set; } = Navy;

        /// <summary>아는 테마 이름으로 맞춘다. 모르는 이름이면 남색.</summary>
        public static string Normalize(string? name)
            => Array.Find(Names, n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) ?? Navy;

        /// <summary>테마를 적용한다 (UI 스레드). 열려 있는 창도 바로 바뀐다. 이미 그 테마면 아무것도 하지 않는다.</summary>
        public static void Apply(string? name)
        {
            string theme = Normalize(name);
            if (theme == Current || Application.Current is not Application app)
                return;

            try
            {
                ResourceDictionary? next = Load(theme);
                ResourceDictionary? dark = theme == GameWindow ? LoadFile("GameWindowDark") : null;
                // 먼저 얹고 나서 옛것을 뺀다: 같은 키를 모두 가지므로 사이에 남색이 비치지 않는다
                if (next != null)
                    app.Resources.MergedDictionaries.Add(next);
                if (_applied != null)
                    app.Resources.MergedDictionaries.Remove(_applied);
                DarkScope.Palette.MergedDictionaries.Clear();
                if (dark != null)
                    DarkScope.Palette.MergedDictionaries.Add(dark);
                _applied = next;
                Current = theme;
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Failed to apply theme. Theme={theme}", ex);
                return;
            }

            // 투명도 서비스가 배경 붓을 앱 · 창 리소스에 덮어써 두었으므로, 새 색으로 다시 덮은 뒤에 알린다
            AppServices.TryGet<IOverlayOpacityService>()?.ReapplyAll();
            Changed?.Invoke();
        }

        /// <summary>테마의 사전. 남색이면 null(Styles.xaml이 곧 남색이다).</summary>
        private static ResourceDictionary? Load(string theme)
            => theme == Navy ? null : LoadFile(theme);

        private static ResourceDictionary LoadFile(string name)
            => new() { Source = new Uri($"pack://application:,,,/TWChatOverlay;component/Resources/Themes/{name}.xaml") };

        /// <summary>적용하지 않고 테마의 색만 본다 (도움말 그림).</summary>
        internal static Color GetColor(string theme, string key)
            => Load(theme)?[key] is SolidColorBrush brush ? brush.Color : ThemeBrushes.GetColor(key);
    }
}
