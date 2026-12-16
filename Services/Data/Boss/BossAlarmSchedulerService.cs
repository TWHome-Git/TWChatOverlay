using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Threading;
using TWChatOverlay.Models;

namespace TWChatOverlay.Services
{
    public sealed class BossAlarmSchedulerService
    {
        private readonly ChatSettings _settings;
        private readonly DispatcherTimer _timer;
        private readonly HashSet<string> _firedKeys = new(StringComparer.Ordinal);

        // 출현 시각은 하루 단위로 캐시한다 (매초 스케줄 재계산·문자열 파싱 방지)
        private readonly Dictionary<string, DateTime[]> _occurrenceCache = new(StringComparer.Ordinal);
        private DateTime _occurrenceCacheDate = DateTime.MinValue;

        /// <summary>
        /// 틱이 늦게 와도 이 시간 안이면 알람을 놓치지 않고 울린다.
        /// 자정(0시 보스)에는 로그 롤오버·일일 리셋이 몰려 타이머가 수 초 밀릴 수 있어 넉넉히 잡는다.
        /// </summary>
        private static readonly TimeSpan LateFireWindow = TimeSpan.FromSeconds(10);

        public BossAlarmSchedulerService(ChatSettings settings)
        {
            _settings = settings;
            // Background 우선순위 타이머는 자정 부하에 밀린다 — 알람 정확성을 위해 Normal로 돈다
            _timer = new DispatcherTimer(DispatcherPriority.Normal)
            {
                Interval = TimeSpan.FromSeconds(1)
            };
            _timer.Tick += Timer_Tick;

            // 원격 시간표가 나중에 도착하면 오늘치 출현 캐시를 버려 새 시각을 바로 반영한다 (자정까지 옛 시각을 쓰지 않게)
            BossTimerService.BossesUpdated += () => _timer.Dispatcher.BeginInvoke(new Action(() =>
            {
                _occurrenceCache.Clear();
                _occurrenceCacheDate = DateTime.MinValue;
            }));

            // 트레이 최소화 중에는 알림 창을 띄우지 않으므로, 복귀하면 아직 유효한 알림(등장 임박·입장 가능)을 다시 띄운다
            AppServices.Get<TrayAllWindowsService>().TrayStateChanged += trayed =>
            {
                if (!trayed)
                    _timer.Dispatcher.BeginInvoke(new Action(ShowAlertsStillValidAfterRestore), DispatcherPriority.Background);
            };
        }

