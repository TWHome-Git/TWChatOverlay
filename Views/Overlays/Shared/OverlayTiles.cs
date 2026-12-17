using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// 테두리 없는 색 타일로 짜는 창(사냥 기록 · 던전 타이머 · 기록 추이 · 주간 통계 등)의 공용 조각.
    /// 제목줄과 구분선 없이 바탕 위에 타일만 놓고, 크기와 굵기로 무엇이 중요한지 구분한다. 색은 전부 Styles.xaml 에서 가져온다.
    /// </summary>
    internal static class OverlayTiles
    {
        /// <summary>타일 사이 간격.</summary>
        public const double Gap = 8;
        private const double WindowRadius = 14, TileRadius = 12;

        /// <summary>창 바탕. 안쪽 여백만 있고 테두리는 없다.</summary>
        public static Border MakeWindow(UIElement body, Thickness padding)
        {
            var root = new Border { Child = body, CornerRadius = new CornerRadius(WindowRadius), Padding = padding };
            root.SetResourceReference(Border.BackgroundProperty, "OverlayWindowBackgroundBrush");
            return root;
        }

        /// <summary>글자 크기 설정을 창 전체 배율로 적용한다.</summary>
        public static void ApplyScale(FrameworkElement root, double scale)
        {
            var transform = new ScaleTransform(scale, scale);
            transform.Freeze();
            root.LayoutTransform = Math.Abs(scale - 1) < 0.001 ? Transform.Identity : transform;
        }

        public static Border MakeTile(UIElement child, Thickness padding, string backgroundKey = "OverlayTileBackgroundBrush")
        {
            var tile = new Border { Child = child, CornerRadius = new CornerRadius(TileRadius), Padding = padding };
            tile.SetResourceReference(Border.BackgroundProperty, backgroundKey);
            return tile;
        }

        public static TextBlock MakeText(string text, double size, string brushKey, bool bold = false)
        {
            var block = new TextBlock
            {
                Text = text,
                FontSize = size,
                FontWeight = bold ? FontWeights.Bold : FontWeights.Normal,
                VerticalAlignment = VerticalAlignment.Center,
            };
            block.SetResourceReference(TextBlock.ForegroundProperty, brushKey);
            return block;
        }

        /// <summary>테두리 없는 글자 버튼.</summary>
        public static Button MakePlainButton(object content, string toolTip, Action onClick)
        {
            var button = new Button { Content = content, ToolTip = toolTip };
            button.SetResourceReference(FrameworkElement.StyleProperty, "TilePlainButtonStyle");
            button.Click += (_, _) => onClick();
            return button;
        }

        /// <summary>이전 · 다음 화살표 버튼.</summary>
        public static Button MakeArrowButton(bool next, string toolTip, Action onClick)
        {
            Button button = MakePlainButton(next ? "\uE76C" : "\uE76B", toolTip, onClick);
            button.FontFamily = new FontFamily("Segoe MDL2 Assets");
            button.FontSize = 10;
            button.Padding = new Thickness(7, 6, 7, 6);
            return button;
        }

        /// <summary>창 맨 위 줄: 왼쪽에 그림 · 큰 이름 · 작은 설명, 오른쪽에 ✕.</summary>
        public static DockPanel MakeHeader(TextBlock title, TextBlock? subtitle, Action onClose, Image? picture = null)
        {
            title.FontSize = 18;
            title.FontWeight = FontWeights.Bold;
            title.VerticalAlignment = VerticalAlignment.Center;
            title.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

            var header = new DockPanel { Margin = new Thickness(6, 0, 0, 10), Background = Brushes.Transparent };
            Button close = OverlayChrome.MakeCloseButton(onClose);
            DockPanel.SetDock(close, Dock.Right);
            header.Children.Add(close);
            if (picture != null)
            {
                DockPanel.SetDock(picture, Dock.Left);
                header.Children.Add(picture);
            }

            var names = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            names.Children.Add(title);
            if (subtitle != null)
            {
                subtitle.FontSize = 12;
                subtitle.Margin = new Thickness(0, 1, 0, 0);
                subtitle.TextTrimming = TextTrimming.CharacterEllipsis;
                subtitle.SetResourceReference(TextBlock.ForegroundProperty, "OverlayMutedTextBrush");
                names.Children.Add(subtitle);
            }
            header.Children.Add(names);
            return header;
        }

        /// <summary>수치 타일: 이름 · 큰 값 · 보조 설명. <paramref name="filled"/>이면 민트로 채워 가장 중요한 값임을 보인다.</summary>
        public static Border MakeValueTile(string label, string value, string sub, bool filled = false)
        {
            string quietKey = filled ? "OnAccentMutedTextBrush" : "OverlayMutedTextBrush";
            var stack = new StackPanel();
            stack.Children.Add(MakeText(label, 12, quietKey));
            TextBlock valueText = MakeText(value, 24, filled ? "OnAccentTextBrush" : "TextBrush", bold: true);
            valueText.TextTrimming = TextTrimming.CharacterEllipsis;
            stack.Children.Add(valueText);
            TextBlock subText = MakeText(sub, 11, quietKey);
            subText.TextTrimming = TextTrimming.CharacterEllipsis;
            stack.Children.Add(subText);
            return MakeTile(stack, new Thickness(14, 9, 10, 10), filled ? "AccentBrush" : "OverlayTileBackgroundBrush");
        }

        /// <summary>여럿 가운데 하나를 고르는 알약. 고른 것은 민트로 채운다.</summary>
        public static Button MakeChoice(string text, bool selected, Action onClick)
        {
            var button = new Button { Content = text, Tag = selected ? "Selected" : null };
            button.SetResourceReference(FrameworkElement.StyleProperty, "TileChoiceButtonStyle");
            button.Click += (_, _) => onClick();
            return button;
        }

        /// <summary>작은 알약 글자.</summary>
        public static Border MakePill(string text, double size, string textKey, string backgroundKey)
        {
            var pill = new Border
            {
                Child = MakeText(text, size, textKey, bold: true),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(8, 1, 8, 2),
                VerticalAlignment = VerticalAlignment.Center,
            };
            pill.SetResourceReference(Border.BackgroundProperty, backgroundKey);
            return pill;
        }

        /// <summary>단추 아래로 펼치는 목록 상자.</summary>
        public static Popup MakePopup(UIElement target, UIElement child)
        {
            var box = new Border { Child = child, CornerRadius = new CornerRadius(TileRadius), Padding = new Thickness(6), Margin = new Thickness(0, 4, 0, 0), BorderThickness = new Thickness(1) };
            box.SetResourceReference(Border.BackgroundProperty, "ComboPopupBackgroundBrush");
            box.SetResourceReference(Border.BorderBrushProperty, "OverlayWindowBorderBrush");
            WindowFontService.FollowHinting(box);
            return new Popup { PlacementTarget = target, Placement = PlacementMode.Bottom, StaysOpen = false, AllowsTransparency = true, Child = box };
        }
    }
}
