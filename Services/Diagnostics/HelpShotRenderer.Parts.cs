using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TWChatOverlay.Models;

namespace TWChatOverlay.Services
{
    /// <summary>도움말 그림을 이루는 판 · 글 줄 · 설정 줄 · 작은 화면 목업과 PNG 저장.</summary>
    public static partial class HelpShotRenderer
    {
        /// <summary>내용만 담은 어두운 판.</summary>
        private static FrameworkElement Panel(params UIElement[] lines)
        {
            var stack = new StackPanel { Margin = new Thickness(PanelPadding) };
            foreach (var line in lines)
                stack.Children.Add(line);
            return Frame(stack);
        }

        private static Border Frame(UIElement child) => new()
        {
            Width = _panelWidth,
            Background = new SolidColorBrush(PanelBg),
            BorderBrush = new SolidColorBrush(BorderCol),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Child = child,
        };

        /// <summary>긴 창의 윗부분만 남기고 아래를 흐린다.</summary>
        private static FrameworkElement TopOf(FrameworkElement window, double height = TopHeight) => new Border
        {
            Height = height,
            ClipToBounds = true,
            OpacityMask = new LinearGradientBrush(
                new GradientStopCollection { new(Colors.Black, 0), new(Colors.Black, 0.75), new(Colors.Transparent, 1) }, 90),
            Child = new StackPanel { Children = { window } },
        };

        private static TextBlock Line(params (string Text, Color Color)[] parts)
            => LineSized(_lineSize, parts);

        private static TextBlock LineSized(double size, params (string Text, Color Color)[] parts)
        {
            var block = new TextBlock
            {
                FontSize = size,
                FontFamily = new FontFamily("Malgun Gothic"),
                Margin = new Thickness(0, 1, 0, 1),
                TextWrapping = TextWrapping.Wrap,
            };
            foreach (var (text, color) in parts)
                block.Inlines.Add(new Run(text) { Foreground = new SolidColorBrush(color) });
            return block;
        }

        private static TextBlock DimLine(string text)
        {
            return new TextBlock
            {
                Text = text,
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Foreground = new SolidColorBrush(SubText),
                FontFamily = new FontFamily("Malgun Gothic"),
                Margin = new Thickness(0, 1, 0, 1),
            };
        }

        /// <summary>작은 상태 칩 (예: 클립보드 복사됨).</summary>
        private static FrameworkElement Chip(string text)
        {
            return new Border
            {
                Background = new SolidColorBrush(Color.FromArgb(0x28, Mint.R, Mint.G, Mint.B)),
                BorderBrush = new SolidColorBrush(Mint),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(8, 2, 8, 3),
                Margin = new Thickness(0, 4, 0, 1),
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = new TextBlock
                {
                    Text = text,
                    TextWrapping = TextWrapping.Wrap,
                    FontSize = 11,
                    Foreground = new SolidColorBrush(Mint),
                    FontFamily = new FontFamily("Malgun Gothic"),
                },
            };
        }

        // ===== 설정 줄 · 작은 화면 목업 =====

        private static TextBlock Text(string text, Color color, double size = 11, bool bold = false) => new()
        {
            Text = text,
            FontSize = size,
            FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal,
            Foreground = new SolidColorBrush(color),
            FontFamily = RealFont,
            VerticalAlignment = VerticalAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
        };

