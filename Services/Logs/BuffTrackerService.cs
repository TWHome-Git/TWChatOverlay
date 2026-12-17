using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using TWChatOverlay.Models;
using TWChatOverlay.ViewModels;

namespace TWChatOverlay.Services
{
    public sealed class BuffTrackerService : ViewModelBase, IDisposable
    {
        private static readonly Regex TimeRegex = new(@"\[(?:\s*(?<h1>\d{1,2})시\s*(?<m1>\d{1,2})분\s*(?<s1>\d{1,2})초|(?<h2>\d{1,2}):(?<m2>\d{2}):(?<s2>\d{2}))\]", RegexOptions.Compiled);
        // 시간은 "[1시간 23분 45초]" 꼴이지만 자투리가 없으면 "[2시간]"·"[30분]"처럼 줄여 찍힐 수 있다 — 시·분·초 모두 선택으로 받는다
        private const string DurationPattern = @"\[\s*(?:(?<hours>\d+)시간\s*)?(?:(?<minutes>\d+)분\s*)?(?:(?<seconds>\d+)초\s*)?\]";
        private static readonly Regex MagicEyeStartRegex = new(@"마법의 눈을 사용하였습니다\.\s*" + DurationPattern + @"\s*시간 동안", RegexOptions.Compiled);
        private static readonly Regex MagicEyeSavedRegex = new(@"마법의 눈 유지시간이 저장되었습니다\.\s*\(보유 시간\s*:\s*" + DurationPattern + @"\)", RegexOptions.Compiled);
        private const string MagicEyeKey = "rare-magic-eye";
        private static readonly string StateFilePath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Cache", "buff_tracker_state.json");

        private readonly DispatcherTimer _timer;
        private readonly List<BuffDefinition> _definitions;
        private readonly Dictionary<string, DateTime> _activeUntil = new(StringComparer.Ordinal);
        private readonly Dictionary<string, TimeSpan> _pausedRemaining = new(StringComparer.Ordinal);
        private readonly ChatSettings _settings;
        private readonly bool _suppressEndSound;
        private DateTime _lastBuffEndSoundAt = DateTime.MinValue;

        private bool _hasAnyActiveBuffs;
        private bool _hasRareBuffs;
        private bool _hasExpBuffs;

        public ObservableCollection<BuffDisplayItem> ActiveRareBuffs { get; } = new();
        public ObservableCollection<BuffDisplayItem> ActiveExpBuffs { get; } = new();

        public bool HasAnyActiveBuffs
        {
            get => _hasAnyActiveBuffs;
            private set
            {
                if (SetProperty(ref _hasAnyActiveBuffs, value))
                {
                    OnPropertyChanged(nameof(HasNoActiveBuffs));
                }
            }
        }

        public bool HasNoActiveBuffs => !HasAnyActiveBuffs;

        public bool HasRareBuffs
        {
            get => _hasRareBuffs;
            private set => SetProperty(ref _hasRareBuffs, value);
        }

        public bool HasExpBuffs
        {
            get => _hasExpBuffs;
            private set => SetProperty(ref _hasExpBuffs, value);
        }

        public BuffTrackerService(ChatSettings settings, bool suppressEndSound = false)
        {
            _settings = settings;
            _suppressEndSound = suppressEndSound;
            // 정의는 불변이라 정적 목록을 같이 쓴다. 아이콘이 동결되지 않았으면(다른 스레드에서 만든 이미지를 UI에 못 씀) 따로 만든다.
            _definitions = KnownDefinitions.TrueForAll(static d => d.IconSource.IsFrozen) ? KnownDefinitions : CreateDefinitions();
            _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            _timer.Tick += (_, _) => RefreshActiveBuffs();
            LoadState();
            _timer.Start();
            RefreshActiveBuffs();
        }

