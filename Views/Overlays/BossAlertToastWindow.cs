using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using TWChatOverlay.Models;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// 필드 보스 알림 팝업. 던전 도우미 알림 창과 같은 시각 언어(가운데 민트 타이틀 + 굵은 본문)로
    /// "필드 보스 / 아칸 등장 3분 전"을 표시하고, 보스 출현 5초 후 자동으로 닫힌다.
    /// 창은 보스마다 하나씩 쓴다. 같은 보스의 이후 알림(1분 전/5초 전)은 그 창의 문구만 갱신하고,
    /// 다른 보스의 알림은 새 창으로 떠서 알림 스택에 함께 쌓인다
    /// (창이 하나뿐이면 입장 가능 카운트다운 도중 다른 보스 알림이 오면서 카운트다운이 사라진다).
    /// 잠금 해제 모드에서 위치를 조정할 수 있고, 위치는 설정에 저장된다.
    /// </summary>
    public sealed class BossAlertToastWindow : ToastWindowBase
    {
        private static readonly Dictionary<string, BossAlertToastWindow> Instances = new(StringComparer.Ordinal);
        private string _bossKey = string.Empty;

        private readonly ToastCard _card;
        private readonly TextBlock _bodyText;
        /// <summary>문구 앞의 보스 이름 — 민트로 강조해 어느 보스인지 먼저 눈에 들어오게 한다.</summary>
        private string _bossName = string.Empty;
        private readonly DispatcherTimer _countdownTimer;
        private DateTime _countdownOccurrence;
        private string _countdownBossName = string.Empty;
        private string? _lastCountdownText;
        /// <summary>지금 폭을 맞춰 둔 문구 (숫자를 뺀 꼴).</summary>
        private string? _reservedPhrase;
        private TimeSpan? _entryWindow;
        private ChatSettings? _settings;
        /// <summary>입장형 알림(자료의 wording: "entry")이면 '등장' 대신 '입장'으로 쓴다.</summary>
        private bool _entryWording;
        private string SpawnWord => _entryWording ? "입장" : "등장";
        private string SpawnNowText => _entryWording ? "입장 가능!" : "등장!";

        public BossAlertToastWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            // 크기는 문구에 맞춰 잡힌다 (글자 크기는 잠금 해제 인스펙터에서). 카운트다운 숫자가 바뀔 때마다
            // 폭이 흔들리지 않게 흔한 문구("혼란한 대지 입장 가능 3분 59초")가 들어갈 만큼은 최소 폭으로 잡아 둔다.
            SizeToContent = SizeToContent.WidthAndHeight;
            MinWidth = 320;
            UseLayoutRounding = true;

            _bodyText = new TextBlock
            {
                FontSize = 18,
                FontWeight = FontWeights.Bold,
                TextTrimming = TextTrimming.CharacterEllipsis,
            };

            _card = new ToastCard { Header = "필드 보스", Content = _bodyText };
            Content = _card;
            ApplyTone("TextBrush");

            // 잠금 해제 모드에서만 드래그로 이동 (크기는 설정에 저장, 위치는 알림 스택이 관리)
            _card.MouseLeftButtonDown += RootBorder_MouseLeftButtonDown;

            // 1초 간격 타이머는 UI가 잠깐 바쁘면 틱이 밀려 숫자가 2~3초씩 건너뛴다.
            // 200ms 간격 + Render 우선순위로 촘촘히 확인하되, 표시할 초가 바뀔 때만 텍스트를 갱신한다.
            _countdownTimer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(200) };
            _countdownTimer.Tick += (_, _) => UpdateCountdownText();
        }

        /// <summary>본문 색을 바꾼다. 위험(곧 등장) 색이면 왼쪽 띠도 함께 붉어진다.</summary>
        private void ApplyTone(string textBrushKey)
        {
            _bodyText.SetResourceReference(TextBlock.ForegroundProperty, textBrushKey);
            _card.SetResourceReference(Control.BorderBrushProperty,
                textBrushKey == "OverlayDangerTextBrush" ? textBrushKey : "OverlayAccentBorderBrush");
        }

        /// <summary>
        /// 초 단위 카운트다운 시작 ("아칸 등장 59초 전" → … → "곧 등장! 5초"부터 붉은색).
        /// entryWindow가 있으면(혼란한 대지) 등장 후 그 시간 동안 입장 가능 카운트다운을 이어서 표시한다.
        /// </summary>
        public void StartCountdown(string bossName, DateTime occurrence, TimeSpan? entryWindow = null, bool entryWording = false)
        {
            _entryWording = entryWording;
            _countdownBossName = bossName;
            _bossName = bossName ?? string.Empty;
            _countdownOccurrence = occurrence;
            _entryWindow = entryWindow;
            _lastCountdownText = null;
            UpdateCountdownText();
            _countdownTimer.Start();
        }

        private void UpdateCountdownText()
        {
            TimeSpan remaining = _countdownOccurrence - DateTime.Now;
            if (remaining <= TimeSpan.Zero)
            {
                if (_entryWindow is TimeSpan entryWindow)
                {
                    // 등장 후: 입장 가능 시간 카운트다운 (혼란한 대지 4분·파멸의 기원 6분)
                    TimeSpan entryRemaining = _countdownOccurrence + entryWindow - DateTime.Now;
                    if (entryRemaining <= TimeSpan.Zero)
                    {
                        _countdownTimer.Stop();
                        SetCountdownText($"{_countdownBossName} 입장 종료", highlightName: true);
                        ApplyTone("TextBrush");
                        return;
                    }

                    int entrySeconds = (int)Math.Ceiling(entryRemaining.TotalSeconds);
                    string entryText = entrySeconds >= 60
                        ? $"{entrySeconds / 60}분 {entrySeconds % 60:00}초"
                        : $"{entrySeconds}초";
                    if (SetCountdownText($"{_countdownBossName} 입장 가능 {entryText}", highlightName: false)) // 줄 전체가 민트
                        ApplyTone("OverlayTitleAccentTextBrush");
                    return;
                }

                _countdownTimer.Stop();
                SetCountdownText($"{_countdownBossName} {SpawnNowText}", highlightName: false); // 줄 전체가 붉은색
                ApplyTone("OverlayDangerTextBrush");
                return;
            }

            int totalSeconds = (int)Math.Ceiling(remaining.TotalSeconds);
            if (totalSeconds <= 5)
            {
                // 등장 임박: "곧 등장!" + 초 카운트다운 (5초 → 1초)
                if (SetCountdownText($"{_countdownBossName} 곧 {SpawnWord}! {totalSeconds}초", highlightName: false))
                    ApplyTone("OverlayDangerTextBrush");
            }
            else
            {
                if (SetCountdownText($"{_countdownBossName} {SpawnWord} {totalSeconds}초 전", highlightName: true))
                    ApplyTone("TextBrush");
            }
        }

        /// <summary>표시할 문구가 바뀌었을 때만 갱신한다 (200ms 틱마다 불필요한 레이아웃 방지). 바뀌었으면 true.</summary>
        private bool SetCountdownText(string text, bool highlightName)
        {
            if (string.Equals(_lastCountdownText, text, StringComparison.Ordinal))
                return false;

            _lastCountdownText = text;
            ReserveCountdownWidth(text);
            SetBody(text, highlightName);
            return true;
        }

        /// <summary>
        /// 가운데 놓인 본문이 초가 바뀔 때마다 좌우로 떨리지 않게, 문구가 바뀔 때 한 번 가장 넓은 숫자로 폭을 재어 잡아 둔다.
        /// 잡아 둔 폭 안에서는 왼쪽부터 쓴다 (숫자 폭이 글자마다 다른 글꼴이 있다).
        /// </summary>
        private void ReserveCountdownWidth(string text)
        {
            string phrase = string.Concat(text.Where(static c => !char.IsAsciiDigit(c)));
            if (string.Equals(_reservedPhrase, phrase, StringComparison.Ordinal))
                return;

            _reservedPhrase = phrase;
            _bodyText.MinWidth = 0;
            _bodyText.TextAlignment = TextAlignment.Left;
            double width = 0;
            for (char digit = '0'; digit <= '9'; digit++)
            {
                SetBody(string.Concat(text.Select(c => char.IsAsciiDigit(c) ? digit : c)), highlightName: false);
                _bodyText.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                width = Math.Max(width, _bodyText.DesiredSize.Width);
            }
            _bodyText.MinWidth = width;
        }

        private void ReleaseCountdownWidth()
        {
            _reservedPhrase = null;
            _bodyText.MinWidth = 0;
            _bodyText.ClearValue(TextBlock.TextAlignmentProperty);
        }

        /// <summary>
        /// 본문을 쓴다. highlightName이면 앞의 보스 이름만 민트로 칠한다 ("혼란한 대지 등장 1분 전").
        /// 줄 전체에 색이 있는 상태(곧 등장 = 붉은색, 입장 가능 = 민트)에서는 이름도 그 색을 따른다.
        /// </summary>
        private void SetBody(string text, bool highlightName)
        {
            _bodyText.Inlines.Clear();
            string name = _bossName;
            if (highlightName && name.Length > 0 && text.StartsWith(name, StringComparison.Ordinal))
            {
                var nameRun = new System.Windows.Documents.Run(name);
                nameRun.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "OverlayTitleAccentTextBrush");
                _bodyText.Inlines.Add(nameRun);
                _bodyText.Inlines.Add(new System.Windows.Documents.Run(text.Substring(name.Length)));
                return;
            }
            _bodyText.Inlines.Add(new System.Windows.Documents.Run(text));
        }

        /// <summary>수명이 다하면 페이드 없이 바로 닫는다 (기존 동작).</summary>
        protected override void OnAutoCloseElapsed()
        {
            try { Close(); } catch { }
        }

        protected override void OnClosed(EventArgs e)
        {
            try { _countdownTimer.Stop(); } catch { }
            if (Instances.TryGetValue(_bossKey, out var mine) && ReferenceEquals(mine, this))
            {
                Instances.Remove(_bossKey);
            }
            base.OnClosed(e);
        }

        // 알림 스택이 위치를 정하므로 설정 창 아래 배치 등록은 하지 않는다 (기존 동작 유지)
        protected override bool KeepBelowSettingsHost => false;
        protected override bool UseToolWindowStyle => true;
        /// <summary>표시만 하는 알림. 잠금 중엔 클릭이 아래 게임으로 간다.</summary>
        protected override bool PassthroughWhenLocked => true;
        protected override ChatSettings? ResolveSettings() => _settings;

        private void RootBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!IsVisible) return;
            TryBeginDrag(e);
        }

        /// <summary>위치는 통합 알림 스택(앵커)이, 크기는 문구가 정하므로 창이 저장할 것은 없다.</summary>
        protected override bool PersistBounds(ChatSettings settings) => false;

        /// <summary>알림 문구 설정. 5초 전(등장 임박)은 붉은색으로 강조한다.</summary>
        public void SetAlert(string bossName, string label, bool entryWording = false)
        {
            bool imminent = string.Equals(label, "5초 전", StringComparison.Ordinal);
            _entryWording = entryWording;
            _bossName = bossName ?? string.Empty;
            ReleaseCountdownWidth();
            SetBody(imminent ? $"{bossName} 곧 {SpawnWord}!" : $"{bossName} {SpawnWord} {label}", highlightName: !imminent);
            if (imminent)
                ApplyTone("OverlayDangerTextBrush");
            else
                ApplyTone("TextBrush");
        }

        /// <summary>잠금 해제 인스펙터에서 폰트 크기 변경 시 즉시 반영.</summary>
        public void SetFontSize(double size)
        {
            _bodyText.FontSize = size;
            ReleaseCountdownWidth();
        }

        /// <summary>
        /// 알림 팝업 표시(싱글턴 재사용). 보스 출현 시각 + 5초에 자동으로 닫는다.
        /// 이후 단계 알림이 오면 문구를 갱신하고 닫힘 시각을 다시 계산한다.
        /// </summary>
        public static void ShowAlert(string bossName, string label, DateTime occurrence, ChatSettings? settings, TimeSpan? entryWindow = null, bool entryWording = false)
        {
            if (AppServices.Get<TrayAllWindowsService>().IsTrayed)
                return; // 트레이 최소화 중에는 알림 창을 띄우지 않는다

            try
            {
                var window = EnsureInstance(bossName, settings);
                // 3분 전: 정적 문구를 5초만 표시 후 닫는다. 1분 전부터는 초 단위 카운트다운.
                bool isThreeMinute = string.Equals(label, "3분 전", StringComparison.Ordinal);
                if (isThreeMinute)
                {
                    window._countdownTimer.Stop();
                    window.SetAlert(bossName, label, entryWording);
                }
                else
                {
                    window.StartCountdown(bossName, occurrence, entryWindow, entryWording);
                }

                // 닫힘 시각: 3분 전은 5초 뒤, 입장 카운트다운은 입장 종료 후 3초, 그 외는 출현 5초 후
                TimeSpan lifetime = isThreeMinute
                    ? TimeSpan.FromSeconds(5)
                    : entryWindow is TimeSpan entry
                        ? occurrence + entry + TimeSpan.FromSeconds(3) - DateTime.Now
                        : occurrence.AddSeconds(5) - DateTime.Now;
                if (lifetime < TimeSpan.FromSeconds(5))
                    lifetime = TimeSpan.FromSeconds(5);
                window.StartAutoClose(lifetime);

                ShowAtStoredPosition(window, settings);
                TopmostWindowHelper.BringToTopmost(window);
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to show boss alert toast.", ex);
            }
        }

        /// <summary>설정 슬라이더 변경을 열려 있는 알림 창에 즉시 반영한다.</summary>
        public static void ApplyFontSize(double size)
        {
            try
            {
                foreach (var window in Instances.Values)
                    window.SetFontSize(size);
            }
            catch { }
        }

        /// <summary>보스마다 창 하나. 같은 보스의 다음 단계 알림은 그 창을 다시 쓰고, 다른 보스는 새 창을 얻는다.</summary>
        private static BossAlertToastWindow EnsureInstance(string bossName, ChatSettings? settings)
        {
            string key = bossName ?? string.Empty;
            if (!Instances.TryGetValue(key, out var window) || !window.IsLoaded)
            {
                window = new BossAlertToastWindow { _bossKey = key };
                Instances[key] = window;
            }

            if (settings != null)
            {
                window._settings = settings;
                window.SetFontSize(settings.BossAlertToastFontSize);
            }
            return window;
        }

        private static void ShowAtStoredPosition(BossAlertToastWindow window, ChatSettings? settings)
        {
            // 크기는 문구에 맞춰 잡힌다 (예전에 저장된 420x72 고정 크기는 더 쓰지 않는다)
            bool needsShow = !window.IsVisible;

            // 통합 알림 스택: 자리를 먼저 받고 그 자리에서 보인다 (Show 뒤에 붙이면 겹칠 수 있다)
            var (left, top) = AppServices.Get<ToastStackService>().Attach(window);
            window.BeginAnimation(TopProperty, null); // 스택 재배치 애니메이션이 Top을 잡고 있으면 직접 대입이 무시된다
            window.Left = left;
            window.Top = top;

            if (needsShow)
                window.Show();
        }
    }
}