        /// <summary>
        /// 트레이 복귀 직후: 최소화 중에 울린(창은 못 띄운) 알림 가운데 아직 의미 있는 것만 다시 띄운다.
        /// 등장까지 남은 시간이 켜 둔 사전 알림 범위 안이면 카운트다운을, 등장 후 입장 가능 시간이 남았으면 입장 카운트다운을 보여 준다.
        /// 소리는 최소화 중에 이미 났으므로 다시 내지 않는다.
        /// </summary>
        private void ShowAlertsStillValidAfterRestore()
        {
            try
            {
                DateTime now = DateTime.Now;
                foreach (var boss in BossTimerService.GetBosses())
                {
                    BossAlertConfig config = _settings.GetOrCreateBossAlertConfig(boss.Id, boss.EnabledByDefault);
                    TimeSpan? entryWindow = GetEntryWindow(boss.Id, _settings);

                    // 켜 둔 사전 알림 중 가장 이른 것 (3분 전 > 1분 전 > 5초 전)
                    TimeSpan? lead = config.Alert3MinutesBefore ? TimeSpan.FromMinutes(3)
                        : config.Alert1MinuteBefore ? TimeSpan.FromMinutes(1)
                        : config.AlertAtSpawn ? TimeSpan.FromSeconds(5)
                        : null;

                    foreach (DateTime occurrence in GetOccurrencesCached(boss, now))
                    {
                        bool beforeSpawnInLead = lead.HasValue && now < occurrence && now >= occurrence - lead.Value;
                        bool inEntryWindow = entryWindow.HasValue && now >= occurrence && now < occurrence + entryWindow.Value;
                        if (!beforeSpawnInLead && !inEntryWindow)
                            continue;

                        AppLogger.Info($"Boss alert re-shown after tray restore. Boss='{boss.Name}', Occurrence='{occurrence:yyyy-MM-dd HH:mm:ss}'");
                        Views.BossAlertToastWindow.ShowAlert(boss.Name, inEntryWindow ? "등장" : "복귀", occurrence, _settings, entryWindow, BossTimerService.UsesEntryWording(boss));
                        break; // 보스당 하나
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to re-show boss alerts after tray restore.", ex);
            }
        }

        public void Start()
        {
            _ = BossTimerService.EnsureLoadedAsync();
            _timer.Start();
        }

        public void Stop()
        {
            _timer.Stop();
            _firedKeys.Clear();
        }

        private void Timer_Tick(object? sender, EventArgs e)
        {
            try
            {
                DateTime now = DateTime.Now;
                bool triggered = false;

                foreach (var boss in BossTimerService.GetBosses())
                {
                    BossAlertConfig config = _settings.GetOrCreateBossAlertConfig(boss.Id, boss.EnabledByDefault);
                    if (CheckAlarm(boss, now, config.Alert3MinutesBefore, TimeSpan.FromMinutes(3), "3분 전") ||
                        CheckAlarm(boss, now, config.Alert1MinuteBefore, TimeSpan.FromMinutes(1), "1분 전") ||
                        CheckAlarm(boss, now, config.AlertAtSpawn, TimeSpan.FromSeconds(5), "5초 전") ||
                        CheckEntryCountdownStart(boss, now))
                    {
                        triggered = true;
                        break;
                    }
                }

                if (triggered)
                {
                    if (AppLogger.IsLevelEnabled(LogLevel.DEBUG))
                        AppLogger.Debug("Boss alarm tick ended after highest-priority match.");
                }

                CleanupFiredKeys(now.AddHours(-2));
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Boss alarm timer tick failed.", ex);
            }
        }

        private bool CheckAlarm(BossTimerService.BossTimerDefinition boss, DateTime now, bool isEnabled, TimeSpan offsetBefore, string label)
        {
            if (!isEnabled)
                return false;

            foreach (DateTime occurrence in GetOccurrencesCached(boss, now))
            {
                DateTime triggerTime = occurrence.Subtract(offsetBefore);

                // 트리거 시각을 지났고, 지난 지 얼마 안 됐을 때만 (틱 지연으로 정확한 초를 놓쳐도 울린다)
                TimeSpan elapsed = now - triggerTime;
                if (elapsed < TimeSpan.Zero || elapsed > LateFireWindow)
                    continue;

                string fireKey = $"{boss.Id}|{occurrence:yyyyMMddHHmmss}|{(int)offsetBefore.TotalSeconds}";
                if (!_firedKeys.Add(fireKey))
                    continue;

                AppLogger.Info($"Boss alarm triggered. Boss='{boss.Name}', Trigger='{label}', Occurrence='{occurrence:yyyy-MM-dd HH:mm:ss}'");
                AppServices.Get<NotificationService>().PlayAlert(BossTimerService.ResolveSoundFile(boss, offsetBefore), AlertChannel.Boss);
                // 팝업 알림: 보스 출현 5초 후(입장 카운트다운은 종료 후) 자동으로 닫힌다
                Views.BossAlertToastWindow.ShowAlert(boss.Name, label, occurrence, _settings, GetEntryWindow(boss.Id, _settings), BossTimerService.UsesEntryWording(boss));
                return true;
            }

            return false;
        }

        /// <summary>
        /// 입장 시간 카운트가 켜진 보스(혼란한 대지 4분, 파멸의 기원 6분): 등장 시각에 카운트다운 팝업을 띄운다.
        /// 사전 알림(1분/5초 전)이 꺼져 있어도 이 토글이 켜져 있으면 등장 시점에 팝업이 열린다. (사운드 없음)
        /// </summary>
        private bool CheckEntryCountdownStart(BossTimerService.BossTimerDefinition boss, DateTime now)
        {
            TimeSpan? entryWindow = GetEntryWindow(boss.Id, _settings);
            if (entryWindow == null)
                return false;

            foreach (DateTime occurrence in GetOccurrencesCached(boss, now))
            {
                // 입장 카운트다운은 등장 직후를 놓쳤어도 입장 가능 시간이 남아 있으면 늦게라도 띄운다
                // (예: 자정 부하로 0시 정각 틱을 놓친 경우 — 남은 시간은 벽시계 기준으로 정확히 표시됨)
                TimeSpan elapsed = now - occurrence;
                if (elapsed < TimeSpan.Zero || elapsed >= entryWindow.Value)
                    continue;

                string fireKey = $"{boss.Id}|{occurrence:yyyyMMddHHmmss}|entry";
                if (!_firedKeys.Add(fireKey))
                    continue;

                AppLogger.Info($"Boss entry countdown started. Boss='{boss.Name}', Occurrence='{occurrence:yyyy-MM-dd HH:mm:ss}'");
                Views.BossAlertToastWindow.ShowAlert(boss.Name, "등장", occurrence, _settings, entryWindow, BossTimerService.UsesEntryWording(boss));
                return true;
            }

            return false;
        }

        /// <summary>입장 시간 카운트가 켜진 보스의 입장 가능 시간 — 혼란한 대지 4분, 파멸의 기원 6분.</summary>
        internal static TimeSpan? GetEntryWindow(string bossId, ChatSettings? settings)
        {
            var boss = BossTimerService.FindBoss(bossId);
            int? minutes = boss != null ? BossTimerService.GetEntryMinutes(boss) : null;
            if (minutes == null || settings == null)
                return null;

            // 입장 카운트는 보스별 설정으로 통일한다 (기본 켜짐). 입장 시간 자체는 JSON의 entryMinutes에서 온다.
            bool enabled = settings.GetOrCreateBossAlertConfig(bossId).EntryCountdown ?? true;
            return enabled ? TimeSpan.FromMinutes(minutes.Value) : null;
        }

        /// <summary>어제~내일 출현 시각을 보스별로 캐시해 반환한다. 날짜가 바뀌면 갱신.</summary>
        private DateTime[] GetOccurrencesCached(BossTimerService.BossTimerDefinition boss, DateTime now)
        {
            DateTime today = now.Date;
            if (_occurrenceCacheDate != today)
            {
                _occurrenceCache.Clear();
                _occurrenceCacheDate = today;
            }

            if (!_occurrenceCache.TryGetValue(boss.Id, out DateTime[]? occurrences))
            {
                var list = new List<DateTime>();
                foreach (DateTime date in new[] { today.AddDays(-1), today, today.AddDays(1) })
                {
                    list.AddRange(BossTimerService.GetOccurrences(boss, date));
                }

                occurrences = list.ToArray();
                _occurrenceCache[boss.Id] = occurrences;
            }

            return occurrences;
        }

        /// <summary>디버그용 테스트 발사: 실제 알림 흐름(사운드+팝업) 그대로 울린다.</summary>
        public static void FireTestAlert(string bossId, string bossName, string label, ChatSettings? settings)
        {
            TimeSpan offset = label switch
            {
                "3분 전" => TimeSpan.FromMinutes(3),
                "1분 전" => TimeSpan.FromMinutes(1),
                _ => TimeSpan.FromSeconds(5),
            };

            AppLogger.Info($"Boss alarm TEST fired. Boss='{bossName}', Trigger='{label}'");
            var boss = BossTimerService.FindBoss(bossId);
            AppServices.Get<NotificationService>().PlayAlert(BossTimerService.ResolveSoundFile(boss, offset), AlertChannel.Boss);
            Views.BossAlertToastWindow.ShowAlert(bossName, label, DateTime.Now.Add(offset), settings, GetEntryWindow(bossId, settings), BossTimerService.UsesEntryWording(boss));
        }

        private void CleanupFiredKeys(DateTime threshold)
        {
            var expired = _firedKeys
                .Where(key => TryParseOccurrence(key, out DateTime occurrence) && occurrence < threshold)
                .ToList();

            foreach (string key in expired)
            {
                _firedKeys.Remove(key);
            }
        }

        private static bool TryParseOccurrence(string key, out DateTime occurrence)
        {
            occurrence = DateTime.MinValue;
            string[] parts = key.Split('|');
            if (parts.Length < 2)
                return false;

            return DateTime.TryParseExact(parts[1], "yyyyMMddHHmmss", null, System.Globalization.DateTimeStyles.None, out occurrence);
        }
    }
}
