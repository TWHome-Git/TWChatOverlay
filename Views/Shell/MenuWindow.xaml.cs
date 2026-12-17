using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    public partial class MenuWindow : Window
    {
        /// <summary>지금 크기 설정의 치수.</summary>
        private Models.MenuBarMetrics _metrics = Models.MenuBarMetrics.Get(null);
        /// <summary>메뉴 바의 두께 (세로형은 폭, 가로형은 높이).</summary>
        private double BarThickness => _metrics.Thickness;
        /// <summary>이름까지 보일 때의 폭 (세로형).</summary>
        private double NamesBarWidth => _metrics.NamesWidth;
        private const int NameToolTipDelayMs = 700;
        private readonly System.Windows.Threading.DispatcherTimer _namesHideTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
        private bool _namesShown;
        /// <summary>화면 오른쪽 끝에서 이름을 펼치느라 왼쪽으로 옮긴 거리. 저장하는 위치에는 넣지 않는다.</summary>
        private double _expandShift;
        private Button? _activeSubmenuButton;
        private readonly System.Windows.Threading.DispatcherTimer _menuAutoHideTimer;
        private bool _isPinned; // 아이콘 클릭으로 고정 — 자동 접힘 없이 상시 표시
        private MainWindow? _subscribedMainWindow;
        private readonly TrayIconService _notifyIcon;
        private static ShoutReplayWindow? _shoutReplayWindow;
        private static MemoOverlayWindow? _memoWindow;

        public MenuWindow()
        {
            InitializeComponent();
            WindowFontService.Apply(this);
            SetUpNameToolTips();
            _notifyIcon = CreateNotifyIcon();
            LocationChanged += MenuWindow_LocationChanged;

            // 채팅창 탭과 같은 방식: 마우스가 올라오면 펼치고, 벗어난 채 3초가 지나면 접는다
            _menuAutoHideTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _menuAutoHideTimer.Tick += (_, _) => CollapseMenuBody();
            MouseEnter += (_, _) =>
            {
                ExpandMenuBodyTemporarily();
                _namesHideTimer.Stop();
                SetNamesShown(true);
            };
            MouseLeave += (_, _) => _namesHideTimer.Start();
            _namesHideTimer.Tick += (_, _) =>
            {
                _namesHideTimer.Stop();
                if (!IsMouseOver)
                    SetNamesShown(false);
            };
            MouseMove += (_, _) => ExpandMenuBodyTemporarily();
            ExpandMenuBodyTemporarily();

            try
            {
                var settings = GetSharedSettings();
                if (settings.MenuWindowLeft.HasValue && settings.MenuWindowTop.HasValue)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual;
                    WindowPlacement.ApplyStored(this, settings.MenuWindowLeft, settings.MenuWindowTop);
                }

                ApplyBarLayout(settings);
                ApplyPinned(settings.MenuWindowPinned, persist: false);
                Loaded += (_, _) => PullInsideScreen();
                settings.PropertyChanged += SharedSettings_PropertyChanged;
            }
            catch (Exception ex) { AppLogger.Warn("Failed to restore menu window position.", ex); }

            try
            {
                var main = Application.Current.Windows.OfType<MainWindow>().FirstOrDefault();
                if (main != null)
                {
                    _subscribedMainWindow = main;
                    try { main.OverlayVisibilityChanged += Main_OverlayVisibilityChanged; } catch { }
                    try { main.DailyWeeklyVisibilityChanged += Main_DailyWeeklyVisibilityChanged; } catch { }
                    try { main.ItemCalendarVisibilityChanged += Main_ItemCalendarVisibilityChanged; } catch { }
                    try { SetButtonActive(BtnChat, main.IsOverlayVisible); } catch { }
                    try { SetButtonActive(BtnDailyWeekly, main.IsDailyWeeklyVisible); } catch { }
                    try { SetButtonActive(BtnCalendar, main.IsItemCalendarVisible); } catch { }
                }
            }
            catch (Exception ex) { AppLogger.Warn("Failed to subscribe menu window to main window state.", ex); }

            AppServices.Get<UiLockService>().UnlockChanged += OnUnlockChanged;
            AppServices.Get<TrayAllWindowsService>().TrayStateChanged += OnTrayStateChanged;
            // 던전 타이머 기록 창이 열려 있으면 버튼을 켜진 상태로 표시
            AppServices.Get<ContentTimerService>().WindowVisibilityChanged += visible =>
            {
                try { Dispatcher.Invoke(() => SetButtonActive(BtnTimer, visible)); } catch { }
            };
            // 사냥 기록 창도 같은 방식으로 버튼 상태를 맞춘다
            ExpHuntRecordWindow.VisibilityChanged += visible =>
            {
                try { Dispatcher.Invoke(() => SetButtonActive(BtnHuntRecord, visible)); } catch { }
            };
            WeeklyStatsWindow.VisibilityChanged += visible => SetButtonActive(BtnWeeklyStats, visible);
            ApplyMinimizeHighlight(AppServices.Get<TrayAllWindowsService>().IsTrayed);
            AppLogger.Info("Menu window initialized.");
        }

        /// <summary>
        /// 메뉴 바와 메뉴 바가 여는 창(메모, 외치기 다시보기)을 설정에 저장된 위치로 옮긴다.
        /// 설정 전체 교체(프로필 불러오기) 뒤에 쓴다.
        /// </summary>
        public void ApplyStoredPosition()
        {
            try
            {
                var settings = GetSharedSettings();
                WindowPlacement.ApplyStored(this, settings.MenuWindowLeft, settings.MenuWindowTop);
                PullInsideScreen();
            }
            catch (Exception ex) { AppLogger.Warn("Failed to apply stored menu window position.", ex); }

            try
            {
                var settings = GetSharedSettings();
                if (_memoWindow?.IsLoaded == true)
                    _memoWindow.ApplyStoredBounds(settings);
                if (_shoutReplayWindow?.IsLoaded == true)
                    _shoutReplayWindow.ApplyStoredBounds(settings);
            }
            catch (Exception ex) { AppLogger.Warn("Failed to apply stored positions of menu-owned windows.", ex); }
        }

        private void MenuWindow_LocationChanged(object? sender, EventArgs e)
        {
            try
            {
                PersistMenuWindowPosition();
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to persist menu window position after move.", ex);
            }
        }

        private void Main_OverlayVisibilityChanged(object? sender, bool isVisible)
        {
            try { SetButtonActive(BtnChat, isVisible); } catch { }
        }

        private void Main_DailyWeeklyVisibilityChanged(object? sender, bool isVisible)
        {
            try { SetButtonActive(BtnDailyWeekly, isVisible); } catch { }
        }

        private void Main_ItemCalendarVisibilityChanged(object? sender, bool isVisible)
        {
            try { SetButtonActive(BtnCalendar, isVisible); } catch { }
        }

        /// <summary>잠금 해제 상태에 맞춰 자물쇠 아이콘(잠김 E72E / 열림 E785)과 하이라이트를 갱신한다.</summary>
        private void OnUnlockChanged(bool unlocked)
        {
            try
            {
                Dispatcher.Invoke(() =>
                {
                    BtnUnlock.Content = unlocked ? "\uE785" : "\uE72E";
                    SetButtonActive(BtnUnlock, unlocked);
                });
            }
            catch { }
        }

        private void SharedSettings_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            // 이름이 비어 있으면 설정이 통째로 바뀐 것(프로필 불러오기·초기화)이므로 함께 다시 적용한다.
            bool allChanged = string.IsNullOrEmpty(e.PropertyName);
            bool sizeChanged = e.PropertyName == nameof(Models.ChatSettings.MenuBarSize);
            if (!allChanged && !sizeChanged &&
                e.PropertyName != nameof(Models.ChatSettings.MenuWindowHorizontal))
                return;

            try
            {
                Dispatcher.Invoke(() =>
                {
                    ApplyBarLayout(GetSharedSettings());
                    // 통째로 바뀐 때는 아직 옛 자리다. 여기서 당기면 옛 자리가 새 설정에 저장되므로 ApplyStoredPosition이 한다.
                    if (!sizeChanged)
                        return;
                    ExpandMenuBodyTemporarily(); // 접혀 있어도 바뀐 크기가 보이게
                    PullInsideScreen();
                });
            }
            catch (Exception ex) { AppLogger.Warn("Failed to apply menu bar layout.", ex); }
        }

        /// <summary>설정의 크기와 방향을 메뉴 바에 적용한다.</summary>
        private void ApplyBarLayout(Models.ChatSettings settings)
        {
            SetNamesShown(false); // 펼친 폭은 크기마다 다르다. 마우스가 올라가 있으면 ApplyMenuOrientation이 다시 펼친다
            ApplyMetrics(Models.MenuBarMetrics.Get(settings.MenuBarSize));
            ApplyMenuOrientation(settings.MenuWindowHorizontal);
        }

        private void ApplyMetrics(Models.MenuBarMetrics metrics)
        {
            _metrics = metrics;
            Resources["MenuButtonHeight"] = metrics.ButtonHeight;
            Resources["MenuGlyphCellWidth"] = metrics.GlyphCellWidth;
            Resources["MenuGlyphSize"] = metrics.GlyphSize;
            Resources["MenuSmallGlyphSize"] = metrics.SmallGlyphSize;
            Resources["MenuNameSize"] = metrics.NameSize;

            AppIconArea.Height = metrics.AppIconHeight;
            AppIconImage.Width = AppIconImage.Height = metrics.AppIconSize;
            // 테두리가 버튼보다 양쪽 0.5씩 두꺼워 칸이 1 좁다. 남는 1은 오른쪽에 둔다 (글자가 흐려지지 않게 정수로)
            double side = metrics.GlyphCellWidth - 1 - metrics.AppIconSize;
            AppIconImage.Margin = new Thickness(Math.Floor(side / 2), 0, Math.Ceiling(side / 2), 0);
            LogReadIndicator.LayoutTransform = new ScaleTransform(metrics.Scale, metrics.Scale);
        }

        /// <summary>
        /// 크기 설정 때문에 화면 밖으로 나간 만큼만 안으로 당긴다.
        /// '작게'였어도 밖이었을 자리는 사용자가 일부러 둔 것일 수 있어 건드리지 않는다.
        /// </summary>
        private void PullInsideScreen()
        {
            if (!IsLoaded || _namesShown)
                return;

            UpdateLayout();
            if (FindWorkArea() is not Rect area)
                return;

            double left = Pull(Left, ActualWidth, area.Right);
            double top = Pull(Top, ActualHeight, area.Bottom);
            if (left != Left) Left = left;
            if (top != Top) Top = top;

            double Pull(double start, double length, double edge)
            {
                double over = start + length - edge;
                double grown = Math.Ceiling(length * _metrics.GrownShare);
                return over > 0 && over <= grown ? start - over : start;
            }
        }

        /// <summary>메뉴 바를 세로형/가로형으로 전환한다.</summary>
        private void ApplyMenuOrientation(bool horizontal)
        {
            if (RootPanel == null || MenuBody == null) return;

            // 양축 SizeToContent는 WindowStyle=None+DPI 조합에서 크기를 잘못 계산하므로
            // 방향별로 한 축만 자동, 다른 축은 고정한다
            if (horizontal)
            {
                SizeToContent = SizeToContent.Width;
                Height = BarThickness;
                Width = double.NaN;
            }
            else
            {
                SizeToContent = SizeToContent.Height;
                Width = BarThickness;
                Height = double.NaN;
            }

            RootPanel.Orientation = horizontal ? Orientation.Horizontal : Orientation.Vertical;
            RootPanel.Margin = horizontal ? new Thickness(2, 0, 2, 0) : new Thickness(0, 2, 0, 2);
            MenuBody.Orientation = RootPanel.Orientation;
            foreach (FrameworkElement item in MenuButtons.Append<FrameworkElement>(AppIconArea))
            {
                item.Margin = horizontal ? new Thickness(1, 2, 1, 2) : new Thickness(2, 1, 2, 1);
                item.Width = horizontal ? _metrics.CellWidth : double.NaN;
                // 세로형은 올리면 이름이 펼쳐지므로 설명은 보통 속도로, 가로형은 설명이 이름을 대신하므로 바로
                ToolTipService.SetInitialShowDelay(item, horizontal ? 0 : NameToolTipDelayMs);
                if (item.ToolTip is ToolTip tip)
                    tip.Placement = horizontal ? PlacementMode.Bottom : PlacementMode.Right;
            }
            double inset = Math.Round(7 * _metrics.Scale), gap = Math.Round(3 * _metrics.Scale);
            foreach (Border separator in MenuBody.Children.OfType<Border>())
            {
                separator.Width = horizontal ? 1 : double.NaN;
                separator.Height = horizontal ? double.NaN : 1;
                separator.Margin = horizontal ? new Thickness(gap, inset, gap, inset) : new Thickness(inset, gap, inset, gap);
            }

            SetNamesShown(IsMouseOver);
        }

        private IEnumerable<Button> MenuButtons => MenuBody.Children.OfType<Button>();

        /// <summary>버튼 설명을 메뉴 바 모양의 풍선으로 바꾼다 (설명이 없는 버튼은 그대로 둔다).</summary>
        private void SetUpNameToolTips()
        {
            var style = (Style)FindResource("MenuNameToolTipStyle");
            foreach (FrameworkElement item in MenuButtons.Append<FrameworkElement>(AppIconArea))
            {
                if (item.ToolTip is not string name)
                    continue;
                var toolTip = new ToolTip { Content = name, Style = style, HorizontalOffset = 4, FontFamily = FontFamily };
                WindowFontService.FollowHinting(toolTip);
                item.ToolTip = toolTip;
                ToolTipService.SetBetweenShowDelay(item, 0);
                ToolTipService.SetShowDuration(item, 10000);
            }
        }

        /// <summary>
        /// 세로형 메뉴 바를 이름까지 보이는 폭으로 넓히거나 아이콘만 보이는 폭으로 되돌린다.
        /// 오른쪽에 자리가 없으면 넓히는 동안만 왼쪽으로 옮긴다 (<see cref="_expandShift"/>). 가로형은 늘 아이콘만 보인다.
        /// </summary>
        private void SetNamesShown(bool shown)
        {
            bool vertical = RootPanel.Orientation == Orientation.Vertical;
            shown &= vertical;
            if (!shown)
                _namesHideTimer.Stop();
            if (shown == _namesShown)
                return;

            _namesShown = shown;
            Resources["MenuNameVisibility"] = shown ? Visibility.Visible : Visibility.Collapsed;

            if (shown)
            {
                double shift = OverflowRight(NamesBarWidth);
                if (shift > 0)
                {
                    _expandShift = shift;
                    Left -= shift;
                }
                Width = NamesBarWidth;
                return;
            }

            if (vertical)
                Width = BarThickness;
            double restore = _expandShift;
            _expandShift = 0;
            if (restore > 0)
                Left += restore;
        }

        /// <summary>지금 자리에서 폭을 넓히면 그 모니터의 오른쪽 끝을 얼마나 넘는지.</summary>
        private double OverflowRight(double width)
            => FindWorkArea() is Rect area ? Math.Max(0, Left + width - area.Right) : 0;

        /// <summary>메뉴 바의 앱 아이콘이 놓인 모니터의 작업 영역.</summary>
        private Rect? FindWorkArea()
        {
            double center = Left + BarThickness / 2;
            foreach (Rect area in ScreenBoundsHelper.GetMonitorWorkAreas())
            {
                if (center >= area.Left && center < area.Right && Top < area.Bottom && Top + BarThickness > area.Top)
                    return area;
            }
            return null;
        }

        /// <summary>메뉴 몸통을 펼치고 자동 접힘 타이머를 다시 건다.</summary>
        private void ExpandMenuBodyTemporarily()
        {
            if (MenuBody == null) return;

            MenuBody.Visibility = Visibility.Visible;
            _menuAutoHideTimer.Stop();
            _menuAutoHideTimer.Start();
        }

        /// <summary>마우스가 벗어난 상태면 메뉴 몸통을 접는다. 아직 올라가 있으면 타이머만 연장.</summary>
        private void CollapseMenuBody()
        {
            if (_isPinned)
            {
                _menuAutoHideTimer.Stop();
                return;
            }

            if (IsMouseOver)
            {
                _menuAutoHideTimer.Stop();
                _menuAutoHideTimer.Start();
                return;
            }

            _menuAutoHideTimer.Stop();
            if (MenuBody != null)
                MenuBody.Visibility = Visibility.Collapsed;
        }

        /// <summary>접힌 상태에서도 아이콘을 잡고 끌면 메뉴 바를 옮길 수 있다.</summary>
        private void AppIcon_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            double startLeft = Left, startTop = Top;
            try
            {
                DragMove();
            }
            catch { }

            // 창이 움직이지 않았으면 드래그가 아니라 클릭 → 고정 토글
            bool moved = Math.Abs(Left - startLeft) > 0.5 || Math.Abs(Top - startTop) > 0.5;
            if (!moved)
            {
                ApplyPinned(!_isPinned, persist: true);
                return;
            }

            // 끌어 놓은 자리가 새 기준 자리다
            _expandShift = 0;
            PersistMenuWindowPosition();
        }

        /// <summary>고정 상태를 적용한다. 고정되면 아이콘 테두리가 강조되고 메뉴가 상시 표시된다.</summary>
        private void ApplyPinned(bool pinned, bool persist)
        {
            _isPinned = pinned;

            if (AppIconArea != null)
            {
                // 고정 표시: 앱 아이콘에 민트 테두리
                if (pinned)
                    AppIconArea.SetResourceReference(Border.BorderBrushProperty, "OverlayAccentBorderBrush");
                else
                    AppIconArea.BorderBrush = Brushes.Transparent;
            }

            if (pinned)
            {
                _menuAutoHideTimer.Stop();
                if (MenuBody != null)
                    MenuBody.Visibility = Visibility.Visible;
            }
            else
            {
                ExpandMenuBodyTemporarily(); // 해제 직후부터 자동 접힘 카운트 시작
            }

            if (!persist) return;
            try
            {
                var settings = GetSharedSettings();
                settings.MenuWindowPinned = pinned;
                ConfigService.SaveDeferred(settings);
            }
            catch (Exception ex) { AppLogger.Warn("Failed to persist menu pin state.", ex); }
        }

        protected override void OnClosed(System.EventArgs e)
        {
            try { _menuAutoHideTimer.Stop(); _namesHideTimer.Stop(); } catch { }
            try { GetSharedSettings().PropertyChanged -= SharedSettings_PropertyChanged; } catch { }
            try { AppServices.Get<TrayAllWindowsService>().TrayStateChanged -= OnTrayStateChanged; } catch { }
            try
            {
                _notifyIcon.Dispose();
            }
            catch { }

            base.OnClosed(e);
            try
            {
                try
                {
                    AppServices.Get<UiLockService>().UnlockChanged -= OnUnlockChanged;
                    if (_subscribedMainWindow != null)
                    {
                        _subscribedMainWindow.OverlayVisibilityChanged -= Main_OverlayVisibilityChanged;
                        _subscribedMainWindow.DailyWeeklyVisibilityChanged -= Main_DailyWeeklyVisibilityChanged;
                        _subscribedMainWindow.ItemCalendarVisibilityChanged -= Main_ItemCalendarVisibilityChanged;
                    }
                }
                catch { }
                PersistMenuWindowPosition();
            }
            catch { }

            // 메뉴 바는 앱의 진입점 — 외부(Alt+F4·작업 표시줄 닫기 등)에서 닫히면
            // 트레이 아이콘까지 사라져 제어 수단 없는 프로세스만 남으므로 앱 전체를 종료한다.
            // (정상 종료 경로에서는 이미 Shutdown이 시작된 상태라 아무것도 하지 않는다)
            try
            {
                var app = Application.Current;
                if (app != null && !app.Dispatcher.HasShutdownStarted)
                {
                    AppLogger.Info("Menu window was closed externally. Shutting down application.");
                    AppServices.Get<ChatWindowHub>().BeginShutdown();
                    app.Shutdown();
                }
            }
            catch { }
        }

        private static Models.ChatSettings GetSharedSettings() => AppServices.Get<Models.ChatSettings>();

        private static MainWindow? GetMainWindow()
        {
            try
            {
                return Application.Current.Windows.OfType<MainWindow>().FirstOrDefault();
            }
            catch
            {
                return null;
            }
        }

        private void OpenChild_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not Button btn)
            {
                AppLogger.Warn("OpenChild_Click received a non-button sender.");
                return;
            }

            AppLogger.Info($"Menu action requested: {btn.Name}.");

            switch (btn.Name)
            {
                case "BtnWebDb":
                    OpenTwPage();
                    break;
                case "BtnUnlock":
                    AppServices.Get<UiLockService>().Toggle();
                    break;
                case "BtnChat":
                    OpenChat();
                    break;
                case "BtnDailyWeekly":
                    try
                    {
                        foreach (Window w in Application.Current.Windows)
                        {
                            if (w is MainWindow mainWindow)
                            {
                                try
                                {
                                    mainWindow.ToggleDailyWeeklyContentWindow();
                                }
                                catch { }
                                return;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        try { DialogService.Show($"DailyWeekly 창을 열 수 없습니다:\n{ex.Message}", "오류", MessageBoxButton.OK, MessageBoxImage.Error); } catch { }
                    }
                    break;
                case "BtnWeeklyStats":
                    WeeklyStatsWindow.Toggle(GetSharedSettings());
                    break;
                case "BtnCalendar":
                    try
                    {
                        foreach (Window w in Application.Current.Windows)
                        {
                            if (w is MainWindow mainWindow)
                            {
                                try
                                {
                                    mainWindow.ToggleItemCalendarWindow();
                                }
                                catch { }
                                return;
                            }
                        }
                    }
                    catch (Exception ex)
                    {
                        try { DialogService.Show($"달력 창을 열 수 없습니다:\n{ex.Message}", "오류", MessageBoxButton.OK, MessageBoxImage.Error); } catch { }
                    }
                    break;
                case "BtnShoutReplay":
                    OpenShoutReplay();
                    break;
                case "BtnMemo":
                    OpenMemo();
                    break;
                case "BtnTimer":
                    AppServices.Get<ContentTimerService>().ToggleManualWindow(GetSharedSettings());
                    break;
                case "BtnHuntRecord":
                    ExpHuntRecordWindow.Toggle(AppServices.Get<ExpHuntSessionService>(), GetSharedSettings());
                    break;
                case "BtnSettings":
                    OpenSettings();
                    break;
                case "BtnExit":
                    AppLogger.Warn("Exit requested from menu window.");
                    AppServices.Get<ChatWindowHub>().BeginShutdown();
                    Application.Current.Shutdown();
                    break;
                default:
                    AppLogger.Warn($"Unknown menu button '{btn.Name}'.");
                    break;
            }
        }

        /// <summary>
        /// 에타 순위/장비 DB/계산기/시뮬레이터는 웹 홈페이지(TWPage)로 통합되었습니다.
        /// 기본 브라우저로 홈페이지를 엽니다.
        /// </summary>
        private static void OpenTwPage()
        {
            try
            {
                System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                {
                    FileName = Services.RemoteEndpoints.TwPageUrl,
                    UseShellExecute = true
                });
                AppLogger.Info("Opened TWPage in default browser.");
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to open TWPage in browser.", ex);
                try { DialogService.Show($"홈페이지를 열 수 없습니다:\n{Services.RemoteEndpoints.TwPageUrl}", "오류", MessageBoxButton.OK, MessageBoxImage.Error); } catch { }
            }
        }


        private void OpenChat()
        {
            try
            {
                foreach (Window w in Application.Current.Windows)
                {
                    if (w is MainWindow main)
                    {
                        try { main.ToggleOverlayVisibility(); }
                        catch (Exception ex) { AppLogger.Warn("Failed to toggle chat overlay from menu.", ex); }
                        return;
                    }
                }
            }
            catch (Exception ex) { AppLogger.Warn("Failed to find main window for chat toggle.", ex); }
        }


        private void OpenShoutReplay()
        {
            if (_shoutReplayWindow != null && _shoutReplayWindow.IsLoaded && _shoutReplayWindow.IsVisible)
            {
                _shoutReplayWindow.Close();
                return;
            }

            if (_shoutReplayWindow == null || !_shoutReplayWindow.IsLoaded)
            {
                _shoutReplayWindow = new ShoutReplayWindow(GetSharedSettings())
                {
                    Owner = (Window?)GetMainWindow() ?? this,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner
                };
                _shoutReplayWindow.Closed += (_, _) =>
                {
                    _shoutReplayWindow = null;
                    SetButtonActive(BtnShoutReplay, false);
                };
            }
            // 아래 예약 작업이 돌기 전에 창이 닫히면(버튼을 연달아 눌렀을 때) 필드가 null이 되므로 창을 따로 잡아 둔다
            ShoutReplayWindow window = _shoutReplayWindow;
            window.Show();
            window.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (!ReferenceEquals(_shoutReplayWindow, window) || !window.IsLoaded)
                    return;

                window.Activate();
                window.Focus();
                SetButtonActive(BtnShoutReplay, true);
            }), System.Windows.Threading.DispatcherPriority.Input);
        }

        private void OpenMemo()
        {
            if (_memoWindow == null || !_memoWindow.IsLoaded)
            {
                foreach (Window w in Application.Current.Windows)
                {
                    if (w is MemoOverlayWindow existingMemo && existingMemo.IsLoaded)
                    {
                        _memoWindow = existingMemo;
                        _memoWindow.EditorModeChanged -= MemoWindow_EditorModeChanged;
                        _memoWindow.EditorModeChanged += MemoWindow_EditorModeChanged;
                        _memoWindow.IsVisibleChanged -= MemoWindow_IsVisibleChanged;
                        _memoWindow.IsVisibleChanged += MemoWindow_IsVisibleChanged;
                        break;
                    }
                }
            }

            if (_memoWindow == null || !_memoWindow.IsLoaded)
            {
                CreateAndShowMemo(restoreSavedMode: false);
                return;
            }

            if (_memoWindow.IsOverlayMode)
            {
                _memoWindow.ShowEditorMode();
            }
            else
            {
                _memoWindow.ToggleModeFromMenu();
            }
            SetButtonActive(BtnMemo, _memoWindow.IsEditorModeVisible);
        }

        /// <summary>앱을 끌 때 메모가 열려 있었으면 마지막 모드(글만 보기/편집)로 다시 띄운다. 시작 때 한 번 부른다.</summary>
        internal void RestoreMemoIfWasOpen()
        {
            if (!GetSharedSettings().MemoOverlayIsOpen)
                return;
            if (_memoWindow != null && _memoWindow.IsLoaded)
                return;
            if (Application.Current.Windows.OfType<MemoOverlayWindow>().Any(w => w.IsLoaded))
                return;

            try { CreateAndShowMemo(restoreSavedMode: true); }
            catch (Exception ex) { AppLogger.Warn("Failed to restore memo window.", ex); }
        }

        private void CreateAndShowMemo(bool restoreSavedMode)
        {
            var settings = GetSharedSettings();
            _memoWindow = new MemoOverlayWindow(settings, restoreSavedMode)
            {
                Owner = (Window?)GetMainWindow() ?? this,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            _memoWindow.EditorModeChanged += MemoWindow_EditorModeChanged;
            _memoWindow.IsVisibleChanged += MemoWindow_IsVisibleChanged;
            _memoWindow.Closed += (_, _) =>
            {
                _memoWindow = null;
                SetButtonActive(BtnMemo, false);
            };
            _memoWindow.Show();
            // 글만 보기로 복원할 때는 편집 창을 앞으로 끌어오지 않는다 (곧 숨는다)
            if (!(restoreSavedMode && settings.MemoOverlayTextOnlyMode))
                _memoWindow.Activate();
            SetButtonActive(BtnMemo, _memoWindow.IsEditorModeVisible);
        }

        /// <summary>
        /// 뒤에서 로그를 읽는 진행 상황을 메뉴 아이콘 아래에 보인다. <paramref name="total"/>이 0 이하면 숨긴다.
        /// 고리가 돌아 작업 중임을 알리고, 마우스를 올리면 읽는 날짜와 파일 수를 보여 준다.
        /// </summary>
        internal void SetLogReadProgress(int current, int total, string dateText)
        {
            if (total <= 0)
            {
                if (LogReadIndicator.Visibility != Visibility.Collapsed)
                {
                    LogReadIndicator.Visibility = Visibility.Collapsed;
                    LogReadSpinnerRotate.BeginAnimation(System.Windows.Media.RotateTransform.AngleProperty, null);
                }
                return;
            }

            if (LogReadIndicator.Visibility != Visibility.Visible)
            {
                LogReadIndicator.Visibility = Visibility.Visible;
                LogReadSpinnerRotate.BeginAnimation(
                    System.Windows.Media.RotateTransform.AngleProperty,
                    new System.Windows.Media.Animation.DoubleAnimation(0, 360, TimeSpan.FromSeconds(0.9))
                    {
                        RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior.Forever,
                    });
            }

            int percent = (int)Math.Clamp(Math.Round(current * 100.0 / total), 0, 99); // 끝나면 사라지므로 100%는 보이지 않는다
            LogReadPercentText.Text = $"{percent}%";
            LogReadIndicator.ToolTip =
                $"지난 로그를 읽는 중입니다 · {dateText} ({current}/{total})\n" +
                "끝나면 달력·통계에 지난 기록이 채워집니다.";
        }

        private void MemoWindow_EditorModeChanged(object? sender, EventArgs e)
        {
            if (sender is MemoOverlayWindow memo)
                SetButtonActive(BtnMemo, memo.IsEditorModeVisible);
        }

        private void MemoWindow_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (sender is MemoOverlayWindow memo)
                SetButtonActive(BtnMemo, memo.IsEditorModeVisible);
        }

        /// <summary>잠금 해제 종료 후 설정 복귀 등 외부에서 설정 창을 열 때 사용.</summary>
        internal void OpenSettingsFromExternal() => OpenSettings();

        private void OpenSettings()
        {
            try
            {
                SubMenuWindow? existingHost = FindSubMenuHost();
                if (existingHost != null && existingHost.IsVisible && string.Equals(existingHost.Title, "설정", StringComparison.Ordinal))
                {
                    SetMainAddonPositionMode(false);
                    existingHost.Close();
                    return;
                }

                var settingsView = new SettingsView();
                MainWindow? mainWindow = GetMainWindow();
                if (mainWindow != null)
                    settingsView.DataContext = mainWindow.SettingsViewModelInstance;

                SubMenuWindow? host = existingHost;

                if (host == null)
                {
                    host = new SubMenuWindow();
                    host.Owner = (Window?)mainWindow ?? this;
                }

                host.Show();
                host.ShowHostContent(settingsView, "설정");
                // 설정 콘텐츠 폭(메뉴 200 + 카드 두 열)에 맞춘 크기에 '설정 창 배율'을 곱해 창을 고정한다
                settingsView.ApplyHostScale(host);
                SetMainAddonPositionMode(false);

                try { if (_activeSubmenuButton != null) SetButtonActive(_activeSubmenuButton, false); } catch { }
                SetButtonActive(BtnSettings, true);
                _activeSubmenuButton = BtnSettings;

                AttachHostClosedHandler(host);
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to open settings window.", ex);
            }
        }

        private SubMenuWindow? FindSubMenuHost()
        {
            foreach (Window w in Application.Current.Windows)
            {
                if (w is SubMenuWindow s)
                {
                    return s;
                }
            }

            return null;
        }

        private void AttachHostClosedHandler(SubMenuWindow host)
        {
            host.Closed -= Host_Closed;
            host.Closed += Host_Closed;
        }

        private void Host_Closed(object? sender, EventArgs e)
        {
            try { SetMainAddonPositionMode(false); } catch { }
            try { if (_activeSubmenuButton != null) SetButtonActive(_activeSubmenuButton, false); } catch { }
            _activeSubmenuButton = null;
        }

        private static void SetMainAddonPositionMode(bool isEnabled)
        {
            foreach (Window window in Application.Current.Windows)
            {
                if (window is MainWindow main)
                {
                    main.SetAddonPositionMode(isEnabled);
                    return;
                }
            }
        }

        private void SetButtonActive(Button btn, bool active)
        {
            if (btn == null) return;
            btn.Tag = active ? "On" : null; // 모양은 MenuIconButtonStyle의 트리거
        }

        private TrayIconService CreateNotifyIcon()
        {
            // WinForms NotifyIcon 대신 Shell_NotifyIcon 직접 구현 (WinForms 어셈블리 로드 제거)
            var tray = new TrayIconService("TWChatOverlay", new[]
            {
                new TrayIconService.MenuItem("열기", RestoreFromTray),
                new TrayIconService.MenuItem("모든 창 숨기기", AppServices.Get<TrayAllWindowsService>().HideAll),
                new TrayIconService.MenuItem("종료", () =>
                {
                    AppServices.Get<ChatWindowHub>().BeginShutdown();
                    Application.Current.Shutdown();
                }),
            });
            tray.DoubleClick += RestoreFromTray;
            return tray;
        }

        private void Minimize_Click(object sender, RoutedEventArgs e)
        {
            // 이미 최소화 상태면 한 번 더 눌러 이전 상태로 복원
            if (AppServices.Get<TrayAllWindowsService>().IsTrayed)
                RestoreFromTray();
            else
                MinimizeToTray();
        }

        private void OnTrayStateChanged(bool trayed)
        {
            try { Dispatcher.Invoke(() => ApplyMinimizeHighlight(trayed)); } catch { }
        }

        /// <summary>최소화 상태에서는 최소화 버튼을 켜진 버튼과 같은 모양으로 강조하고 복원 안내로 바꾼다.</summary>
        private void ApplyMinimizeHighlight(bool trayed)
        {
            if (BtnMinimize == null) return;

            SetButtonActive(BtnMinimize, trayed);
            if (BtnMinimize.ToolTip is ToolTip tip)
                tip.Content = trayed ? "최소화 상태 — 한 번 더 누르면 모든 창 복원" : "모든 창 트레이로 최소화";
        }

        /// <summary>메뉴 바를 제외한 모든 창을 트레이로 숨깁니다.</summary>
        private void MinimizeToTray()
        {
            PersistMenuWindowPosition();
            AppServices.Get<TrayAllWindowsService>().HideAll();
        }

        /// <summary>트레이에서 모든 창을 복원합니다. (트레이 아이콘 더블클릭 / '열기' 메뉴)</summary>
        private void RestoreFromTray()
        {
            Dispatcher.Invoke(() =>
            {
                if (AppServices.Get<TrayAllWindowsService>().IsTrayed)
                {
                    AppServices.Get<TrayAllWindowsService>().RestoreAll();
                }

                if (!IsVisible)
                {
                    Show();
                }

                WindowState = WindowState.Normal;
            });
        }

        private void PersistMenuWindowPosition()
        {
            var settings = GetSharedSettings();
            settings.MenuWindowLeft = Left + _expandShift;
            settings.MenuWindowTop = Top;
            ConfigService.SaveDeferred(settings);
        }
    }
}
