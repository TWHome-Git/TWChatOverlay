using System;
using System.Collections.Generic;
using TWChatOverlay.Models;

namespace TWChatOverlay.Services
{
    /// <summary>
    /// 설정 화면의 단축키 값 충돌과 초기화를 관리합니다.
    /// </summary>
    public static class HotKeySettingsService
    {
        public static IReadOnlyList<string> PropertyNames { get; } = new[]
        {
            nameof(ChatSettings.ExitHotKey),
            nameof(ChatSettings.ToggleOverlayHotKey),
            nameof(ChatSettings.ToggleDailyWeeklyContentHotKey),
            nameof(ChatSettings.ToggleSettingsHotKey),
            nameof(ChatSettings.ToggleTrayAllHotKey),
            nameof(ChatSettings.ToggleUnlockHotKey)
            , nameof(ChatSettings.ToggleTimerHotKey)
            , nameof(ChatSettings.ToggleHuntRecordHotKey)
            , nameof(ChatSettings.ToggleWeeklyStatsHotKey)
            , nameof(ChatSettings.ToggleItemCalendarHotKey)
            , nameof(ChatSettings.ToggleShoutLogHotKey)
            , nameof(ChatSettings.ToggleMemoHotKey)
            , nameof(ChatSettings.OpenWebDbHotKey)
        };

        public static void ResolveConflict(ChatSettings settings, string targetPropertyName, string? hotKeyValue, Action<string>? onPropertyCleared)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));

            string normalizedValue = hotKeyValue?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(normalizedValue))
            {
                return;
            }

            foreach (var propertyName in PropertyNames)
            {
                if (string.Equals(propertyName, targetPropertyName, StringComparison.Ordinal))
                {
                    continue;
                }

                string existingValue = GetValue(settings, propertyName);
                if (!string.Equals(existingValue, normalizedValue, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                SetValue(settings, propertyName, string.Empty);
                onPropertyCleared?.Invoke(propertyName);
                AppLogger.Warn($"Duplicate hotkey '{normalizedValue}' removed from '{propertyName}' in favor of '{targetPropertyName}'.");
            }
        }

        public static void NormalizeDuplicates(ChatSettings settings, Action<string>? onPropertyCleared)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));

            var seen = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var propertyName in PropertyNames)
            {
                string value = GetValue(settings, propertyName);
                if (string.IsNullOrWhiteSpace(value))
                {
                    continue;
                }

                if (seen.TryGetValue(value, out var existingPropertyName))
                {
                    SetValue(settings, existingPropertyName, string.Empty);
                    onPropertyCleared?.Invoke(existingPropertyName);
                    seen[value] = propertyName;
                    AppLogger.Warn($"Duplicate hotkey '{value}' reassigned from '{existingPropertyName}' to '{propertyName}'.");
                    continue;
                }

                seen[value] = propertyName;
            }
        }

        private static string GetValue(ChatSettings settings, string propertyName) => propertyName switch
        {
            nameof(ChatSettings.ExitHotKey) => settings.ExitHotKey,
            nameof(ChatSettings.ToggleOverlayHotKey) => settings.ToggleOverlayHotKey,
            nameof(ChatSettings.ToggleDailyWeeklyContentHotKey) => settings.ToggleDailyWeeklyContentHotKey,
            nameof(ChatSettings.ToggleSettingsHotKey) => settings.ToggleSettingsHotKey,
            nameof(ChatSettings.ToggleTrayAllHotKey) => settings.ToggleTrayAllHotKey,
            nameof(ChatSettings.ToggleUnlockHotKey) => settings.ToggleUnlockHotKey,
            nameof(ChatSettings.ToggleTimerHotKey) => settings.ToggleTimerHotKey,
            nameof(ChatSettings.ToggleHuntRecordHotKey) => settings.ToggleHuntRecordHotKey,
            nameof(ChatSettings.ToggleWeeklyStatsHotKey) => settings.ToggleWeeklyStatsHotKey,
            nameof(ChatSettings.ToggleItemCalendarHotKey) => settings.ToggleItemCalendarHotKey,
            nameof(ChatSettings.ToggleShoutLogHotKey) => settings.ToggleShoutLogHotKey,
            nameof(ChatSettings.ToggleMemoHotKey) => settings.ToggleMemoHotKey,
            nameof(ChatSettings.OpenWebDbHotKey) => settings.OpenWebDbHotKey,
            _ => string.Empty
        };

        private static void SetValue(ChatSettings settings, string propertyName, string value)
        {
            switch (propertyName)
            {
                case nameof(ChatSettings.ExitHotKey):
                    settings.ExitHotKey = value;
                    break;
                case nameof(ChatSettings.ToggleOverlayHotKey):
                    settings.ToggleOverlayHotKey = value;
                    break;
                case nameof(ChatSettings.ToggleDailyWeeklyContentHotKey):
                    settings.ToggleDailyWeeklyContentHotKey = value;
                    break;
                case nameof(ChatSettings.ToggleSettingsHotKey):
                    settings.ToggleSettingsHotKey = value;
                    break;
                case nameof(ChatSettings.ToggleTrayAllHotKey):
                    settings.ToggleTrayAllHotKey = value;
                    break;
                case nameof(ChatSettings.ToggleUnlockHotKey):
                    settings.ToggleUnlockHotKey = value;
                    break;
                case nameof(ChatSettings.ToggleTimerHotKey):
                    settings.ToggleTimerHotKey = value;
                    break;
                case nameof(ChatSettings.ToggleHuntRecordHotKey):
                    settings.ToggleHuntRecordHotKey = value;
                    break;
                case nameof(ChatSettings.ToggleWeeklyStatsHotKey):
                    settings.ToggleWeeklyStatsHotKey = value;
                    break;
                case nameof(ChatSettings.ToggleItemCalendarHotKey):
                    settings.ToggleItemCalendarHotKey = value;
                    break;
                case nameof(ChatSettings.ToggleShoutLogHotKey):
                    settings.ToggleShoutLogHotKey = value;
                    break;
                case nameof(ChatSettings.ToggleMemoHotKey):
                    settings.ToggleMemoHotKey = value;
                    break;
                case nameof(ChatSettings.OpenWebDbHotKey):
                    settings.OpenWebDbHotKey = value;
                    break;
            }
        }
    }
}