        private static TextBlock Glyph(string glyph, Color color, double size) => new()
        {
            Text = glyph,
            FontSize = size,
            Foreground = new SolidColorBrush(color),
            FontFamily = new FontFamily("Segoe MDL2 Assets"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
        };

        private static Border Box(UIElement child, Color background, Color border, Thickness padding, double radius = 4) => new()
        {
            Background = new SolidColorBrush(background),
            BorderBrush = new SolidColorBrush(border),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(radius),
            Padding = padding,
            VerticalAlignment = VerticalAlignment.Center,
            Child = child,
        };

        /// <summary>이름 왼쪽 · 값 오른쪽인 설정 줄 하나.</summary>
        private static FrameworkElement Row(UIElement left, params UIElement[] right)
        {
            var dock = new DockPanel { LastChildFill = true };
            var side = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            foreach (var element in right)
                side.Children.Add(element);
            DockPanel.SetDock(side, Dock.Right);
            dock.Children.Add(side);
            dock.Children.Add(left);
            var box = Box(dock, CardBg, BorderCol, new Thickness(8, 5, 6, 5));
            box.Margin = new Thickness(0, 4, 0, 0);
            return box;
        }

        private static FrameworkElement KeyCap(string key)
        {
            var cap = Box(Text(key, TextCol, 10, bold: true), ButtonBg, ButtonBorderCol, new Thickness(5, 1, 5, 2));
            cap.Margin = new Thickness(3, 0, 0, 0);
            return cap;
        }

        private static FrameworkElement MockButton(string text, bool primary = false)
        {
            var button = Box(Text(text, primary ? PanelBg : TextCol, 10, bold: true), primary ? Mint : ButtonBg,
                primary ? Mint : ButtonBorderCol, new Thickness(7, 2, 7, 3));
            button.Margin = new Thickness(5, 0, 0, 0);
            return button;
        }

        /// <summary>폴더 · 파일 한 줄.</summary>
        private static FrameworkElement FileRow(string name, bool folder, int depth = 0, string? note = null)
        {
            var row = new StackPanel { Margin = new Thickness(depth * 14, 3, 0, 0) };
            var line = new DockPanel();
            var icon = Glyph(folder ? "\uE8B7" : "\uE8A5", folder ? Range5Col : SubText, 11);
            icon.Margin = new Thickness(0, 1, 6, 0);
            icon.VerticalAlignment = VerticalAlignment.Top;
            line.Children.Add(icon);
            line.Children.Add(Text(name, TextCol));
            row.Children.Add(line);
            if (note != null)
            {
                var sub = Text(note, SubText, 10);
                sub.Margin = new Thickness(17, 0, 0, 0);
                row.Children.Add(sub);
            }
            return row;
        }

        /// <summary>게임 화면 느낌의 바탕 위에 요소를 얹은 작은 화면.</summary>
        private static FrameworkElement MiniScreen(double height, params UIElement[] children)
        {
            var screen = new Grid();
            foreach (var child in children)
                screen.Children.Add(child);
            return new Border
            {
                Width = _panelWidth,
                Height = height,
                Background = new LinearGradientBrush(Color.FromRgb(0x4A, 0x6B, 0x3A), Color.FromRgb(0x2C, 0x44, 0x28), 45),
                BorderBrush = new SolidColorBrush(BorderCol),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                ClipToBounds = true,
                Child = screen,
            };
        }

        /// <summary>작은 화면 안에 왼쪽 위 기준으로 놓는다.</summary>
        private static T At<T>(T element, double left, double top) where T : FrameworkElement
        {
            element.HorizontalAlignment = HorizontalAlignment.Left;
            element.VerticalAlignment = VerticalAlignment.Top;
            element.Margin = new Thickness(left, top, 0, 0);
            return element;
        }

        private static FrameworkElement OpacityMock(double opacity)
        {
            var chat = new StackPanel();
            chat.Children.Add(LineSized(11, ("벤야 : 어비스 가실 분?", NormalCol)));
            chat.Children.Add(LineSized(11, ("리체 : 지금 갈게요", TeamCol)));
            var window = Box(chat, Color.FromArgb((byte)(opacity * 0xF2), PanelBg.R, PanelBg.G, PanelBg.B), BorderCol, new Thickness(9, 5, 9, 6), 6);
            window.HorizontalAlignment = HorizontalAlignment.Center;
            return MiniScreen(80, window);
        }

        /// <summary>창 배치 화면: 민트 격자 위에서 고른 창에 테두리와 자리 · 크기가 보인다.</summary>
        private static FrameworkElement UnlockMock()
        {
            var chat = Box(LineSized(11, ("벤야 : 어비스 가실 분?", NormalCol)), Color.FromArgb(0xE8, PanelBg.R, PanelBg.G, PanelBg.B), Mint, new Thickness(8, 6, 8, 7));
            chat.BorderThickness = new Thickness(2);
            var position = Box(Text("X 120 · Y 340", TextCol, 10), PanelBg, BorderCol, new Thickness(6, 1, 6, 2));
            return MiniScreen(96,
                new System.Windows.Shapes.Rectangle { Opacity = 0.5, Fill = CreateUnlockGridBrush() },
                At(chat, 20, 20), At(position, 20, 58));
        }

        /// <summary>메뉴 바 아이콘 차례.</summary>
        private static readonly string[] MenuGlyphs =
        {
            "\uE921", "\uE8BD", "\uE916", "\uE9D2", "\uE9D5", "\uE787", "\uE789", "\uE70B", "\uE774", "\uE72E", "\uE713", "\uE7E8",
        };

        private const double MenuIconSize = 8.6;
        private const double MenuScreenHeight = 122;

        private static FrameworkElement MenuBarMock(bool horizontal)
        {
            var items = new StackPanel { Orientation = horizontal ? Orientation.Horizontal : Orientation.Vertical };
            var logo = new Image { Source = PackImageCache.Get("pack://application:,,,/favicon.ico"), Width = 8, Height = 8 };
            items.Children.Add(new Border { Width = 11, Height = MenuIconSize, Child = logo });
            foreach (string glyph in MenuGlyphs)
            {
                bool active = glyph == MenuGlyphs[1];
                items.Children.Add(new Border
                {
                    Width = 11,
                    Height = MenuIconSize,
                    Background = active ? new SolidColorBrush(Color.FromArgb(0x38, Mint.R, Mint.G, Mint.B)) : Brushes.Transparent,
                    CornerRadius = new CornerRadius(3),
                    Child = Glyph(glyph, active ? Mint : TextCol, 7),
                });
            }
            return MiniScreen(MenuScreenHeight, At(Box(items, PanelBg, BorderCol, new Thickness(1), 4), 5, 3));
        }

        /// <summary>메뉴 바 크기 목업: 작게 · 보통 · 크게를 나란히 (실제 치수의 절반, 앞쪽 버튼 세 개만).</summary>
        private static FrameworkElement MenuBarSizeMock()
        {
            var children = new List<UIElement>();
            double left = 18;
            foreach (var (key, name) in new[] { (MenuBarMetrics.Small, "작게"), (MenuBarMetrics.Normal, "보통"), (MenuBarMetrics.Large, "크게") })
            {
                MenuBarMetrics m = MenuBarMetrics.Get(key);
                double cell = m.CellWidth / 2;
                var items = new StackPanel();
                var logo = new Image { Source = PackImageCache.Get("pack://application:,,,/favicon.ico"), Width = m.AppIconSize / 2, Height = m.AppIconSize / 2 };
                items.Children.Add(new Border { Width = cell, Height = m.AppIconHeight / 2 + 1, Child = logo });
                foreach (string glyph in MenuGlyphs.Skip(1).Take(3))
                {
                    bool active = glyph == MenuGlyphs[1];
                    items.Children.Add(new Border
                    {
                        Width = cell,
                        Height = m.ButtonHeight / 2 + 1,
                        Background = active ? new SolidColorBrush(Color.FromArgb(0x38, Mint.R, Mint.G, Mint.B)) : Brushes.Transparent,
                        CornerRadius = new CornerRadius(3),
                        Child = Glyph(glyph, active ? Mint : TextCol, m.GlyphSize / 2),
                    });
                }
                var bar = Box(items, PanelBg, BorderCol, new Thickness(1), 4);
                children.Add(At(bar, left, 8));
                var label = Text(name, Colors.White, 10);
                label.Width = m.Thickness / 2 + 10;
                label.TextAlignment = TextAlignment.Center;
                children.Add(At(label, left - 5, 104));
                left += m.Thickness / 2 + 34;
            }
            return MiniScreen(MenuScreenHeight, children.ToArray());
        }

        /// <summary>배경색 목업: 같은 작은 창을 테마마다 하나씩 (색은 테마 파일에서 읽는다).</summary>
        private static FrameworkElement ThemeMock()
        {
            var children = new List<UIElement>();
            var themes = new[] { (ThemeService.Navy, "남색"), ("Charcoal", "차콜"), ("Black", "검정"), ("Brown", "갈색"), (ThemeService.GameWindow, "게임 창") };
            for (int i = 0; i < themes.Length; i++)
            {
                (string theme, string name) = themes[i];
                Color Pick(string key)
                {
                    Color color = ThemeService.GetColor(theme, key);
                    return Color.FromRgb(color.R, color.G, color.B); // 창 배경은 조금 비치는 색이라 그림에서는 꽉 채운다
                }

                var tile = Box(Text("3:33", Pick("OverlayAccentTextBrush"), 11, bold: true), Pick("OverlayTileBackgroundBrush"), Pick("OverlayTileBackgroundBrush"), new Thickness(6, 1, 6, 2));
                var lines = new StackPanel();
                lines.Children.Add(Text(name, Pick("TextBrush"), 11, bold: true));
                lines.Children.Add(tile);
                tile.Margin = new Thickness(0, 3, 0, 0);
                var window = Box(lines, Pick("OverlayWindowBackgroundBrush"), Pick("OverlayWindowBorderBrush"), new Thickness(7, 4, 7, 6), 6);
                window.Width = 58;
                children.Add(At(window, i % 3 * 62 + 6 + (i < 3 ? 0 : 31), i < 3 ? 6 : 62));
            }
            return MiniScreen(MenuScreenHeight, children.ToArray());
        }

        /// <summary>z-순서 목업: 게임 창과 오버레이 창의 앞뒤 관계.</summary>
        private static FrameworkElement ZOrderMock(bool overlayOnTop)
        {
            var game = Box(Text("게임 창", Colors.White), Color.FromRgb(0x3C, 0x41, 0x47), Color.FromRgb(0x5A, 0x60, 0x67), new Thickness(8, 4, 0, 0));
            (game.Width, game.Height) = (118, 56);
            ((TextBlock)game.Child).VerticalAlignment = VerticalAlignment.Top;
            var overlay = Box(Text("채팅 오버레이", Mint, 11, bold: true), PanelBg, Mint, new Thickness(8, 0, 0, 8));
            (overlay.Width, overlay.Height) = (104, 42);
            ((TextBlock)overlay.Child).VerticalAlignment = VerticalAlignment.Bottom;
            At(game, 50, 8);
            At(overlay, 8, 40);
            return overlayOnTop ? MiniScreen(92, game, overlay) : MiniScreen(92, overlay, game);
        }

        private static FrameworkElement MiniToast(string text, Color stripe, double left, double top)
        {
            var toast = new Border
            {
                Background = new SolidColorBrush(PanelBg),
                BorderBrush = new SolidColorBrush(stripe),
                BorderThickness = new Thickness(3, 0, 0, 0),
                CornerRadius = new CornerRadius(3),
                Padding = new Thickness(6, 2, 8, 3),
                Child = Text(text, TextCol, 10),
            };
            return At(toast, left, top);
        }

        private static FrameworkElement ToastPlacementMock(bool unified) => unified
            ? MiniScreen(96, MiniToast("외치기", ShoutCol, 50, 10), MiniToast("아이템 획득", Range5Col, 50, 33), MiniToast("필드 보스", Mint, 50, 56))
            : MiniScreen(96, MiniToast("외치기", ShoutCol, 8, 8), MiniToast("아이템 획득", Range5Col, 92, 36), MiniToast("필드 보스", Mint, 24, 68));

        /// <summary>색 동기화 사용법: 동기화를 끄면 색 버튼이 켜지고, 고른 색이 채팅에 적용된다.</summary>
        private static FrameworkElement SyncGuideMock(bool syncOn)
        {
            var swatch = new Border
            {
                Width = 24,
                Height = 14,
                Margin = new Thickness(7, 0, 0, 0),
                CornerRadius = new CornerRadius(3),
                Background = new SolidColorBrush(syncOn ? TrackOffCol : SkyCol),
                Opacity = syncOn ? 0.5 : 1.0,
            };
            return Panel(
                Row(Text("아이디", TextCol), Text("동기화", syncOn ? Mint : SubText, 11, syncOn), swatch),
                new Border { Height = 6 },
                Line(("벤야", syncOn ? NormalCol : SkyCol), (" : 어비스 가실 분?", NormalCol)));
        }

        /// <summary>외치기 탭을 고른 서브 채팅창.</summary>
        private static FrameworkElement CloneMock()
        {
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 4, 4, 0) };
            foreach (string name in new[] { "기본", "외치기", "시스템" })
            {
                bool active = name == "외치기";
                var tab = Box(Text(name, TextCol), active ? ActiveTabBg : ButtonBg, active ? Mint : TabBorderCol, new Thickness(6, 1, 6, 2));
                tab.Margin = new Thickness(2, 0, 2, 4);
                tabs.Children.Add(tab);
            }

