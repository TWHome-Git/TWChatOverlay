using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using TWChatOverlay.Models;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    /// <summary>메뉴/버튼 클릭과 설정 변경(PropertyChanged) 라우팅</summary>
    public partial class MainWindow
    {
        #region Event Handlers

        private void Tab_Click(object sender, RoutedEventArgs e)
        {
            if (sender is not RadioButton btn || btn.Tag == null) return;

            string tabTag = btn.Tag.ToString() ?? string.Empty;
            AppLogger.Debug($"Switched log tab to '{tabTag}'.");
            ApplyMainTabState(tabTag);
        }

        private void AddChatWindow_Click(object sender, RoutedEventArgs e)
        {
            if (ChatCloneWindow.TryOpen(_settings))
                return;

            DialogService.Show("채팅창은 최대 2개까지 열 수 있습니다.", "채팅창 제한", MessageBoxButton.OK, MessageBoxImage.Information);
        }

        private void MainBorder_MouseEnter(object sender, MouseEventArgs e)
        {
            ShowMainTabsTemporarily();
        }

        /// <summary>잠금 해제 모드에서는 창의 아무 곳이나 잡고 드래그해 이동할 수 있다. (레이아웃 변화 없음 → 위치 오차 없음)</summary>
        private void MainBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!AppServices.Get<UiLockService>().IsUnlocked) return;
            AppServices.Get<UiLockService>().Select(this);
            if (e.ButtonState != MouseButtonState.Pressed) return;

            try
            {
                DragMove();
                AppServices.Get<ChatWindowHub>().TryApplyMagneticSnap(this);
                PersistCurrentMainWindowPosition();
            }
            catch { }
            e.Handled = true;
        }

        private void MainBorder_MouseMove(object sender, MouseEventArgs e)
        {
            ShowMainTabsTemporarily();
        }

        private void OnSettingsPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            // 설정 화면은 ChatSettings에 직접(또는 뷰모델을 거쳐) 쓰고 저장은 하지 않는다.
            // 원본이 바뀌면 여기 한 곳에서만 디바운스 저장한다. (250ms 안에 몰리는 변경은 한 번만 쓴다)
            ConfigService.SaveDeferred(_settings);

            // 이름 없는 변경은 "설정 전체 교체"(프로필 불러오기·설정 초기화·마법사 기본값) 신호다.
            // 이름별 표(SettingsChangeRoutes)로는 하나도 걸리지 않으므로 여기서 전체를 다시 적용한다.
            bool allChanged = string.IsNullOrEmpty(e.PropertyName);

            // 추가 기능 위치 미리보기 중 토글이 바뀌면 해당 탭의 창 표시를 다시 계산한다
            // (활성화하면 즉시 나타나고, 끄면 사라진다)
            if (_isAddonPositionMode && !allChanged && AddonPreviewToggleNames.Contains(e.PropertyName!))
            {
                try { ShowSettingsPositionWindows(); } catch (Exception ex) { AppLogger.Warn("Addon preview refresh failed.", ex); }
            }

            Dispatcher.Invoke(() =>
            {
                if (allChanged)
                {
                    ApplyAllSettingsToWindows();
                    // 프로필 · 초기화 값이 대화창을 숨기거나 띄우지 않게, 열림 상태는 지금 화면을 따른다
                    if (_settings.ChatWindowOpen != _isOverlayVisible)
                        _settings.ChatWindowOpen = _isOverlayVisible;
                }
                else if (SettingsChangeRoutes.TryGetValue(e.PropertyName!, out Action? handler))
                    handler();
                else if (ChatDisplayFilterNames.Contains(e.PropertyName!))
                    RequestRefreshLogDisplay(); // 채팅 표시 필터류는 채팅 표시만 다시 그린다
            });
        }

        /// <summary>
        /// 지금 설정 값으로 창 표시 상태를 전부 다시 맞춘다.
        /// 개별 토글은 이름별 표(SettingsChangeRoutes)가 처리하지만, 설정이 통째로 바뀌는 경로
        /// (프로필 불러오기·설정 초기화·마법사 기본값)는 이름 없는 알림 하나만 오므로 그 경로가 이 함수를 쓴다.
        /// 값만 바뀌고 창은 이전 상태로 남는 것(설정은 켜짐인데 창은 안 뜨는 상태)을 막는다.
        /// </summary>
        /// <summary>렌더링 방식(그래픽 카드 / CPU)을 지금 설정대로 맞춘다. 떠 있는 창에도 바로 적용된다.</summary>
        private void ApplyRenderMode()
            => RenderModeSwitch.Apply(_settings.UseHardwareRendering, AppServices.Get<StartupState>().SoftwareRenderForced);

        private void ApplyAllSettingsToWindows()
        {
            ThemeService.Apply(_settings.OverlayTheme);
            ApplyInitialSettings();
            ApplyRenderMode();
            _stickyService?.UpdatePositionImmediately();
            OnMainWindowChatTabTagChanged();

            ApplyDailyWeeklyWindowVisibility();
            ApplySubAddonWindowSettings();
            ApplyItemDropHelperWindowSettings();
            ApplyBuffTrackerWindowSettings();
            ApplyBuffTrackerHelperWindowSettings();
            RefreshExpTrackerWindow();
            ApplyChatCloneWindowState();

            // 던전 카운트 표시창은 입장할 때 서비스가 띄운다. 꺼졌으면 미리보기만 내린다.
            if (!_settings.ShowDungeonCountDisplayWindow)
                AppServices.Get<DungeonCountDisplayWindowService>().ClosePositionPreview(_settings);

            AppServices.Get<ExperienceAlertWindowService>().RefreshState(_settings);
            AppServices.Get<ToastStackService>().RefreshPreviews(_settings);

            try { ApplyHotKeys(); }
            catch (Exception ex) { AppLogger.Warn("Failed to reapply hotkeys.", ex); }

            RequestRefreshLogDisplay(force: true);

            if (_isAddonPositionMode)
            {
                try { ShowSettingsPositionWindows(); } catch (Exception ex) { AppLogger.Warn("Addon preview refresh failed.", ex); }
            }
        }

        /// <summary>채팅 복제창 2개를 설정의 열림 상태에 맞춘다.</summary>
        private void ApplyChatCloneWindowState()
        {
            for (int slot = 1; slot <= 2; slot++)
            {
                bool shouldOpen = slot == 1 ? _settings.ChatCloneWindow1IsOpen : _settings.ChatCloneWindow2IsOpen;
                var opened = Application.Current.Windows.OfType<ChatCloneWindow>().FirstOrDefault(w => w.Slot == slot);

                try
                {
                    if (shouldOpen && opened == null)
                        ChatCloneWindow.TryRestore(_settings, slot);
                    else if (!shouldOpen && opened != null)
                        opened.Close();
                }
                catch (Exception ex)
                {
                    AppLogger.Warn($"Failed to apply chat clone window state. Slot={slot}", ex);
                }
            }
        }

        /// <summary>추가 기능 위치 미리보기 중 바뀌면 미리보기 창 표시를 다시 계산해야 하는 토글들.</summary>
        private static readonly HashSet<string> AddonPreviewToggleNames = new(StringComparer.Ordinal)
        {
            nameof(ChatSettings.EnableExperienceLimitAlert),
            nameof(ChatSettings.EnableAbandonRoadCountAlert),
            nameof(ChatSettings.EnableCravingPleasureCountAlert),
            nameof(ChatSettings.ShowAbandonRoadSummaryWindow),
            nameof(ChatSettings.ShowEtosDirectionAlert),
            nameof(ChatSettings.ShowRecaptureSupplyMap),
            nameof(ChatSettings.ShowRecaptureSupplyPadOrder),
            nameof(ChatSettings.ShowContentTimer),
            nameof(ChatSettings.ShowItemDropAlert),
            nameof(ChatSettings.EnableBuffTrackerAlert),
        };

        /// <summary>
        /// 채팅 표시 결과(보이는 줄·접두·아이디 표시)를 바꾸는 설정. 라우트 표에 없으면서 이 목록에 있는 것만 채팅을 다시 그린다.
        /// 외치기 토스트·리캡쳐 보급·던전 타이머·아이템 획득 알림 같은 그 밖의 Show* 토글은 채팅 표시와 무관하다.
        /// </summary>
        private static readonly HashSet<string> ChatDisplayFilterNames = new(StringComparer.Ordinal)
        {
            nameof(ChatSettings.ShowNormal),
            nameof(ChatSettings.ShowTeam),
            nameof(ChatSettings.ShowClub),
            nameof(ChatSettings.ShowClubBoss),
            nameof(ChatSettings.ShowBossDialogue),
            nameof(ChatSettings.ShowShout),
            nameof(ChatSettings.ShowFreeShout),
            nameof(ChatSettings.ShowPaidShout),
            nameof(ChatSettings.ShowNoticeShout),
            nameof(ChatSettings.ShowSystem),
            nameof(ChatSettings.ShowEtaLevel),
            nameof(ChatSettings.ShowEtaCharacter),
            nameof(ChatSettings.ShowIdTag),
            nameof(ChatSettings.ShowTimestamp),
            nameof(ChatSettings.ShowCategoryPrefix),
        };

        private Dictionary<string, Action>? _settingsChangeRoutes;

        /// <summary>설정 프로퍼티 이름 → 반응. 한 프로퍼티는 한 핸들러만 갖는다 (표에 없는 Show*는 채팅 표시 갱신).</summary>
        private Dictionary<string, Action> SettingsChangeRoutes => _settingsChangeRoutes ??= BuildSettingsChangeRoutes();

        private Dictionary<string, Action> BuildSettingsChangeRoutes()
        {
            var routes = new Dictionary<string, Action>(StringComparer.Ordinal);
            void Map(Action action, params string[] names)
            {
                foreach (string name in names)
                    routes[name] = action;
            }

            // 채팅 표시
            Map(ApplyInitialSettings, nameof(ChatSettings.FontFamily), nameof(ChatSettings.FontSize));
            Map(() => _stickyService?.UpdatePositionImmediately(),
                nameof(ChatSettings.LineMargin), nameof(ChatSettings.LineMarginLeft));
            Map(OnMainWindowChatTabTagChanged, nameof(ChatSettings.MainWindowChatTabTag));
            Map(ApplyRenderMode, nameof(ChatSettings.UseHardwareRendering));
            Map(() => ThemeService.Apply(_settings.OverlayTheme), nameof(ChatSettings.OverlayTheme));

            // 부속 창 표시
            Map(ApplyDailyWeeklyWindowVisibility, nameof(ChatSettings.ShowDailyWeeklyContentOverlay));
            Map(OnEtosDirectionAlertSettingChanged, nameof(ChatSettings.ShowEtosDirectionAlert));
            Map(OnEtosHelperWindowSettingChanged, nameof(ChatSettings.ShowEtosHelperWindow));
            Map(ApplyItemDropHelperWindowSettings, nameof(ChatSettings.ShowItemDropHelperWindow));
            Map(RefreshExpTrackerWindow, nameof(ChatSettings.ShowExpTracker));
            Map(OnAbandonRoadSummaryWindowSettingChanged, nameof(ChatSettings.ShowAbandonRoadSummaryWindow));
            Map(OnDungeonCountDisplayWindowSettingChanged, nameof(ChatSettings.ShowDungeonCountDisplayWindow));

            // 알림
            Map(() => AppServices.Get<ToastStackService>().RefreshPreviews(_settings), nameof(ChatSettings.UnifiedToastStack)); // 통합/분리 전환: 미리보기와 열린 알림 재배치
            Map(OnExperienceLimitAlertSettingChanged, nameof(ChatSettings.EnableExperienceLimitAlert));
            Map(OnExperienceLimitAlertWindowSettingChanged, nameof(ChatSettings.ShowExperienceLimitAlertWindow));
            Map(() => AppServices.Get<ExperienceAlertWindowService>().RefreshState(_settings), nameof(ChatSettings.ExperienceLimitTotalExp));

            // 버프 추적
            Map(ApplyBuffTrackerWindowSettings, nameof(ChatSettings.EnableBuffTrackerAlert));
            Map(() => { ApplyBuffTrackerWindowSettings(); ApplyBuffTrackerHelperWindowSettings(); },
                nameof(ChatSettings.BuffTrackerWindowLeft), nameof(ChatSettings.BuffTrackerWindowTop));

            // 단축키
            Map(ApplyHotKeys,
                nameof(ChatSettings.ExitHotKey), nameof(ChatSettings.ToggleOverlayHotKey), nameof(ChatSettings.ToggleDailyWeeklyContentHotKey),
                nameof(ChatSettings.ToggleSettingsHotKey), nameof(ChatSettings.ToggleTrayAllHotKey), nameof(ChatSettings.ToggleUnlockHotKey),
                nameof(ChatSettings.ToggleTimerHotKey), nameof(ChatSettings.ToggleHuntRecordHotKey), nameof(ChatSettings.ToggleWeeklyStatsHotKey), nameof(ChatSettings.ToggleItemCalendarHotKey),
                nameof(ChatSettings.ToggleShoutLogHotKey), nameof(ChatSettings.ToggleMemoHotKey), nameof(ChatSettings.OpenWebDbHotKey));

            return routes;
        }

        private void OnMainWindowChatTabTagChanged()
        {
            string normalizedTabTag = NormalizeMainTabTag(_settings.MainWindowChatTabTag);
            if (!string.Equals(_currentTabTag, normalizedTabTag, StringComparison.Ordinal))
                ApplyMainTabState(normalizedTabTag, persistSettings: false, refreshLogDisplay: false);
        }

        private void OnEtosDirectionAlertSettingChanged()
        {
            if (!_settings.ShowEtosDirectionAlert)
            {
                if (_isInitialSetupWizardRunning)
                    SubAddonWindow.Instance?.ApplyPositionPreviewVisibility(true);
                else
                    SubAddonWindow.Instance?.HideAlert();
                return;
            }

            ApplyEtosHelperAfterToggleOn();
        }

        private void OnEtosHelperWindowSettingChanged()
        {
            if (!_settings.ShowEtosHelperWindow)
            {
                var helper = SubAddonWindow.Instance;
                if (helper != null)
                {
                    _settings.SubAddonWindowLeft = helper.Left;
                    _settings.SubAddonWindowTop = helper.Top;
                }

                ApplySubAddonWindowSettings();
                PersistSettings();
                return;
            }

            ApplyEtosHelperAfterToggleOn();
        }

        private void ApplyEtosHelperAfterToggleOn()
        {
            if (_isInitialSetupWizardRunning)
            {
                ApplySubAddonWindowSettings();
                SubAddonWindow.Instance?.ApplyPositionPreviewVisibility(true);
            }
            else if (!_isAddonPositionMode)
            {
                // 추가 기능 미리보기 중에는 미리보기 갱신이 표시를 관리한다
                // (여기서 ApplySubAddonWindowSettings를 부르면 방금 띄운 미리보기가 숨겨진다)
                ApplySubAddonWindowSettings();
            }
        }

        private void OnExperienceLimitAlertSettingChanged()
        {
            if (_settings.EnableExperienceLimitAlert && _settings.ShowExperienceLimitAlertWindow)
                AppServices.Get<ExperienceAlertWindowService>().ShowPositionPreview(_settings);
            else if (!_settings.EnableExperienceLimitAlert && !_settings.ShowExperienceLimitAlertWindow)
                AppServices.Get<ExperienceAlertWindowService>().Close();

            AppServices.Get<ExperienceAlertWindowService>().RefreshState(_settings);
        }

        private void OnExperienceLimitAlertWindowSettingChanged()
        {
            if (_settings.ShowExperienceLimitAlertWindow)
                AppServices.Get<ExperienceAlertWindowService>().ShowPositionPreview(_settings);
            else
                AppServices.Get<ExperienceAlertWindowService>().Close();
        }

        private void OnDungeonCountDisplayWindowSettingChanged()
        {
            if (_settings.ShowDungeonCountDisplayWindow)
                AppServices.Get<DungeonCountDisplayWindowService>().ShowPositionPreview(_settings);
            else
                AppServices.Get<DungeonCountDisplayWindowService>().ClosePositionPreview(_settings);
        }

        private void OnAbandonRoadSummaryWindowSettingChanged()
        {
            if (_isInitialSetupWizardRunning || (_settings.ShowAbandonRoadSummaryWindow && _isAddonPositionMode))
                WeeklyStatsWindow.ShowPositionPreview(_settings);
            else
                WeeklyStatsWindow.CloseUnlessOpenedByUser();
        }

        private void ApplyMainTabState(string tabTag, bool persistSettings = true, bool refreshLogDisplay = true)
        {
            string normalizedTabTag = NormalizeMainTabTag(tabTag);
            _currentTabTag = normalizedTabTag;

            if (persistSettings && !string.Equals(_settings.MainWindowChatTabTag, normalizedTabTag, StringComparison.Ordinal))
            {
                _settings.MainWindowChatTabTag = normalizedTabTag;
                PersistSettings();
            }

            UpdateMainTabSelection(normalizedTabTag);

            var logDisplay = LogDisplay;
            if (logDisplay != null)
                logDisplay.Visibility = Visibility.Visible;

            _stickyService?.UpdatePositionImmediately();

            if (refreshLogDisplay && logDisplay != null)
                RequestRefreshLogDisplay();
        }

        private void UpdateMainTabSelection(string tabTag)
        {
            if (MainTabPanel == null)
                return;

            foreach (var radioButton in MainTabPanel.Children.OfType<RadioButton>())
            {
                bool isSelected = string.Equals(radioButton.Tag?.ToString(), tabTag, StringComparison.Ordinal);
                if (radioButton.IsChecked != isSelected)
                    radioButton.IsChecked = isSelected;
            }
        }

        private static string NormalizeMainTabTag(string? tabTag)
        {
            return LogTextClassifier.NormalizeMainTabTag(tabTag);
        }

        #endregion
    }
}
