using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views.Unlock
{
    /// <summary>
    /// 잠금 해제 모드의 창 목록. 지금 떠 있는 창을 이름으로 보여 주고,
    ///  - 줄을 누르면 그 창을 보이게 하고 선택한다 (다른 창 밑에 깔렸거나 화면 밖으로 나간 창도 잡을 수 있다)
    ///  - 선택된 줄을 한 번 더 누르면 그 창을 배치하는 동안만 숨긴다 (설정은 바뀌지 않고, 잠그면 전부 다시 보인다)
    /// 메뉴바 옆에 뜬다 — 세로 메뉴바면 오른쪽, 가로 메뉴바면 아래쪽. 머리 부분을 끌어 옮길 수 있다 (잠금 해제 동안만).
    /// </summary>
    internal sealed class WindowListWindow : Window
    {
        private const double PanelWidth = 228;
        private const double DefaultMargin = 12;
        /// <summary>메뉴바와의 간격.</summary>
        private const double MenuBarGap = 6;

        private const string VisibleGlyph = "\uE7B3";
        private const string HiddenGlyph = "\uED1A";
        private static readonly FontFamily IconFont = new("Segoe MDL2 Assets");

        private readonly TextBlock _title;
        private readonly StackPanel _rows;
        private readonly DispatcherTimer _refreshTimer;
        private MenuWindow? _menuBar;
        // 끌어 옮긴 뒤에는 메뉴바를 따라가지 않는다 (다음에 잠금 해제할 때는 다시 메뉴바 옆에 뜬다)
        private bool _movedByUser;
        // 목록 내용이 그대로면 줄을 다시 만들지 않는다 (마우스를 올려 둔 줄이 깜빡이지 않게)
        private string _signature = "\0";

        public WindowListWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            AltTabVisibility.Hide(this);
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.Manual;
            Width = PanelWidth;
            SizeToContent = SizeToContent.Height;

            _title = new TextBlock
            {
                FontSize = 14,
                FontWeight = FontWeights.Bold,
                VerticalAlignment = VerticalAlignment.Center,
            }.Themed(TextBlock.ForegroundProperty, UnlockWindowStyle.Text);
            var header = new Border
            {
                // 배경이 없으면 글자 밖을 잡아 끌 수 없다
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0, 0, 0, 1),
                Padding = new Thickness(12, 8, 12, 8),
                Cursor = Cursors.SizeAll,
                ToolTip = "끌어서 옮기기",
                Child = _title,
            }.Themed(Border.BorderBrushProperty, UnlockWindowStyle.Border);
            header.MouseLeftButtonDown += Header_MouseLeftButtonDown;

            Button showAll = CreateButton("전체 보이기");
            showAll.Click += (_, _) =>
            {
                Service.SetAllListedHidden(false);
                Refresh();
            };
            Button hideAll = CreateButton("전체 숨기기");
            showAll.Margin = new Thickness(0, 0, 3, 0);
            hideAll.Margin = new Thickness(3, 0, 0, 0);
            hideAll.Click += (_, _) =>
            {
                Service.SetAllListedHidden(true);
                Refresh();
            };
            var buttons = new UniformGrid
            {
                Columns = 2,
                Margin = new Thickness(10, 9, 10, 7),
                Children = { showAll, hideAll },
            };

            _rows = new StackPanel { Margin = new Thickness(10, 0, 10, 0) };
            var scroll = new ScrollViewer
            {
                Content = _rows,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                // 창이 많아도 화면을 넘지 않게
                MaxHeight = Math.Max(160, SystemParameters.PrimaryScreenHeight * 0.6),
                Focusable = false,
            };
            scroll.SetResourceReference(StyleProperty, "OverlayScrollViewerStyle");

            var hint = new TextBlock
            {
                Text = "누르면 그 창을 보이게 하고 선택합니다. 선택된 줄을 한 번 더 누르면 배치하는 동안만 숨깁니다.",
                FontSize = 11,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(12, 8, 12, 10),
            }.Themed(TextBlock.ForegroundProperty, UnlockWindowStyle.SubText);

            Content = new Border
            {
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(OverlayChrome.PanelRadius),
                SnapsToDevicePixels = true,
                Child = new StackPanel { Children = { header, buttons, scroll, OverlayChrome.MakeDivider(new Thickness(10, 6, 10, 0)), hint } },
            }.Themed(Border.BackgroundProperty, UnlockWindowStyle.Panel).Themed(Border.BorderBrushProperty, UnlockWindowStyle.Border);

            PositionNextToMenuBar();

            // 창이 새로 뜨거나 닫히는 것을 따라가고, 숨겨 둔 종류의 창이 다시 만들어지면 그것도 가린다
            _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            _refreshTimer.Tick += (_, _) =>
            {
                Service.ApplyHiddenState();
                Refresh();
            };

            Loaded += (_, _) =>
            {
                Service.SelectionChanged += Refresh;
                Refresh();
                _refreshTimer.Start();

                // 메뉴바를 옮기거나 가로·세로를 바꾸면 따라간다
                _menuBar = FindMenuBar();
                if (_menuBar != null)
                {
                    _menuBar.LocationChanged += MenuBar_BoundsChanged;
                    _menuBar.SizeChanged += MenuBar_SizeChanged;
                }
                PositionNextToMenuBar();
            };
            // 줄 수에 따라 높이가 바뀌면 자리를 다시 잡는다 (화면 아래로 넘치지 않게)
            SizeChanged += (_, _) => PositionNextToMenuBar();
            Closed += (_, _) =>
            {
                _refreshTimer.Stop();
                Service.SelectionChanged -= Refresh;
                if (_menuBar != null)
                {
                    _menuBar.LocationChanged -= MenuBar_BoundsChanged;
                    _menuBar.SizeChanged -= MenuBar_SizeChanged;
                    _menuBar = null;
                }
            };

            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape)
                    Service.Set(false);
            };
        }

        private static UiLockService Service => AppServices.Get<UiLockService>();

        /// <summary>목록을 지금 상태로 맞춘다. 내용이 그대로면 아무것도 하지 않는다.</summary>
        internal void Refresh()
        {
            IReadOnlyList<UiLockService.ListedWindow> rows = Service.GetListedWindows();
            string signature = string.Join("\n", rows.Select(row => $"{row.Key}|{row.Name}|{row.IsHidden}|{row.IsSelected}"));
            if (signature == _signature)
                return;
            _signature = signature;

            int shown = rows.Count(row => !row.IsHidden);
            _title.Text = shown == rows.Count ? $"창 목록 ({rows.Count})" : $"창 목록 ({shown}/{rows.Count})";

            _rows.Children.Clear();
            foreach (UiLockService.ListedWindow row in rows)
                _rows.Children.Add(CreateRow(row));

            if (rows.Count == 0)
            {
                _rows.Children.Add(new TextBlock
                {
                    Text = "떠 있는 창이 없습니다",
                    FontSize = 12,
                    Margin = new Thickness(4, 4, 4, 4),
                }.Themed(TextBlock.ForegroundProperty, UnlockWindowStyle.SubText));
            }
        }

        /// <summary>
        /// 목록의 한 줄. 줄 전체가 하나의 누름 대상이다: 누르면 그 창을 보이게 하고 선택하며,
        /// 이미 선택된 줄을 한 번 더 누르면 배치하는 동안 숨긴다. 눈 그림은 보이는지만 나타낸다.
        /// </summary>
        private FrameworkElement CreateRow(UiLockService.ListedWindow row)
        {
            var eye = new TextBlock
            {
                Text = row.IsHidden ? HiddenGlyph : VisibleGlyph,
                FontFamily = IconFont,
                FontSize = 13,
                Margin = new Thickness(8, 1, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            }.Themed(TextBlock.ForegroundProperty, row.IsSelected ? UnlockWindowStyle.Accent : row.IsHidden ? UnlockWindowStyle.SubText : UnlockWindowStyle.Label);

            var name = new TextBlock
            {
                Text = row.Name,
                FontSize = 12.5,
                FontWeight = row.IsSelected ? FontWeights.Bold : FontWeights.Normal,
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center,
            }.Themed(TextBlock.ForegroundProperty, row.IsHidden ? UnlockWindowStyle.SubText : UnlockWindowStyle.Text);

            var content = new DockPanel();
            DockPanel.SetDock(eye, Dock.Right);
            content.Children.Add(eye);
            content.Children.Add(name);

            var host = new Border
            {
                Background = Brushes.Transparent,
                BorderBrush = Brushes.Transparent,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(5),
                Height = 28,
                Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(0, 0, 0, 2),
                Cursor = Cursors.Hand,
                Tag = row.Key,
                ToolTip = row.IsHidden ? $"{row.Name} — 눌러서 다시 보이고 선택"
                    : row.IsSelected ? $"{row.Name} — 한 번 더 누르면 배치하는 동안 숨김"
                    : $"{row.Name} — 눌러서 선택",
                Child = content,
            };
            if (row.IsSelected)
            {
                host.Themed(Border.BackgroundProperty, UnlockWindowStyle.RowSelected).Themed(Border.BorderBrushProperty, UnlockWindowStyle.Accent);
            }
            else
            {
                host.MouseEnter += (_, _) => host.Themed(Border.BackgroundProperty, UnlockWindowStyle.RowHover);
                host.MouseLeave += (_, _) => host.Background = Brushes.Transparent;
            }
            host.MouseLeftButtonDown += (_, e) =>
            {
                Service.ToggleListed(row.Key);
                Refresh();
                e.Handled = true;
            };
            return host;
        }

        private static Button CreateButton(string text)
        {
            var button = new Button { Content = text, Height = 26, Padding = new Thickness(0), Focusable = false };
            button.SetResourceReference(StyleProperty, "OverlayChipButtonStyle");
            return button;
        }

        #region 자리 (메뉴바 옆, 끌어 옮기기)

        private void Header_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState != MouseButtonState.Pressed)
                return;

            try
            {
                DragMove();
            }
            catch (InvalidOperationException)
            {
                // DragMove는 왼쪽 버튼을 누르고 있는 동안에만 된다
            }

            _movedByUser = true;
            var (left, top) = ScreenBoundsHelper.ClampToVirtualScreen(Left, Top, ActualWidth, ActualHeight);
            Left = left;
            Top = top;
            e.Handled = true;
        }

        private void MenuBar_BoundsChanged(object? sender, EventArgs e) => PositionNextToMenuBar();

        private void MenuBar_SizeChanged(object sender, SizeChangedEventArgs e) => PositionNextToMenuBar();

        private static MenuWindow? FindMenuBar()
            => Application.Current?.Windows.OfType<MenuWindow>().FirstOrDefault(window => window.IsVisible && window.ActualWidth > 0);

        /// <summary>메뉴바 옆에 놓는다. 메뉴바가 없으면 주 모니터 왼쪽 위.</summary>
        private void PositionNextToMenuBar()
        {
            if (_movedByUser)
                return;

            MenuWindow? menu = _menuBar ?? FindMenuBar();
            if (menu == null)
            {
                Left = DefaultMargin;
                Top = DefaultMargin;
                return;
            }

            var menuBounds = new Rect(menu.Left, menu.Top, menu.ActualWidth, menu.ActualHeight);
            bool horizontal = ToastPresentationHelper.FindSharedSettings()?.MenuWindowHorizontal ?? menuBounds.Width > menuBounds.Height;
            var size = new Size(ActualWidth > 0 ? ActualWidth : PanelWidth, ActualHeight > 0 ? ActualHeight : 200);
            Point place = PlaceNextToMenuBar(menuBounds, horizontal, size, FindScreen(menuBounds));
            Left = place.X;
            Top = place.Y;
        }

        /// <summary>메뉴바가 놓인 모니터의 작업 영역. 못 찾으면 화면 전체.</summary>
        private static Rect FindScreen(Rect menuBounds)
        {
            var center = new Point(menuBounds.Left + menuBounds.Width / 2, menuBounds.Top + menuBounds.Height / 2);
            foreach (Rect area in ScreenBoundsHelper.GetMonitorWorkAreas())
            {
                if (area.Contains(center))
                    return area;
            }
            return ScreenBoundsHelper.GetVirtualDesktop();
        }

        /// <summary>
        /// 메뉴바 옆의 목록 자리. 세로 메뉴바면 오른쪽에(자리가 없으면 왼쪽), 가로 메뉴바면 아래쪽에(자리가 없으면 위쪽),
        /// 메뉴바와 같은 줄에 맞춰 놓는다. 화면 밖으로 나가지 않게 마지막에 한 번 더 보정한다.
        /// </summary>
        internal static Point PlaceNextToMenuBar(Rect menu, bool horizontal, Size list, Rect screen)
        {
            double left;
            double top;
            if (horizontal)
            {
                left = menu.Left;
                top = menu.Bottom + MenuBarGap;
                if (top + list.Height > screen.Bottom && menu.Top - MenuBarGap - list.Height >= screen.Top)
                    top = menu.Top - MenuBarGap - list.Height;
            }
            else
            {
                left = menu.Right + MenuBarGap;
                top = menu.Top;
                if (left + list.Width > screen.Right && menu.Left - MenuBarGap - list.Width >= screen.Left)
                    left = menu.Left - MenuBarGap - list.Width;
            }

            left = Math.Max(screen.Left, Math.Min(left, screen.Right - list.Width));
            top = Math.Max(screen.Top, Math.Min(top, screen.Bottom - list.Height));
            return new Point(left, top);
        }

        #endregion
    }
}