        public void ProcessLog(string formattedText)
        {
            if (string.IsNullOrWhiteSpace(formattedText))
            {
                AppLogger.Debug("Buff tracker skipped empty formatted text.");
                return;
            }

            // 버프 문구 토큰이 하나도 없으면 아래 정규식·정의 어느 것도 맞을 수 없다 — 표시 갱신만 한다
            if (!ContainsBuffToken(formattedText))
            {
                // 추적 중인 버프가 없고 표시도 비어 있으면 갱신해도 바뀌는 것이 없다 (시스템 줄마다 목록 · 정렬을 새로 만들지 않는다)
                if (!IsIdle)
                    RefreshActiveBuffs();
                return;
            }

            DateTime? occurredAt = TryParseOccurredAt(formattedText);
            if (!occurredAt.HasValue)
            {
                AppLogger.Debug($"Buff tracker could not parse time from '{formattedText}'.");
                return;
            }

            TryProcessMagicEye(formattedText, occurredAt.Value);

            foreach (var definition in _definitions)
            {
                if (definition.Key == MagicEyeKey)
                    continue;

                if (!definition.IsMatch(formattedText))
                    continue;

                DateTime expiresAt = occurredAt.Value.Add(definition.Duration);
                if (_activeUntil.TryGetValue(definition.Key, out DateTime existing) && existing >= expiresAt)
                {
                    AppLogger.Debug($"Buff tracker ignored older duplicate buff '{definition.Key}'. ExistingUntil={existing:HH:mm:ss}, NewUntil={expiresAt:HH:mm:ss}");
                    continue;
                }

                _activeUntil[definition.Key] = expiresAt;
                _pausedRemaining.Remove(definition.Key);
                AppLogger.Info($"Buff tracker matched '{definition.Key}'. OccurredAt={occurredAt:HH:mm:ss}, ExpiresAt={expiresAt:HH:mm:ss}");
            }

            RefreshActiveBuffs();
        }

        public void ProcessLog(LogAnalysisResult analysis)
        {
            if (!analysis.ShouldRunBuffTracker)
                return;

            ProcessLog(analysis.Parsed.FormattedText);
        }

        private static readonly List<BuffDefinition> KnownDefinitions = CreateDefinitions();

        // 버프 줄이 반드시 품는 토큰. MagicEyeStart/Saved 정규식의 리터럴("마법의 눈을 …", "마법의 눈 유지시간…")과
        // 각 정의의 Contains 문구가 이 중 하나를 부분 문자열로 갖는다 — 새 정의를 넣으면 여기도 맞춰야 한다.
        private static readonly string[] BuffGateTokens =
        {
            "마법의 눈",       // MagicEyeStartRegex, MagicEyeSavedRegex
            "심장",            // 레어의 심장 / 경험의 심장
            "부적",            // 로토의 부적
            "클럽 상점 버프",  // Type R-1·R-2·E-1·E-2
            "에오스",          // 최상급 에오스의 파편
            "부스터",          // 얼리버드 경험치 부스터
            "군고구마",        // 전설의 군고구마
        };

        private static bool ContainsBuffToken(string text)
        {
            foreach (string token in BuffGateTokens)
            {
                if (text.Contains(token, StringComparison.Ordinal))
                    return true;
            }
            return false;
        }

        /// <summary>
        /// 버프 문구가 든 줄인지 — 화자(내 아이디)가 붙어 시스템 줄로 분류되지 않은 줄도 잡는다.
        /// 게임은 "드드해 : 마법의 눈을 사용하였습니다. [...]"처럼 내 아이디를 붙여 찍기도 해서, 시스템 줄만 보면 그 줄을 놓친다.
        /// </summary>
        public static bool LooksLikeBuffLog(string? formattedText)
        {
            if (string.IsNullOrWhiteSpace(formattedText) || !ContainsBuffToken(formattedText))
                return false;
            if (MagicEyeStartRegex.IsMatch(formattedText) || MagicEyeSavedRegex.IsMatch(formattedText))
                return true;
            foreach (var definition in KnownDefinitions)
            {
                if (definition.Key != MagicEyeKey && definition.IsMatch(formattedText))
                    return true;
            }
            return false;
        }

        public void Dispose()
        {
            _timer.Stop();
        }

