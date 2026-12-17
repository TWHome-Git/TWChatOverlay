using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// 코드로 조립하는 창들이 함께 쓰는 작은 조각: 강조색 브러시 · 제목 · 닫기 버튼 · 구분선 · 스크롤 본문 · 끌기 판정.
    /// 타일 모양은 OverlayTiles 가 만든다. 색은 전부 Styles.xaml 에서 가져온다.
    /// </summary>
    internal static class OverlayChrome
    {
        /// <summary>지금 테마의 강조색(민트, 밝은 테마에서는 파랑). 리소스 참조를 쓸 수 없는 자리에만 쓴다.</summary>
        public static Color Mint => TWChatOverlay.Services.ThemeBrushes.Accent;

        /// <summary>민트에 알파를 섞은 브러시(Frozen). 선택 표시·물결 배경 등.</summary>
        public static SolidColorBrush MintWithAlpha(byte alpha) => Frozen(Color.FromArgb(alpha, Mint.R, Mint.G, Mint.B));

        public static SolidColorBrush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        /// <summary>게임 위에 떠 있는 패널의 제목 (14 SemiBold, 본문색).</summary>
        public static TextBlock MakePanelTitle(string text)
        {
            var title = new TextBlock { Text = text, FontSize = 14, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            title.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            return title;
        }

        /// <summary>✕ 닫기 버튼 — Styles.xaml WindowCloseButtonStyle.</summary>
        public static Button MakeCloseButton(Action onClose, Thickness? margin = null)
        {
            var button = new Button { VerticalAlignment = VerticalAlignment.Top };
            if (margin.HasValue)
                button.Margin = margin.Value;
            button.SetResourceReference(FrameworkElement.StyleProperty, "WindowCloseButtonStyle");
            button.Click += (_, _) => { try { onClose(); } catch { } };
            return button;
        }

        /// <summary>떠 있는 패널 · 대화상자의 모서리 반지름.</summary>
        public const double PanelRadius = 14;

        /// <summary>위 한 줄(<paramref name="header"/>)은 고정하고 아래 내용만 스크롤하는 패널 본문.</summary>
        public static DockPanel MakeScrollBody(FrameworkElement header, UIElement content)
        {
            var scroll = new ScrollViewer { Content = content };
            scroll.SetResourceReference(FrameworkElement.StyleProperty, "OverlayPanelScrollStyle");
            DockPanel.SetDock(header, Dock.Top);
            var body = new DockPanel();
            body.Children.Add(header);
            body.Children.Add(scroll);
            return body;
        }

        /// <summary>가로 구분선 (1px, SeparatorBrush).</summary>
        public static Border MakeDivider(Thickness? margin = null)
        {
            var divider = new Border { Height = 1, Margin = margin ?? new Thickness(0, 6, 0, 6) };
            divider.SetResourceReference(Border.BackgroundProperty, "SeparatorBrush");
            return divider;
        }

        /// <summary>
        /// 눌린 곳이 조작 컨트롤(버튼·목록·슬라이더·스크롤바) 위인지 — 그 위에서는 창을 끌지 않는다.
        /// 시각 트리 → 논리 트리 순으로 조상을 거슬러 오른다.
        /// </summary>
        public static bool IsOnInteractiveControl(DependencyObject? source)
            => FindAncestor(source, current => current is ButtonBase or ListBox or Slider or ScrollBar);

        /// <summary>조상 가운데 <paramref name="match"/>를 만족하는 것이 있는지 (자기 자신 포함).</summary>
        public static bool FindAncestor(DependencyObject? source, Func<DependencyObject, bool> match)
        {
            for (DependencyObject? current = source; current != null;
                 current = current is Visual || current is System.Windows.Media.Media3D.Visual3D
                     ? VisualTreeHelper.GetParent(current)
                     : LogicalTreeHelper.GetParent(current))
            {
                if (match(current))
                    return true;
            }
            return false;
        }
    }
}