            var lines = new StackPanel { Margin = new Thickness(PanelPadding, 5, PanelPadding, PanelPadding) };
            lines.Children.Add(Line(("훈장 50개 삽니다", ShoutCol)));
            lines.Children.Add(Line(("클럽원 모집합니다", ShoutCol)));

            var stack = new StackPanel();
            stack.Children.Add(tabs);
            stack.Children.Add(new Border { Height = 1, Background = new SolidColorBrush(BorderCol) });
            stack.Children.Add(lines);
            return Frame(stack);
        }

        /// <summary>UiLockService.BackdropWindow.CreateGridBrush와 같은 격자를 작은 화면에 맞춰 촘촘하게.</summary>
        private static DrawingBrush CreateUnlockGridBrush()
        {
            var line = Color.FromArgb(0x70, Mint.R, Mint.G, Mint.B);
            var pen = new Pen(new SolidColorBrush(line), 1);
            var drawing = new GeometryDrawing
            {
                Pen = pen,
                Geometry = new GeometryGroup
                {
                    Children =
                    {
                        new LineGeometry(new Point(0, 0), new Point(16, 0)),
                        new LineGeometry(new Point(0, 0), new Point(0, 16)),
                    }
                }
            };
            var brush = new DrawingBrush(drawing)
            {
                TileMode = TileMode.Tile,
                Viewport = new Rect(0, 0, 16, 16),
                ViewportUnits = BrushMappingMode.Absolute,
            };
            brush.Freeze();
            return brush;
        }

        private static void Save(string outDir, string fileName, FrameworkElement visual)
        {
            // 명시 폭이 기본 판 폭보다 큰 요소(달력 등 넓은 실제 창)는 그 폭으로 측정한다
            double measureWidth = !double.IsNaN(visual.Width) && visual.Width > _panelWidth ? visual.Width : _panelWidth;
            visual.Measure(new Size(measureWidth, double.PositiveInfinity));
            visual.Arrange(new Rect(visual.DesiredSize));
            visual.UpdateLayout();

            // 2배 DPI로 렌더 — 배율이 높은 모니터에서도 선명하다
            const double scale = 2.0;
            var bitmap = new RenderTargetBitmap(
                (int)Math.Ceiling(visual.ActualWidth * scale),
                (int)Math.Ceiling(visual.ActualHeight * scale),
                96 * scale,
                96 * scale,
                PixelFormats.Pbgra32);
            bitmap.Render(visual);

            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var stream = File.Create(Path.Combine(outDir, fileName));
            encoder.Save(stream);
        }
    }
}
