using System;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Media;
using TWChatOverlay.Models;

namespace TWChatOverlay.Services
{
    public static class WindowFontService
    {
        /// <summary>
        /// 현재 폰트를 3단계로 해석한다: MainWindow.CurrentFont → 설정 FontFamily → "Malgun Gothic".
        /// 설정은 DI 싱글턴을 쓰고, 컨테이너가 없는 도움말 이미지 생성 모드에서만 디스크에서 읽는다.
        /// </summary>
        public static FontFamily ResolveCurrentFont()
        {
            try
            {
                FontFamily? hostFont = MainWindowHost.Current?.CurrentFont;
                if (hostFont != null && !string.IsNullOrWhiteSpace(hostFont.Source))
                    return hostFont;
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to resolve current font from MainWindow host.", ex);
            }

            try
            {
                ChatSettings settings = AppServices.TryGet<ChatSettings>() ?? ConfigService.Load();
                FontFamily configured = FontService.GetFont(settings.FontFamily);
                if (configured != null && !string.IsNullOrWhiteSpace(configured.Source))
                    return configured;
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to resolve current font from settings.", ex);
            }

            return new FontFamily("Malgun Gothic");
        }

        public static void Apply(Window window)
        {
            if (window == null)
                return;

            window.FontFamily = ResolveCurrentFont();
            UpdateHinting(window.FontFamily);
            FollowHinting(window);
            // 잠금 해제 인스펙터에서 지정한 창별 투명도 복원
            UiLockService.ApplyStoredOpacity(window);
        }

        private const string HintingResourceKey = "AppTextHintingMode";

        /// <summary>
        /// 앱 글꼴에 맞는 획 맞춤(힌팅)을 정한다. 쿠키런은 작은 크기에서 획을 픽셀에 맞추면 가로획이 사라져 끈다.
        /// 다른 글꼴은 맞춰야 또렷하다(굴림 · 맑은 고딕은 끄면 흐려진다).
        /// </summary>
        public static void UpdateHinting(FontFamily font)
        {
            if (Application.Current is not Application app)
                return;

            TextHintingMode mode = font.Source.Contains("CookieRun", StringComparison.OrdinalIgnoreCase)
                ? TextHintingMode.Animated
                : TextHintingMode.Auto;
            if (!Equals(app.TryFindResource(HintingResourceKey), mode))
                app.Resources[HintingResourceKey] = mode;
        }

        /// <summary>창이나 펼침 상자가 앱 글꼴의 획 맞춤을 따르게 한다. 물려받는 속성이 아니라 창 · 상자마다 걸어야 한다.</summary>
        public static void FollowHinting(FrameworkElement root)
            => root.SetResourceReference(TextOptions.TextHintingModeProperty, HintingResourceKey);

        public static void Apply(FrameworkElement element)
        {
            if (element == null)
                return;

            element.SetCurrentValue(TextElement.FontFamilyProperty, ResolveCurrentFont());
        }
    }
}