        /// <summary>
        /// 추적 중인 버프도, 표시 중인 항목도 없고 틱도 멈춰 있는 상태 — 이때 <see cref="RefreshActiveBuffs"/>는 같은 값을 다시 넣을 뿐이다.
        /// 사전이 비는 곳(만료 정리 · 마법의 눈 처리)은 모두 같은 흐름에서 RefreshActiveBuffs를 부르므로 표시가 비어 있지 않은 채로 남지 않는다.
        /// </summary>
        private bool IsIdle =>
            _activeUntil.Count == 0 &&
            _pausedRemaining.Count == 0 &&
            ActiveRareBuffs.Count == 0 &&
            ActiveExpBuffs.Count == 0 &&
            !HasAnyActiveBuffs &&
            !_timer.IsEnabled;

        private void RefreshActiveBuffs()
        {
            DateTime now = DateTime.Now;
            var rare = new List<BuffDisplayItem>();
            var exp = new List<BuffDisplayItem>();
            bool expiredBuffFound = false;

            foreach (var definition in _definitions)
            {
                if (!_activeUntil.TryGetValue(definition.Key, out DateTime expiresAt))
                {
                    if (!_pausedRemaining.TryGetValue(definition.Key, out TimeSpan pausedRemaining))
                        continue;

                    var pausedItem = new BuffDisplayItem(
                        definition.DisplayName,
                        FormatRemaining(pausedRemaining),
                        definition.IconSource,
                        definition.SortOrder,
                        definition.Category == BuffCategory.Rare);

                    if (definition.Category == BuffCategory.Rare)
                        rare.Add(pausedItem);
                    else
                        exp.Add(pausedItem);

                    continue;
                }

                TimeSpan remaining = expiresAt - now;
                if (remaining <= TimeSpan.Zero)
                    continue;

                var item = new BuffDisplayItem(
                    definition.DisplayName,
                    FormatRemaining(remaining),
                    definition.IconSource,
                    definition.SortOrder,
                    definition.Category == BuffCategory.Rare);

                if (definition.Category == BuffCategory.Rare)
                    rare.Add(item);
                else
                    exp.Add(item);
            }

            foreach (var expiredKey in _activeUntil.Where(x => x.Value <= now).Select(x => x.Key).ToList())
            {
                _activeUntil.Remove(expiredKey);
                expiredBuffFound = true;
                if (expiredKey == MagicEyeKey)
                {
                    DeleteState();
                }
            }

            if (expiredBuffFound)
            {
                TryPlayBuffEndSound(now);
            }

            rare = rare.OrderBy(x => x.SortOrder).ThenBy(x => x.DisplayName, StringComparer.Ordinal).ToList();
            exp = exp.OrderBy(x => x.SortOrder).ThenBy(x => x.DisplayName, StringComparer.Ordinal).ToList();

            SyncCollection(ActiveRareBuffs, rare);
            SyncCollection(ActiveExpBuffs, exp);

            HasRareBuffs = ActiveRareBuffs.Count > 0;
            HasExpBuffs = ActiveExpBuffs.Count > 0;
            HasAnyActiveBuffs = HasRareBuffs || HasExpBuffs;

            // 추적할 버프가 하나도 없으면 매초 틱을 멈춘다 (버프가 다시 잡히면 ProcessLog가 재시작)
            if (_activeUntil.Count == 0 && _pausedRemaining.Count == 0)
                _timer.Stop();
            else if (!_timer.IsEnabled)
                _timer.Start();
        }

        private void TryPlayBuffEndSound(DateTime now)
        {
            if (_suppressEndSound)
                return;

            if (!_settings.EnableBuffTrackerAlert || !_settings.EnableBuffTrackerEndSound)
                return;

            if (_lastBuffEndSoundAt != DateTime.MinValue &&
                now - _lastBuffEndSoundAt < TimeSpan.FromSeconds(10))
            {
                return;
            }

            _lastBuffEndSoundAt = now;
            AppServices.Get<NotificationService>().PlayAlert("BuffCheck.wav");
        }

