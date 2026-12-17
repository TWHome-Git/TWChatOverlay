using System;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using TWChatOverlay.Models;
using TWChatOverlay.Services;
using TWChatOverlay.ViewModels;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// 채팅 오버레이 메인 창의 UI/서비스 연동을 담당합니다.
    /// </summary>
    public partial class MainWindow : Window, IMainWindowHost
    {
        #region Fields
        private ExpTrackerWindow? _expTrackerWindow;
        private ExpTrackerViewModel? _expTrackerViewModel;
        private ExperienceService _expService;
        private ExpHuntSessionService _huntSessionService;
        private WindowStickyService? _stickyService;
        private BossAlarmSchedulerService? _bossAlarmSchedulerService;
        private BuffTrackerService _buffTrackerService;
        private ExperienceEssenceAlertService _experienceEssenceAlertService;
        private DungeonCountDisplayService _dungeonCountDisplayService;
        private ReadableLogArchiveService _readableLogArchiveService;
        private MessengerLogWatcherService _messengerLogWatcherService;
        private ChatSettings _settings;
        private LogService? _logService;
        private LogAnalysisService _logAnalysisService;
        private SettingsViewModel _settingsViewModel;

        private string _currentTabTag = "Basic";
        private LogAnalysisPipeline? _logAnalysisPipeline;
        private readonly LogTabBufferStore _logTabBufferStore;

        public static readonly DependencyProperty CurrentFontProperty =
            DependencyProperty.Register("CurrentFont", typeof(FontFamily), typeof(MainWindow));

        public FontFamily CurrentFont
        {
            get => (FontFamily)GetValue(CurrentFontProperty);
            set => SetValue(CurrentFontProperty, value);
        }

        // IMainWindowHost: Services 계층이 View 타입 대신 인터페이스로 접근하도록 노출.
        ChatSettings? IMainWindowHost.HostSettings => DataContext as ChatSettings;

        public static readonly DependencyProperty CurrentFontSizeProperty =
            DependencyProperty.Register("CurrentFontSize", typeof(double), typeof(MainWindow));

        public double CurrentFontSize
        {
            get => (double)GetValue(CurrentFontSizeProperty);
            set => SetValue(CurrentFontSizeProperty, value);
        }

        private ChatLineDisplay? LogDisplay => ChatDisplay?.LogDisplayControl;
        #endregion

        public MainWindow()
        {
            InitializeComponent();
            Opacity = 0;
            IsHitTestVisible = false;
            Topmost = true;
            _settingsFileMissingOnStartup = AppServices.Get<StartupState>().SettingsFileMissing;
            _pendingInitialSetupWizard = _settingsFileMissingOnStartup;
            _logTabBufferStore = AppServices.Get<ChatWindowHub>().SharedLogBuffers;
            // 채팅 표시에 남길 줄 수는 탭 버퍼 상한을 따른다
            ChatDisplay.LogDisplayControl.MaxLines = _logTabBufferStore.MaxCountPerTab;
            _mainTabAutoHideTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
            _mainTabAutoHideTimer.Tick += (_, _) => HideMainTabs();

            _settings = AppServices.Get<ChatSettings>();
            ChatTabColors.Bind(MainTabPanel, _settings);
            AppServices.Get<UiLockService>().SnapEnabled = _settings.WindowSnapEnabled;
            AppServices.Get<IOverlayOpacityService>().Initialize();
            if (!_settings.InitialSetupWizardCompleted)
            {
                _pendingInitialSetupWizard = true;
            }
            _currentTabTag = NormalizeMainTabTag(_settings.MainWindowChatTabTag);
            this.DataContext = _settings;
            MainWindowHost.Current = this;
            this.Closed += (_, _) =>
            {
                if (ReferenceEquals(MainWindowHost.Current, this))
                    MainWindowHost.Current = null;
            };
            _logAnalysisService = AppServices.Get<LogAnalysisService>();
            // 파싱·분석을 백그라운드로 — UI 스레드는 분석 결과를 소비만 한다.
            // 아카이브 기록(파일 IO)은 UI가 필요 없으므로 분석 스레드에서 바로 처리한다.
            // 분석은 파이프라인 안에서만 돈다 — UI 스레드에서 다시 분석하는 경로는 없다.
            _logAnalysisPipeline = new LogAnalysisPipeline(
                AppServices.Get<MainLogPipelineCoordinator>(),
                Dispatcher,
                ProcessUiLogBatch,
                backgroundHandler: evt =>
                {
                    if (!evt.IsRealTime)
                        return; // 과거 로그 표시 전용은 집계/아카이브 부수효과 없음

                    // 클리어 보상 시드는 줄이 들어올 때 바로 기록한다 (통계 창은 보관본만 읽는다)
                    AppServices.Get<WeeklySeedRewardService>().ObserveLiveLine(evt.Source.SourcePath, evt.Html, evt.Source.CheckpointPosition);

                    var primary = evt.Analysis.Primary;
                    if (!primary.IsSuccess)
                        return;

                    _readableLogArchiveService?.AppendFromAnalysis(
                        DateTime.Today,
                        primary,
                        evt.IsContentCompletionRelevant);
                },
                // 컨텐츠 완료 판정은 분석 스레드에서 줄마다 한 번만 — 아카이브와 UI(일일/주간 창)가 같은 값을 쓴다
                isContentCompletionRelevant: IsContentCompletionRelevantLog);
            _settingsViewModel = new SettingsViewModel(_settings, OnColorsUpdatedFromSettings, ConfirmExit, OnSettingsResetFromSettings, ApplyHotKeys, ExecuteManualLogReloadFromSettingsAsync, OnSettingsReplacedFromSettings);

            _expService = AppServices.Get<ExperienceService>();
            _huntSessionService = AppServices.Get<ExpHuntSessionService>();
            _expTrackerViewModel = new ExpTrackerViewModel(_expService);
            _expService.SessionState.PropertyChanged += ExpSessionState_PropertyChanged;
            // 창을 띄우고/닫는 전환은 한 판에 한 번뿐이라 보통 우선순위로 바로 처리한다.
            // (사냥 중에는 경험치 줄이 초당 십수 개씩 들어와 Background 큐가 밀리므로 창이 늦게 떴다)
            _expService.TrackerActiveChanged += () => Dispatcher.BeginInvoke(new Action(RefreshExpTrackerWindow), DispatcherPriority.Normal);
            _expTrackerViewModel.UpdateDisplay();
            _experienceEssenceAlertService = AppServices.Get<ExperienceEssenceAlertService>();
            AppServices.Get<ExperienceAlertWindowService>().ConfigureStateBridge(
                () => _experienceEssenceAlertService.GetStateSnapshot(),
                snapshot => _experienceEssenceAlertService.ApplyStateSnapshot(snapshot));
            _dungeonCountDisplayService = AppServices.Get<DungeonCountDisplayService>();
            _readableLogArchiveService = AppServices.Get<ReadableLogArchiveService>();
            _messengerLogWatcherService = AppServices.Get<MessengerLogWatcherService>();
            _messengerLogWatcherService.Start();
            _buffTrackerService = AppServices.Get<BuffTrackerService>();
            _buffTrackerService.PropertyChanged += BuffTrackerService_PropertyChanged;
            _logService = AppServices.Get<LogService>();
#if DEBUG
            TryLoadTestDropItemJsonForSession();
#endif
            AppServices.Get<DropItemResolver>().InitializeAsync(_settings);
            _logService.OnNewLogRead += (logItem) => _logAnalysisPipeline?.Enqueue(logItem);
            _logService.InitialLogsLoaded += () =>
            {
                // 실시간 읽기 위치가 정해졌으니(Start 전) 시작 패스가 읽은 끝 ~ 그 위치 사이 줄을 던전 타이머·사냥 기록에 이어 넣는다
                FeedStartupLogTailOnce();
                Dispatcher.BeginInvoke(new Action(() => RequestRefreshLogDisplay()), DispatcherPriority.ApplicationIdle);
                // 시작·날짜 전환 시점: 앱이 못 본 구간(꺼져 있던 동안, 오늘 켜기 전)의 시드 줄을 한 번 보충한다.
                // LogService가 실시간 읽기 시작 위치를 정한 뒤에 돌아야 그 사이 줄이 빠지지 않는다.
                _ = AppServices.Get<WeeklySeedRewardService>().CatchUpAsync(_settings.ChatLogFolderPath);
            };
            AppServices.Get<BlacklistService>().BlacklistChanged += () =>
            {
                Dispatcher.BeginInvoke(new Action(() => RequestRefreshLogDisplay()), DispatcherPriority.Background);
            };
            AppServices.Get<IIdTagService>().IdTagsChanged += () =>
            {
                Dispatcher.BeginInvoke(new Action(() => RequestRefreshLogDisplay()), DispatcherPriority.Background);
            };
            this.Deactivated += (s, e) => ReleaseMouseForce();
            this.Activated += (s, e) => ReleaseMouseForce();
            this.StateChanged += MainWindow_StateChanged;
            // Owned 창(서브 채팅창)은 메인 창의 Closed보다 먼저 닫히므로,
            // Closing 시점에 종료를 표시해야 "사용자가 닫음"으로 오인해 IsOpen=false를 저장하지 않는다
            this.Closing += (_, _) => AppServices.Get<ChatWindowHub>().BeginShutdown();
            this.Closed += MainWindow_Closed;
            AppServices.Get<UiLockService>().UnlockChanged += OnUiUnlockChanged;
            AppServices.Get<UiLockService>().WindowAdjusted += OnUnlockWindowAdjusted;
            AppLogger.Info("Main window initialized.");

            ShowStartupLoadingWindow();
            Dispatcher.BeginInvoke(
                new Action(() => _ = InitializeStartupDataAsync()),
                DispatcherPriority.ApplicationIdle);
        }

        private void MainWindow_Closed(object? sender, EventArgs e)
        {

            try { Microsoft.Win32.SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged; } catch { }
            try { AppServices.Get<UiLockService>().UnlockChanged -= OnUiUnlockChanged; } catch { }
            try { AppServices.Get<UiLockService>().WindowAdjusted -= OnUnlockWindowAdjusted; } catch { }
            try { _mainTabAutoHideTimer.Stop(); } catch { }
            try { _logAnalysisPipeline?.Dispose(); } catch { }
            try
            {
                _settings.MainWindowChatTabTag = _currentTabTag;
            }
            catch { }
            try { AppServices.Get<ChatWindowHub>().BeginShutdown(); } catch { }
            try { AppServices.Get<ExperienceAlertWindowService>().SaveCurrentPosition(_settings); } catch { }
            try { AppServices.Get<DungeonCountDisplayWindowService>().SaveCurrentPosition(_settings); } catch { }
            try { _buffTrackerService.PropertyChanged -= BuffTrackerService_PropertyChanged; } catch { }
            try { BuffTrackerWindow.Instance?.Close(); } catch { }
            try { BuffTrackerHelperWindow.Instance?.Close(); } catch { }
            try { CloseExpTrackerWindow(); } catch { }
            try
            {
                foreach (Window window in Application.Current.Windows.OfType<ChatCloneWindow>().ToList())
                {
                    try { window.Close(); } catch { }
                }
            }
            catch { }
            try { _startupLogInitCts?.Cancel(); } catch { }
            try { _startupLogInitCts?.Dispose(); } catch { }
            try { CancelPendingReflectionEndAlerts(); } catch { }
            try { _expService.SessionState.PropertyChanged -= ExpSessionState_PropertyChanged; } catch { }
            try { _logService?.Dispose(); } catch { }
            try { _expService?.Stop(); } catch { }
            try { _buffTrackerService?.Dispose(); } catch { }
            try
            {
                if (_stickyService != null)
                {
                    _stickyService.AuxiliaryWindowVisibilityChanged -= StickyService_AuxiliaryWindowVisibilityChanged;
                }
            }
            catch { }
            try { _stickyService?.Stop(); } catch { }
            try { _bossAlarmSchedulerService?.Stop(); } catch { }
            try { _messengerLogWatcherService?.Dispose(); } catch { }
            try { _hotKeyService?.Dispose(); } catch { }
            try { AppServices.Get<ScalerTopmostGuard>().Detach(); } catch { }
            // 모아 둔 것을 내려 쓴 뒤 설정을 저장한다: 경험의 정수 누적치(메모리) → 설정, 실시간 아카이브 줄 → 파일
            try { _experienceEssenceAlertService.FlushState(); } catch { }
            try { _readableLogArchiveService.Dispose(); } catch { }
            try { ConfigService.Save(_settings); } catch { }
        }

        public SettingsViewModel SettingsViewModelInstance => _settingsViewModel;
        public bool IsDailyWeeklyVisible => _dailyWeeklyContentOverlay?.IsVisible == true;
        public bool IsItemCalendarVisible => _itemCalendarWindow?.IsVisible == true;
        public bool IsSettingsPositionMode => _isAddonPositionMode;

        private void ExpSessionState_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            _expTrackerViewModel?.UpdateDisplay();
            if (e.PropertyName == nameof(ExpSessionState.TotalExpDisplay) ||
                e.PropertyName == nameof(ExpSessionState.GainCountDisplay) ||
                e.PropertyName == nameof(ExpSessionState.HasLastExp) ||
                e.PropertyName == nameof(ExpSessionState.LastGainedExpDisplay))
            {
                QueueExpTrackerRefresh();
            }
        }

        // 경험치 한 번 얻을 때마다 값이 여러 개 바뀌므로 그대로 두면 같은 갱신이 큐에 수십 개씩 쌓인다.
        // 아직 처리되지 않은 요청이 있으면 더 넣지 않는다.
        private bool _expTrackerRefreshQueued;

        private void QueueExpTrackerRefresh()
        {
            if (_expTrackerRefreshQueued)
                return;

            _expTrackerRefreshQueued = true;
            Dispatcher.BeginInvoke(new Action(() =>
            {
                _expTrackerRefreshQueued = false;
                RefreshExpTrackerWindow();
            }), DispatcherPriority.Background);
        }

        private void RefreshExpTrackerWindow()
        {
            // 트레이로 최소화된 동안에는 경험치 갱신이 창을 다시 띄우지 않게 한다
            if (AppServices.Get<TrayAllWindowsService>().IsTrayed)
                return;

            // 잠금 해제, 또는 추가 기능 > 경험치 추적 > '경험치와 누적 알림' 카드를 골랐을 때만 미리보기로 표시한다
            bool previewMode = AppServices.Get<UiLockService>().IsUnlocked ||
                               (_isAddonPositionMode && _addonPositionPreviewTabIndex == 10);

            if (_settings.ShowExpTracker && (previewMode || _expService.IsTrackerActive))
            {
                ShowExpTrackerWindow();
            }
            else
            {
                CloseExpTrackerWindow();
            }
        }

        private void ShowExpTrackerWindow()
        {
            if (_expTrackerWindow == null || !_expTrackerWindow.IsLoaded)
            {
                _expTrackerWindow = new ExpTrackerWindow(_expTrackerViewModel)
                {
                    WindowStartupLocation = WindowStartupLocation.Manual
                };
                if (IsLoaded)
                    _expTrackerWindow.Owner = this;
                if (_expTrackerViewModel != null)
                    _expTrackerWindow.DataContext = _expTrackerViewModel;
                _expTrackerWindow.Closed += (_, _) => _expTrackerWindow = null;
            }

            _expTrackerWindow.ApplyStoredBounds(_settings);

            if (!_expTrackerWindow.IsVisible)
                _expTrackerWindow.Show();
        }

        private void CloseExpTrackerWindow()
        {
            try { _expTrackerWindow?.Close(); } catch { }
            _expTrackerWindow = null;
        }

        private void BuffTrackerService_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName != nameof(BuffTrackerService.HasAnyActiveBuffs))
                return;

            Dispatcher.BeginInvoke(new Action(ApplyBuffTrackerWindowSettings), DispatcherPriority.Background);
        }

        private void OnColorsUpdatedFromSettings(string _)
        {
            _logTabBufferStore.UpdateAllBrushes(log => ChatBrushResolver.Resolve(_settings, log));
            AppServices.Get<ChatWindowHub>().NotifyBuffersChanged();

            RequestRefreshLogDisplay();
        }

        /// <summary>설정이 통째로 바뀐 뒤(프로필 불러오기/파일 불러오기) 화면·창 위치·핫키를 다시 맞춘다. 마법사는 띄우지 않는다.</summary>
        private void OnSettingsReplacedFromSettings()
        {
            ReapplyStoredWindowPositions();
            ApplyAllSettingsToWindows();

            try
            {
                foreach (var sub in Application.Current.Windows.OfType<SubMenuWindow>().ToList())
                {
                    try { sub.Hide(); } catch { }
                }
            }
            catch { }
        }

        /// <summary>설정 초기화 뒤: 화면을 다시 맞추고 설정 마법사를 다시 띄운다.</summary>
        private void OnSettingsResetFromSettings()
        {
            OnSettingsReplacedFromSettings();

            _pendingInitialSetupWizard = true;
            Dispatcher.BeginInvoke(new Action(TryShowInitialSetupWizardIfNeeded), DispatcherPriority.Background);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            var helper = new WindowInteropHelper(this);
            NativeMethods.SetWindowLong(helper.Handle, NativeMethods.GWL_EXSTYLE,
                NativeMethods.GetWindowLong(helper.Handle, NativeMethods.GWL_EXSTYLE) | 0x00000080);
        }

        private void InitializeNativeServices()
        {
            try
            {
                IntPtr handle = new WindowInteropHelper(this).EnsureHandle();

                _hotKeyService = new HotKeyService(handle);
                ApplyHotKeys();

                _hotKeyService.HotKeyPressed += (id) =>
                {
                    if (ShouldSuppressGlobalHotKeys())
                    {
                        AppLogger.Debug($"Suppressed hotkey action id={id} while editing hotkey settings.");
                        return;
                    }

                    AppLogger.Info($"Handling hotkey action id={id}.");
                    switch (id)
                    {
                        case HotKeyService.EXIT_HOTKEY_ID:
                            ConfirmExit();
                            break;
                        case HotKeyService.TOGGLE_OVERLAY_ID:
                            ToggleOverlayVisibility();
                            break;
                        case HotKeyService.TOGGLE_SETTINGS_ID:
                            TriggerMenuButton("BtnSettings");
                            break;
                        case HotKeyService.TOGGLE_DAILY_WEEKLY_CONTENT_ID:
                            TriggerMenuButton("BtnDailyWeekly");
                            break;
                        case HotKeyService.TOGGLE_TRAY_ALL_ID:
                            AppServices.Get<TrayAllWindowsService>().Toggle();
                            break;
                        case HotKeyService.TOGGLE_UNLOCK_ID:
                            AppServices.Get<UiLockService>().Toggle();
                            break;
                        case HotKeyService.TOGGLE_TIMER_ID:
                            TriggerMenuButton("BtnTimer");
                            break;
                        case HotKeyService.TOGGLE_HUNT_RECORD_ID:
                            TriggerMenuButton("BtnHuntRecord");
                            break;
                        case HotKeyService.TOGGLE_WEEKLY_STATS_ID:
                            TriggerMenuButton("BtnWeeklyStats");
                            break;
                        case HotKeyService.TOGGLE_ITEM_CALENDAR_ID:
                            TriggerMenuButton("BtnCalendar");
                            break;
                        case HotKeyService.TOGGLE_SHOUT_LOG_ID:
                            TriggerMenuButton("BtnShoutReplay");
                            break;
                        case HotKeyService.TOGGLE_MEMO_ID:
                            TriggerMenuButton("BtnMemo");
                            break;
                        case HotKeyService.OPEN_WEB_DB_ID:
                            TriggerMenuButton("BtnWebDb");
                            break;
                    }
                };

                _stickyService = new WindowStickyService(this, _settings);
                _stickyService.AuxiliaryWindowVisibilityChanged += StickyService_AuxiliaryWindowVisibilityChanged;
                AppServices.Get<TrayAllWindowsService>().TrayStateChanged += trayed =>
                {
                    _stickyService?.UpdatePositionImmediately();

                    // 트레이로 숨은 동안에는 버프 창이 스스로 표시를 바꾸지 않으므로,
                    // 복원 시점에 지금 버프 상태로 다시 판단한다 (숨을 때 닫혀 있었거나 그 사이 버프가 바뀐 경우).
                    if (!trayed)
                    {
                        Dispatcher.BeginInvoke(new Action(ApplyBuffTrackerWindowSettings), DispatcherPriority.Background);
                        // 숨어 있는 동안 모니터 절전·해상도 변경으로 Windows가 창을 옮겨 두었을 수 있다 — 저장된 자리로 되돌린다
                        Dispatcher.BeginInvoke(new Action(ReapplyStoredWindowPositions), DispatcherPriority.Background);
                    }
                };
                // 모니터가 절전에서 깨거나 해상도·배율이 바뀌면 Windows가 창을 임의로 옮긴다 — 잠시 뒤 저장된 자리로 되돌린다
                Microsoft.Win32.SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
                _stickyService.Start();
                // 지난번에 대화창을 닫은 채로 껐으면 닫힌 채로 시작한다 (메뉴 바 · 다른 창은 그대로 뜬다, CompleteInitialPresentation)
                if (!_settings.ChatWindowOpen)
                {
                    _isOverlayVisible = false;
                    _stickyService.SetForceHidden(true);
                    OverlayVisibilityChanged?.Invoke(this, false);
                }
                _stickyService.UpdatePositionImmediately();

                // 확대 프로그램(Magpie) 화면 위에 오버레이 유지. Magpie 알림(브로드캐스트)은 최상위 창으로 오므로 메인 창 핸들에 훅을 건다
                AppServices.Get<ScalerTopmostGuard>().Attach(handle);

                _bossAlarmSchedulerService = new BossAlarmSchedulerService(_settings);
                _bossAlarmSchedulerService.Start();
                _expService.Reset();
                _expService.Start();
                _huntSessionService.Start();
                // 지난 로그의 사냥 판 복원은 시작 시 원본 로그 패스(MainWindow.Startup)에 함께 올라탄다
                StartLogServiceWhenReady();

                _settings.PropertyChanged += OnSettingsPropertyChanged;

                if (_settings.ShowDailyWeeklyContentOverlay)
                    ShowDailyWeeklyWindow();

                ApplyMainTabState(_currentTabTag, persistSettings: false, refreshLogDisplay: false);

                Dispatcher.BeginInvoke(new Action(CompleteInitialPresentation), DispatcherPriority.ApplicationIdle);

                AppLogger.Info("Native services initialized successfully.");
            }
            catch (Exception ex)
            {
                AppLogger.Warn("서비스 시작 중 오류.", ex);
            }
        }

        // 채팅창이 숨거나 다시 보일 때. 보조 창은 채팅창과 무관하게 뜨므로 표시 여부는 바꾸지 않고, 맨 위 순서만 다시 맞춘다.
        private void StickyService_AuxiliaryWindowVisibilityChanged(bool canShow)
        {
            Dispatcher.BeginInvoke(new Action(() =>
            {
                ApplyBuffTrackerWindowSettings();
            }), DispatcherPriority.Background);
        }
    }
}
