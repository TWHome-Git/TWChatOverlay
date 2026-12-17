using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    /// <summary>전역 단축키 등록과 처리</summary>
    public partial class MainWindow
    {
        // ── 이 부분 클래스가 주로 쓰는 상태 ──
        private HotKeyService? _hotKeyService;

        private void ApplyHotKeys()
        {
            if (_hotKeyService == null) return;

            AppLogger.Info("Applying hotkey registrations.");

            RebindHotKey(HotKeyService.EXIT_HOTKEY_ID, _settings.ExitHotKey);
            RebindHotKey(HotKeyService.TOGGLE_OVERLAY_ID, _settings.ToggleOverlayHotKey);
            RebindHotKey(HotKeyService.TOGGLE_DAILY_WEEKLY_CONTENT_ID, _settings.ToggleDailyWeeklyContentHotKey);
            RebindHotKey(HotKeyService.TOGGLE_SETTINGS_ID, _settings.ToggleSettingsHotKey);
            RebindHotKey(HotKeyService.TOGGLE_TRAY_ALL_ID, _settings.ToggleTrayAllHotKey);
            RebindHotKey(HotKeyService.TOGGLE_UNLOCK_ID, _settings.ToggleUnlockHotKey);
            RebindHotKey(HotKeyService.TOGGLE_TIMER_ID, _settings.ToggleTimerHotKey);
            RebindHotKey(HotKeyService.TOGGLE_HUNT_RECORD_ID, _settings.ToggleHuntRecordHotKey);
            RebindHotKey(HotKeyService.TOGGLE_WEEKLY_STATS_ID, _settings.ToggleWeeklyStatsHotKey);
            RebindHotKey(HotKeyService.TOGGLE_ITEM_CALENDAR_ID, _settings.ToggleItemCalendarHotKey);
            RebindHotKey(HotKeyService.TOGGLE_SHOUT_LOG_ID, _settings.ToggleShoutLogHotKey);
            RebindHotKey(HotKeyService.TOGGLE_MEMO_ID, _settings.ToggleMemoHotKey);
            RebindHotKey(HotKeyService.OPEN_WEB_DB_ID, _settings.OpenWebDbHotKey);
        }

        private void RebindHotKey(int id, string? value)
        {
            _hotKeyService?.Unregister(id);
            RegisterHotKeyOptional(id, value);
        }

        private bool RegisterHotKeyOptional(int id, string? value)
        {
            if (_hotKeyService == null) return false;
            if (string.IsNullOrWhiteSpace(value)) return true;

            if (HotKeyService.TryParseHotKey(value, out uint modifiers, out uint vk))
            {
                return _hotKeyService.Register(id, modifiers, vk);
            }

            return false;
        }

        private void TriggerMenuButton(string buttonName)
        {
            foreach (Window win in Application.Current.Windows)
            {
                if (win is MenuWindow menu)
                {
                    menu.Dispatcher.Invoke(() =>
                    {
                        var button = menu.FindName(buttonName) as Button;
                        if (button == null)
                        {
                            AppLogger.Warn($"Menu button '{buttonName}' not found.");
                            return;
                        }

                        AppLogger.Debug($"Triggering menu button '{buttonName}' from hotkey.");
                        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    });
                    return;
                }
            }

            AppLogger.Warn($"Menu window not found while trying to trigger '{buttonName}'.");
        }

        private bool ShouldSuppressGlobalHotKeys()
        {
            foreach (Window window in Application.Current.Windows)
            {
                var settingsView = FindVisualChild<SettingsView>(window);
                if (settingsView?.IsHotkeyInteractionActive == true)
                {
                    return true;
                }
            }

            return false;
        }

        private static T? FindVisualChild<T>(DependencyObject? root) where T : DependencyObject
        {
            if (root == null)
            {
                return null;
            }

            if (root is T match)
            {
                return match;
            }

            int childCount = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < childCount; i++)
            {
                T? child = FindVisualChild<T>(VisualTreeHelper.GetChild(root, i));
                if (child != null)
                {
                    return child;
                }
            }

            return null;
        }
    }
}