        /// <summary>구성(항목·순서)이 같으면 남은 시간 텍스트만 제자리 갱신하고,
        /// 달라졌을 때만 컬렉션을 재구성한다. (매초 UI 재생성·CollectionChanged 방지)</summary>
        private static void SyncCollection(ObservableCollection<BuffDisplayItem> target, IReadOnlyList<BuffDisplayItem> source)
        {
            bool sameStructure = target.Count == source.Count;
            if (sameStructure)
            {
                for (int i = 0; i < target.Count; i++)
                {
                    if (!string.Equals(target[i].DisplayName, source[i].DisplayName, StringComparison.Ordinal))
                    {
                        sameStructure = false;
                        break;
                    }
                }
            }

            if (sameStructure)
            {
                for (int i = 0; i < target.Count; i++)
                    target[i].RemainingText = source[i].RemainingText;
                return;
            }

            target.Clear();
            foreach (var item in source)
            {
                target.Add(item);
            }
        }

        private bool TryProcessMagicEye(string text, DateTime occurredAt)
        {
            var startMatch = MagicEyeStartRegex.Match(text);
            if (startMatch.Success && TryParseDuration(startMatch, out TimeSpan startDuration))
            {
                _pausedRemaining.Remove(MagicEyeKey);
                _activeUntil[MagicEyeKey] = occurredAt.Add(startDuration);
                DeleteState();
                AppLogger.Info($"Buff tracker matched magic eye start. Duration={startDuration}, OccurredAt={occurredAt:HH:mm:ss}");
                return true;
            }

            var savedMatch = MagicEyeSavedRegex.Match(text);
            if (savedMatch.Success && TryParseDuration(savedMatch, out TimeSpan savedDuration))
            {
                _activeUntil.Remove(MagicEyeKey);
                if (savedDuration > TimeSpan.Zero)
                {
                    _pausedRemaining[MagicEyeKey] = savedDuration;
                    SaveState(savedDuration);
                }
                else
                {
                    _pausedRemaining.Remove(MagicEyeKey);
                    DeleteState();
                }
                AppLogger.Info($"Buff tracker matched magic eye saved. Remaining={savedDuration}");
                return true;
            }

            return false;
        }

        private static bool TryParseDuration(Match match, out TimeSpan duration)
        {
            duration = TimeSpan.Zero;
            int hours = 0;

            if (match.Groups["hours"].Success &&
                !int.TryParse(match.Groups["hours"].Value, out hours))
            {
                return false;
            }

            int minutes = 0, seconds = 0;
            if (match.Groups["minutes"].Success && !int.TryParse(match.Groups["minutes"].Value, out minutes))
                return false;
            if (match.Groups["seconds"].Success && !int.TryParse(match.Groups["seconds"].Value, out seconds))
                return false;
            if (!match.Groups["hours"].Success && !match.Groups["minutes"].Success && !match.Groups["seconds"].Success)
                return false; // 숫자가 하나도 없는 괄호

            duration = new TimeSpan(hours, minutes, seconds);
            return duration >= TimeSpan.Zero;
        }

        private static string FormatRemaining(TimeSpan remaining)
            => remaining.TotalHours >= 1
                ? remaining.ToString(@"h\:mm\:ss")
                : remaining.ToString(@"mm\:ss");

