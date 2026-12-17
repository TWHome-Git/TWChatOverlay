using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TWChatOverlay.Models;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    /// <summary>'주간 통계' 창의 탭.</summary>
    public enum WeeklyStatsTab
    {
        Items,
        AbandonRoad,
        Treasury,
    }

    /// <summary>'주간 통계' 창의 탭 내용. 보이는 동안만 값을 읽고 따라간다.</summary>
    public interface IWeeklyStatsPanel
    {
        void Activate();
        void Deactivate();
    }

    /// <summary>
    /// 주간 득템 · 어밴던로드 · 보물창고 통계를 탭으로 묶은 창.
    ///
    ///  - 사용자가 연 창(메뉴 버튼 · 단축키)은 닫을 때까지 남는다.
    ///  - 던전 중에 저절로 뜬 창은 그 탭으로 열리고 소식이 끊기면 닫힌다. 그 창에서 탭이나 주를 누르면 사용자가 연 창이 된다.
    ///  - 잠금 해제 · 설정의 위치 미리보기로 뜬 창은 미리보기가 끝나면 닫힌다.
    /// </summary>
    public sealed class WeeklyStatsWindow : ToastWindowBase
    {
        protected override bool StaysDark => false; // 늘 떠 있는 정보 창이라 테마를 따른다

        private enum Lifetime
        {
            User,
            Auto,
            Preview,
        }

        // 탭을 옮겨도 창 크기가 바뀌지 않게 고정한다. 넘치는 내용은 탭 안에서 스크롤한다
        private const double WindowWidth = 360;
        private const double WindowHeight = 440;
        // 마지막 획득 뒤 이 시간 동안 새 획득이 없으면 닫힌다
        private static readonly TimeSpan TreasuryAutoClose = TimeSpan.FromSeconds(30);

        private static readonly (WeeklyStatsTab Tab, string Name)[] TabNames =
        {
            (WeeklyStatsTab.Items, "주간 득템"),
            (WeeklyStatsTab.AbandonRoad, "어밴던로드"),
            (WeeklyStatsTab.Treasury, "보물창고"),
        };

        private static WeeklyStatsWindow? _instance;
        private static WeeklyStatsTab _lastUserTab = WeeklyStatsTab.Items;

        private readonly ChatSettings _settings;
        private readonly WeeklyItemStatsPanel _itemsPanel;
        private readonly Dictionary<WeeklyStatsTab, RadioButton> _tabButtons = new();
        private readonly ContentControl _host = new() { Focusable = false };
        private Lifetime _lifetime;
        private WeeklyStatsTab? _selectedTab;

        internal AbandonRoadStatsPanel AbandonPanel { get; }
        internal TreasuryStatsPanel TreasuryPanel { get; }

        /// <summary>창이 보이거나 사라질 때 (메뉴 바 버튼 표시용).</summary>
        public static event Action<bool>? VisibilityChanged;

        private WeeklyStatsWindow(ChatSettings settings, Lifetime lifetime)
        {
            _settings = settings;
            _lifetime = lifetime;
            Title = "주간 통계";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = lifetime == Lifetime.User;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            Width = WindowWidth;
            Height = WindowHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;

            _itemsPanel = new WeeklyItemStatsPanel(settings);
            AbandonPanel = new AbandonRoadStatsPanel();
            TreasuryPanel = new TreasuryStatsPanel(settings);
            _itemsPanel.UserInteracted += KeepOpen;
            AbandonPanel.UserInteracted += KeepOpen;

            DockPanel header = OverlayTiles.MakeHeader(new TextBlock { Text = Title }, null, () => Close());
            header.Margin = new Thickness(18, 10, 10, 8);
            DockPanel.SetDock(header, Dock.Top);
            Border tabs = OverlayTiles.MakeTile(BuildTabs(), new Thickness(3));
            tabs.Margin = new Thickness(12, 0, 12, 0);
            DockPanel.SetDock(tabs, Dock.Top);
            var body = new DockPanel();
            body.Children.Add(header);
            body.Children.Add(tabs);
            body.Children.Add(_host);
            Border root = OverlayTiles.MakeWindow(body, new Thickness(0));
            root.MouseLeftButtonDown += (_, e) => TryBeginDrag(e);
            Content = root;

            IsVisibleChanged += (_, _) => VisibilityChanged?.Invoke(IsVisible);
            Loaded += (_, _) => KeepOnScreen();
            ApplyStoredBounds(settings);
        }

        private Grid BuildTabs()
        {
            var tabs = new Grid();
            foreach (var (tab, name) in TabNames)
            {
                var button = new RadioButton
                {
                    Content = name,
                };
                button.SetResourceReference(StyleProperty, "TileTabStyle");
                button.Click += (_, _) =>
                {
                    KeepOpen();
                    SelectTab(tab);
                    _lastUserTab = tab;
                };
                Grid.SetColumn(button, tabs.ColumnDefinitions.Count);
                tabs.ColumnDefinitions.Add(new ColumnDefinition());
                tabs.Children.Add(button);
                _tabButtons[tab] = button;
            }
            return tabs;
        }

        private FrameworkElement PanelOf(WeeklyStatsTab tab) => tab switch
        {
            WeeklyStatsTab.AbandonRoad => AbandonPanel,
            WeeklyStatsTab.Treasury => TreasuryPanel,
            _ => _itemsPanel,
        };

        private void PresentTab(WeeklyStatsTab tab)
        {
            _selectedTab = tab;
            _tabButtons[tab].IsChecked = true;
            _host.Content = PanelOf(tab);
        }

        private void SelectTab(WeeklyStatsTab tab)
        {
            if (_selectedTab == tab)
                return;

            (_host.Content as IWeeklyStatsPanel)?.Deactivate();
            PresentTab(tab);
            ((IWeeklyStatsPanel)PanelOf(tab)).Activate();
        }

        /// <summary>사용자가 만진 창은 저절로 닫히지 않는다.</summary>
        private void KeepOpen()
        {
            _lifetime = Lifetime.User;
            CancelAutoClose();
        }

        #region 창 정책 · 위치

        protected override bool UseToolWindowStyle => true;
        protected override bool DragRequiresUnlock => false;
        protected override bool PersistBoundsOnClose => true;
        protected override ChatSettings? ResolveSettings() => _settings;

        protected override bool PersistBounds(ChatSettings settings)
        {
            settings.WeeklyStatsWindowLeft = Left;
            settings.WeeklyStatsWindowTop = Top;
            return true;
        }

        protected override (double? Left, double? Top, double? Width, double? Height)? StoredBounds(ChatSettings settings)
            => (settings.WeeklyStatsWindowLeft, settings.WeeklyStatsWindowTop, null, null);

        /// <summary>저장된 자리가 낮아 아래가 화면 밖으로 나가면 넘친 만큼 올린다.</summary>
        private void KeepOnScreen()
        {
            if (!IsLoaded)
                return;

            foreach (Rect area in ScreenBoundsHelper.GetMonitorWorkAreas())
            {
                if (!area.Contains(new Point(Left + ActualWidth / 2, Top)))
                    continue;

                double highest = Math.Max(area.Top, area.Bottom - ActualHeight);
                if (Top > highest)
                    Top = highest;
                return;
            }
        }

        protected override void OnAutoCloseElapsed()
        {
            if (_lifetime == Lifetime.Auto)
                Close();
        }

        protected override void OnClosed(EventArgs e)
        {
            (_host.Content as IWeeklyStatsPanel)?.Deactivate();
            if (ReferenceEquals(_instance, this))
                _instance = null;
            base.OnClosed(e);
        }

        #endregion

        #region 여는 길

        /// <summary>메뉴 버튼 · 단축키: 떠 있으면 닫고, 없으면 마지막에 고른 탭으로 연다.</summary>
        public static void Toggle(ChatSettings settings)
            => OnUiThread(() =>
            {
                if (_instance?.IsVisible == true)
                    _instance.Close();
                else
                    Open(settings, Lifetime.User, w => w.SelectTab(_lastUserTab));
            });

        /// <summary>
        /// 어밴던로드를 도는 동안의 이번 주 합계. <paramref name="isNewRun"/>은 입장 줄일 때 true —
        /// 사용자가 연 창은 이때만 탭을 옮겨, 보고 있는 탭을 획득할 때마다 빼앗지 않는다.
        /// </summary>
        public static void ShowAbandonRoadLive(ChatSettings settings, AbandonSummaryValue summary, bool isNewRun)
            => ShowLive(settings, WeeklyStatsTab.AbandonRoad, isNewRun,
                ClampLifetime(settings.AbandonRoadCountAlertDurationSeconds), w => w.AbandonPanel.UpdateSummary(summary));

        /// <summary>보물창고 안에서 센 금화 주머니. <paramref name="isNewRun"/>은 회차에 들어갈 때 true.</summary>
        public static void ShowTreasuryLive(ChatSettings settings, IReadOnlyList<int> runCounts, int currentRun, bool isNewRun)
            => ShowLive(settings, WeeklyStatsTab.Treasury, isNewRun,
                TreasuryAutoClose, w => w.TreasuryPanel.ShowLive(runCounts, currentRun));

        private static void ShowLive(ChatSettings settings, WeeklyStatsTab tab, bool isNewRun, TimeSpan lifetime, Action<WeeklyStatsWindow> fill)
            => OnUiThread(() =>
            {
                if (AppServices.Get<TrayAllWindowsService>().IsTrayed)
                    return;

                if (_instance is { _lifetime: not Lifetime.Auto } kept)
                {
                    fill(kept);
                    if (isNewRun)
                        kept.SelectTab(tab);
                    return;
                }

                Open(settings, Lifetime.Auto, w =>
                {
                    fill(w);
                    w.SelectTab(tab);
                });
                _instance?.StartAutoClose(lifetime);
            });

        /// <summary>위치를 정할 수 있게 미리 띄운다. 이미 사용자가 연 창이 있으면 그 창을 그대로 쓴다.</summary>
        public static void ShowPositionPreview(ChatSettings settings)
            => OnUiThread(() =>
            {
                if (_instance is { _lifetime: Lifetime.User, IsVisible: true })
                    return;

                _instance?.CancelAutoClose();
                Open(settings, Lifetime.Preview, w => w.SelectTab(WeeklyStatsTab.AbandonRoad));
            });

        public static void ClosePositionPreview()
            => OnUiThread(() =>
            {
                if (_instance?._lifetime == Lifetime.Preview)
                    _instance.Close();
            });

        /// <summary>사용자가 연 창만 남기고 닫는다 (어밴던로드 통계를 끄거나 채팅창을 최소화했을 때).</summary>
        public static void CloseUnlessOpenedByUser()
            => OnUiThread(() =>
            {
                if (_instance != null && _instance._lifetime != Lifetime.User)
                    _instance.Close();
            });

        /// <summary>창이 떠 있으면 설정에 저장된 위치로 옮긴다. 설정 전체 교체(프로필 불러오기) 뒤에 쓴다.</summary>
        public static void ApplyStoredPosition(ChatSettings settings)
            => OnUiThread(() =>
            {
                _instance?.ApplyStoredBounds(settings);
                _instance?.KeepOnScreen();
            });

        private static void Open(ChatSettings settings, Lifetime lifetime, Action<WeeklyStatsWindow> fill)
        {
            WeeklyStatsWindow window = _instance ??= new WeeklyStatsWindow(settings, lifetime);
            window._lifetime = lifetime;
            fill(window);
            if (!window.IsVisible)
                window.Show();
            window.BringToFront();
        }

        private static void OnUiThread(Action action)
        {
            var dispatcher = Application.Current?.Dispatcher;
            if (dispatcher == null)
                return;

            void Run()
            {
                try { action(); }
                catch (Exception ex) { AppLogger.Warn("Weekly stats window action failed.", ex); }
            }

            if (dispatcher.CheckAccess())
                Run();
            else
                dispatcher.BeginInvoke(new Action(Run));
        }

        /// <summary>도움말/README 렌더 전용: 창을 띄우거나 기록을 읽지 않고 탭만 고른 인스턴스를 만든다.</summary>
        internal static WeeklyStatsWindow CreateForRender(ChatSettings settings, WeeklyStatsTab tab)
        {
            var window = new WeeklyStatsWindow(settings, Lifetime.Preview);
            window.PresentTab(tab);
            return window;
        }

        #endregion
    }
}
