using System;
using System.Linq;
using System.Windows;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    /// <summary>부속 창(일일/주간·달력·어밴던 통계·서브 채팅창·경험치 추적)의 생성과 표시, 최소화 시 정리</summary>
    public partial class MainWindow
    {
        // ── 이 부분 클래스가 주로 쓰는 상태 ──
        private DailyWeeklyContentWindow? _dailyWeeklyContentOverlay;
        private ItemCalendarWindow? _itemCalendarWindow;
        private bool _hasRestoredChatCloneWindows;
        private bool _hasRestoredMemoWindow;
        private bool _isOverlayVisible = true;
        /// <summary>
        /// Public read-only view of overlay visibility for other windows to subscribe to.
        /// </summary>
        public bool IsOverlayVisible => _isOverlayVisible;

        /// <summary>
        /// Raised when overlay visibility changes. The event argument is the new visibility value.
        /// </summary>
        public event EventHandler<bool>? OverlayVisibilityChanged;
        public event EventHandler<bool>? DailyWeeklyVisibilityChanged;
        public event EventHandler<bool>? ItemCalendarVisibilityChanged;

        #region Overlay Windows

        public void ToggleOverlayVisibility()
        {
            _isOverlayVisible = !_isOverlayVisible;
            OverlayVisibilityChanged?.Invoke(this, _isOverlayVisible);

            if (_stickyService != null)
            {
                _stickyService.SetForceHidden(!_isOverlayVisible);
                if (_isOverlayVisible)
                {
                    _stickyService.UpdatePositionImmediately();
                }
            }

            if (_isOverlayVisible)
            {
                if (!IsVisible)
                {
                    Show();
                }

                Opacity = 1;
                IsHitTestVisible = true;
                Visibility = Visibility.Visible;
                ApplyMainTabState(_currentTabTag, persistSettings: false, refreshLogDisplay: false);
                ShowMainTabsTemporarily();
                RestoreSavedChatCloneWindows();
                SyncChatCloneWindowsVisibility();
                RequestRefreshLogDisplay(force: true);
                CompleteInitialPresentation();
            }
            else
            {
                IsHitTestVisible = false;
                Visibility = Visibility.Collapsed;
                Opacity = 0;
                SyncChatCloneWindowsVisibility();
            }

            // 열림 · 닫힘을 바로 저장한다 — 강제 종료 · 업데이트로 꺼져도 다음 실행이 같은 상태로 뜨게 (2026-12-13)
            _settings.ChatWindowOpen = _isOverlayVisible;
            try { ConfigService.Save(_settings); } catch (Exception ex) { AppLogger.Warn("Failed to save chat window open state.", ex); }
        }

        private void RestoreSavedChatCloneWindows()
        {
            if (_hasRestoredChatCloneWindows)
                return;

            _hasRestoredChatCloneWindows = true;

            if (_settings.ChatCloneWindow1IsOpen)
                ChatCloneWindow.TryRestore(_settings, 1);

            if (_settings.ChatCloneWindow2IsOpen)
                ChatCloneWindow.TryRestore(_settings, 2);
        }

        private void SyncChatCloneWindowsVisibility()
        {
            foreach (ChatCloneWindow clone in Application.Current.Windows.OfType<ChatCloneWindow>().ToList())
            {
                try
                {
                    clone.RefreshVisibilityFromMainWindow();
                }
                catch
                {
                }
            }
        }

        private void ShowDailyWeeklyWindow()
        {
            // 꺼 둔 동안 횟수만 세던 창은 어밴던로드 · 갈망하는 즐거움 줄을 세지 않으므로, 켤 때는 새로 만들어 처음부터 센다
            if (_dailyWeeklyContentOverlay is { IsLoaded: false })
                CloseDailyWeeklyWindow();
            EnsureDailyWeeklyContentWindow();

            if (!_dailyWeeklyContentOverlay!.IsVisible)
            {
                _dailyWeeklyContentOverlay.Owner = this;
                _dailyWeeklyContentOverlay.WindowStartupLocation = WindowStartupLocation.Manual;
                _dailyWeeklyContentOverlay.ApplyStoredBounds(_settings);
                _dailyWeeklyContentOverlay.Show();
            }

            try { DailyWeeklyVisibilityChanged?.Invoke(this, true); } catch { }
        }

        private void DailyWeeklyContentOverlay_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            try
            {
                if (sender is Window window)
                    DailyWeeklyVisibilityChanged?.Invoke(this, window.IsVisible);
            }
            catch { }
        }

        private void CloseDailyWeeklyWindow()
        {
            try
            {
                _dailyWeeklyContentOverlay?.Close();
            }
            catch { }
            finally
            {
                _dailyWeeklyContentOverlay = null;
                try { DailyWeeklyVisibilityChanged?.Invoke(this, false); } catch { }
            }
        }

        public void ToggleDailyWeeklyContentWindow()
        {
            _settings.ShowDailyWeeklyContentOverlay = !_settings.ShowDailyWeeklyContentOverlay;
            PersistSettings();
        }

        public void ShowItemCalendarWindow()
        {
            if (_itemCalendarWindow == null || !_itemCalendarWindow.IsLoaded)
            {
                _itemCalendarWindow = new ItemCalendarWindow(_settings, _logAnalysisService);
                _itemCalendarWindow.Closed += (_, _) =>
                {
                    // 위치는 창이 닫히며 스스로 저장한다 (OverlayWindowBase.PersistBoundsOnClose)
                    _itemCalendarWindow = null;
                    try { ItemCalendarVisibilityChanged?.Invoke(this, false); } catch { }
                };
                AppLogger.Info("Created item calendar window instance.");
            }

            if (!_itemCalendarWindow.IsVisible)
            {
                _itemCalendarWindow.Owner = this;
                _itemCalendarWindow.WindowStartupLocation = WindowStartupLocation.Manual;
                _itemCalendarWindow.ApplyStoredBounds(_settings);
                _itemCalendarWindow.Show();
            }

            if (!_itemCalendarWindow.IsMonthLoaded(DateTime.Today))
                _ = _itemCalendarWindow.LoadCurrentMonthAsync();
            try { ItemCalendarVisibilityChanged?.Invoke(this, true); } catch { }
        }

        public void ToggleItemCalendarWindow()
        {
            if (_itemCalendarWindow?.IsVisible == true)
            {
                try
                {
                    _itemCalendarWindow.Close();
                }
                catch { }
                return;
            }

            ShowItemCalendarWindow();
        }

        private void MainWindow_StateChanged(object? sender, EventArgs e)
        {
            if (WindowState == WindowState.Minimized)
            {
                if (_itemCalendarWindow?.IsVisible == true)
                    _itemCalendarWindow.Hide();
                WeeklyStatsWindow.CloseUnlessOpenedByUser();
                if (_expTrackerWindow?.IsVisible == true)
                    _expTrackerWindow.Hide();
                return;
            }

            if (_settings.ShowDailyWeeklyContentOverlay)
            {
                if (_dailyWeeklyContentOverlay != null && !_dailyWeeklyContentOverlay.IsVisible)
                    _dailyWeeklyContentOverlay.Show();
            }

            if (_itemCalendarWindow != null && !_itemCalendarWindow.IsVisible)
                _itemCalendarWindow.Show();

            RefreshExpTrackerWindow();
        }

        #endregion
    }
}
