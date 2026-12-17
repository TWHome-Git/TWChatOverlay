using System;
using System.Globalization;
using System.Linq;
using System.Windows.Controls;
using System.Windows.Data;
using TWChatOverlay.Models;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// 메인 · 서브 채팅창의 탭 글자를 설정에서 고른 채팅 색으로 칠한다. 색을 바꾸거나 프로필을 불러오면 바로 따라간다. 탭은 밝은 테마에서 밝아지므로 그때는 같은 색조로 어둡게 칠한다.
    /// "기본" 탭은 여러 채팅이 섞여 정해진 색이 없으므로 스타일의 글자색을 그대로 쓴다.
    /// </summary>
    internal static class ChatTabColors
    {
        public static void Bind(Panel tabs, ChatSettings settings)
        {
            foreach (RadioButton tab in tabs.Children.OfType<RadioButton>())
            {
                if (ColorPropertyOf(tab.Tag as string) is not string property)
                    continue;

                tab.SetBinding(ReadableText.BrushProperty, new Binding(property)
                {
                    Source = settings,
                    Mode = BindingMode.OneWay,
                    Converter = ColorToBrush.Instance,
                });
            }
        }

        private static string? ColorPropertyOf(string? tabTag) => tabTag switch
        {
            "General" => nameof(ChatSettings.NormalColor),
            "Team" => nameof(ChatSettings.TeamColor),
            "Club" => nameof(ChatSettings.ClubColor),
            // 외치기는 종류마다 색이 따로 있다 — 가장 흔한 무료 외치기 색으로 대표한다
            "Shout" => nameof(ChatSettings.FreeShoutColor),
            "System" => nameof(ChatSettings.SystemColor),
            _ => null,
        };

        private sealed class ColorToBrush : IValueConverter
        {
            public static readonly ColorToBrush Instance = new();

            public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
                => ChatBrushResolver.ToBrush(value as string);

            public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
                => throw new NotSupportedException();
        }
    }
}