        private void LoadState()
        {
            try
            {
                if (!File.Exists(StateFilePath))
                    return;

                string json = File.ReadAllText(StateFilePath);
                var state = JsonSerializer.Deserialize<BuffTrackerState>(json);
                if (state?.MagicEyeRemainingSeconds > 0)
                {
                    _pausedRemaining[MagicEyeKey] = TimeSpan.FromSeconds(state.MagicEyeRemainingSeconds);
                    AppLogger.Info($"Buff tracker restored magic eye remaining. Seconds={state.MagicEyeRemainingSeconds}");
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to load buff tracker state.", ex);
            }
        }

        private static void SaveState(TimeSpan magicEyeRemaining)
        {
            try
            {
                long seconds = Math.Max(0, (long)Math.Round(magicEyeRemaining.TotalSeconds));
                if (seconds <= 0)
                {
                    DeleteState();
                    return;
                }

                string? directory = Path.GetDirectoryName(StateFilePath);
                if (!string.IsNullOrWhiteSpace(directory))
                {
                    Directory.CreateDirectory(directory);
                }

                var state = new BuffTrackerState
                {
                    MagicEyeRemainingSeconds = seconds,
                    SavedAt = DateTimeOffset.Now
                };

                File.WriteAllText(StateFilePath, JsonSerializer.Serialize(state));
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to save buff tracker state.", ex);
            }
        }

        private static void DeleteState()
        {
            try
            {
                if (File.Exists(StateFilePath))
                {
                    File.Delete(StateFilePath);
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to delete buff tracker state.", ex);
            }
        }

        private static DateTime? TryParseOccurredAt(string formattedText)
        {
            var match = TimeRegex.Match(formattedText);
            if (!match.Success)
                return null;

            string hourText = match.Groups["h1"].Success ? match.Groups["h1"].Value : match.Groups["h2"].Value;
            string minuteText = match.Groups["m1"].Success ? match.Groups["m1"].Value : match.Groups["m2"].Value;
            string secondText = match.Groups["s1"].Success ? match.Groups["s1"].Value : match.Groups["s2"].Value;

            if (!int.TryParse(hourText, out int hour) ||
                !int.TryParse(minuteText, out int minute) ||
                !int.TryParse(secondText, out int second))
            {
                return null;
            }

            DateTime occurredAt = DateTime.Today
                .AddHours(hour)
                .AddMinutes(minute)
                .AddSeconds(second);

            if (occurredAt > DateTime.Now.AddMinutes(1))
            {
                occurredAt = occurredAt.AddDays(-1);
            }

            return occurredAt;
        }

        private static List<BuffDefinition> CreateDefinitions()
        {
            return new List<BuffDefinition>
            {
                new("rare-heart", BuffCategory.Rare, "레어의 심장", TimeSpan.FromMinutes(20), "레어의 심장를 사용하였습니다.", "pack://application:,,,/Data/images/Buff/RareHeart.png", 0),
                new("rare-loto", BuffCategory.Rare, "로토의 부적", TimeSpan.FromMinutes(30), "로토의 부적", "pack://application:,,,/Data/images/Buff/Roto.png", 1, "아이템을 사용하셨습니다"),
                new(MagicEyeKey, BuffCategory.Rare, "마법의 눈", TimeSpan.Zero, "마법의 눈", "pack://application:,,,/Data/images/Buff/마법의눈.png", -1),
                new("rare-r2", BuffCategory.Rare, "클럽 버프 R-2", TimeSpan.FromMinutes(30), "클럽 상점 버프 Type R-2", "pack://application:,,,/Data/images/Buff/Club.png", 99, "아이템을 사용하셨습니다"),
                new("rare-r1", BuffCategory.Rare, "클럽 버프 R-1", TimeSpan.FromMinutes(30), "클럽 상점 버프 Type R-1", "pack://application:,,,/Data/images/Buff/Club.png", 99, "아이템을 사용하셨습니다"),

                new("exp-heart", BuffCategory.Exp, "경험의 심장", TimeSpan.FromMinutes(20), "경험의 심장를 사용하였습니다.", "pack://application:,,,/Data/images/Buff/ExpHeart.png", 0),
                new("exp-eos", BuffCategory.Exp, "최상급 에오스", TimeSpan.FromMinutes(30), "최상급 에오스의 파편", "pack://application:,,,/Data/images/Buff/EOS.png", 1, "아이템을 사용하셨습니다"),
                new("exp-earlybird", BuffCategory.Exp, "얼리버드 부스터", TimeSpan.FromMinutes(30), "얼리버드 경험치 부스터", "pack://application:,,,/Data/images/Buff/Bird.png", 2, "아이템을 사용하셨습니다"),
                new("exp-sweetpotato", BuffCategory.Exp, "전설의 군고구마", TimeSpan.FromMinutes(30), "전설의 군고구마", "pack://application:,,,/Data/images/Buff/Sweet.png", 3, "아이템을 사용하셨습니다"),
                new("exp-e2", BuffCategory.Exp, "클럽 버프 E-2", TimeSpan.FromMinutes(30), "클럽 상점 버프 Type E-2", "pack://application:,,,/Data/images/Buff/Club.png", 99, "아이템을 사용하셨습니다"),
                new("exp-e1", BuffCategory.Exp, "클럽 버프 E-1", TimeSpan.FromMinutes(30), "클럽 상점 버프 Type E-1", "pack://application:,,,/Data/images/Buff/Club.png", 99, "아이템을 사용하셨습니다"),
            };
        }

        /// <summary>위치 조정 미리보기용: 모든 버프가 켜졌을 때의 표시 목록 (레어 → 경험치 순).</summary>
        public static List<BuffDisplayItem> CreatePreviewItems()
        {
            var result = new List<BuffDisplayItem>();
            foreach (var definition in CreateDefinitions()
                .OrderBy(d => d.Category)
                .ThenBy(d => d.SortOrder)
                .ThenBy(d => d.DisplayName, StringComparer.Ordinal))
            {
                result.Add(new BuffDisplayItem(
                    definition.DisplayName,
                    "30:00",
                    definition.IconSource,
                    definition.SortOrder,
                    definition.Category == BuffCategory.Rare));
            }

            return result;
        }

        private enum BuffCategory
        {
            Rare,
            Exp
        }

        private sealed class BuffDefinition
        {
            public BuffDefinition(string key, BuffCategory category, string displayName, TimeSpan duration, string contains, string iconUri, int sortOrder, params string[] requiredTokens)
            {
                Key = key;
                Category = category;
                DisplayName = displayName;
                Duration = duration;
                Contains = contains;
                IconSource = CreateImage(iconUri);
                SortOrder = sortOrder;
                RequiredTokens = requiredTokens ?? Array.Empty<string>();
            }

            public string Key { get; }
            public BuffCategory Category { get; }
            public string DisplayName { get; }
            public TimeSpan Duration { get; }
            public string Contains { get; }
            public ImageSource IconSource { get; }
            public int SortOrder { get; }
            public IReadOnlyList<string> RequiredTokens { get; }

            public bool IsMatch(string text)
            {
                if (!text.Contains(Contains, StringComparison.Ordinal))
                {
                    return false;
                }

                for (int i = 0; i < RequiredTokens.Count; i++)
                {
                    if (!text.Contains(RequiredTokens[i], StringComparison.Ordinal))
                    {
                        return false;
                    }
                }

                return true;
            }
        }

        private sealed class BuffTrackerState
        {
            public long MagicEyeRemainingSeconds { get; set; }
            public DateTimeOffset SavedAt { get; set; }
        }

        public sealed class BuffDisplayItem : System.ComponentModel.INotifyPropertyChanged
        {
            private string _remainingText;

            public BuffDisplayItem(string displayName, string remainingText, ImageSource iconSource, int sortOrder, bool isRare = false)
            {
                DisplayName = displayName;
                _remainingText = remainingText;
                IconSource = iconSource;
                SortOrder = sortOrder;
                IsRare = isRare;
            }

            public string DisplayName { get; }

            /// <summary>남은 시간 텍스트. 매초 제자리 갱신되어 컬렉션 재구성 없이 표시가 바뀐다.</summary>
            public string RemainingText
            {
                get => _remainingText;
                set
                {
                    if (_remainingText == value) return;
                    _remainingText = value;
                    PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(RemainingText)));
                    PropertyChanged?.Invoke(this, new System.ComponentModel.PropertyChangedEventArgs(nameof(Urgency)));
                }
            }

            /// <summary>남은 시간에 따른 타일 색: 1분 아래 "Last"(빨강), 3분 아래 "Soon"(주황), 그 밖에는 빈 문자열.</summary>
            public string Urgency
            {
                get
                {
                    // FormatRemaining은 1시간 아래를 "mm:ss"로 쓴다 — 콜론이 둘이면 1시간 이상
                    string[] parts = _remainingText.Split(':');
                    if (parts.Length != 2 || !int.TryParse(parts[0], out int minutes))
                        return string.Empty;
                    return minutes < 1 ? "Last" : minutes < 3 ? "Soon" : string.Empty;
                }
            }

            public ImageSource IconSource { get; }
            public int SortOrder { get; }
            public bool IsRare { get; }

            public event System.ComponentModel.PropertyChangedEventHandler? PropertyChanged;
        }

        private static BitmapImage CreateImage(string uri)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(uri, UriKind.Absolute);
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.EndInit();
            if (image.CanFreeze)
                image.Freeze();
            return image;
        }
    }
}
