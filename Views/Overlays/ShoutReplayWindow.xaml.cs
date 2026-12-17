using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading.Tasks;
using System.Threading;
using System.Windows.Controls;
using TWChatOverlay.Models;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    public partial class ShoutReplayWindow : OverlayWindowBase
    {
        private static readonly Regex DivLogRegex = new("<div\\s+class=\"log\\s+shout\"[^>]*>(?<text>.*?)</div>", RegexOptions.IgnoreCase | RegexOptions.Compiled);
        private static readonly Regex ShoutTrailingUserIdRegex = new(@"\[(?<id>[^\[\]]+)\]\s*$", RegexOptions.Compiled);
        private readonly ChatSettings _settings;
        private readonly List<DateTime> _dates = new();
        private List<string> _currentLines = new();
        private DateTime _currentDate;
        private readonly SemaphoreSlim _loadGate = new(1, 1);
        private int _loadVersion;

        public ShoutReplayWindow(ChatSettings settings)
        {
            InitializeComponent();
            EnableEdgeResize(); // 투명 창이라 윈도우 기본 테두리가 없다
            _settings = settings;
            LogRichText.FontSize = _settings.ShoutReplayFontSize;
            FontSizeSlider.Value = _settings.ShoutReplayFontSize;
            FontSizeText.Text = $"{_settings.ShoutReplayFontSize:F0}px";
            Loaded += ShoutReplayWindow_Loaded;
            RefreshDates();
            if (_dates.Count > 0)
                _ = LoadDateAsync(_dates[^1]);
        }

        // 외치기 다시 보기 창은 잠금 모드와 무관하게 항상 이동 가능
        protected override bool KeepBelowSettingsHost => false;
        protected override bool DragRequiresUnlock => false;
        protected override bool PersistBoundsOnChange => false; // 드래그 끝·닫힘에 저장
        protected override ChatSettings? ResolveSettings() => _settings;

        protected override bool PersistBounds(ChatSettings settings)
        {
            settings.ShoutReplayWindowLeft = Left;
            settings.ShoutReplayWindowTop = Top;
            settings.ShoutReplayWindowWidth = Width;
            settings.ShoutReplayWindowHeight = Height;
            return true;
        }

        protected override (double? Left, double? Top, double? Width, double? Height)? StoredBounds(ChatSettings settings)
            => (settings.ShoutReplayWindowLeft, settings.ShoutReplayWindowTop, settings.ShoutReplayWindowWidth, settings.ShoutReplayWindowHeight);

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
            => TryBeginDrag(e);

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        private void FontSizeSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            if (!IsLoaded) return;

            double size = Math.Round(e.NewValue);
            _settings.ShoutReplayFontSize = size;
            LogRichText.FontSize = size;
            UpdateColumnWidths();
            FontSizeText.Text = $"{size:F0}px";
            ConfigService.SaveDeferred(_settings);
        }

        private void ShoutReplayWindow_Loaded(object sender, RoutedEventArgs e)
        {
            EnsureMouseHitTestEnabled();
            ApplyStoredBounds(_settings);
            Services.OsSnapGuard.Disable(this); // 상단 드래그 시 OS 스냅(최대화) 차단
        }

        private void RefreshDates()
        {
            _dates.Clear();
            if (!Directory.Exists(LogStoragePaths.ShoutDirectory))
                return;
            foreach (string file in Directory.EnumerateFiles(LogStoragePaths.ShoutDirectory, "*.html"))
            {
                string name = Path.GetFileNameWithoutExtension(file);
                if (DateTime.TryParseExact(name, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime d))
                    _dates.Add(d.Date);
            }
            _dates.Sort();
            DatePickerLog.DisplayDateStart = _dates.FirstOrDefault();
            DatePickerLog.DisplayDateEnd = _dates.LastOrDefault();
            DatePickerLog.BlackoutDates.Clear();
            if (_dates.Count == 0) return;
            var set = _dates.ToHashSet();
            DateTime start = _dates.First();
            DateTime end = _dates.Last();
            for (DateTime day = start; day <= end; day = day.AddDays(1))
            {
                if (!set.Contains(day))
                    DatePickerLog.BlackoutDates.Add(new System.Windows.Controls.CalendarDateRange(day));
            }
        }

        private async Task LoadDateAsync(DateTime date)
        {
            int myVersion = Interlocked.Increment(ref _loadVersion);
            await _loadGate.WaitAsync();
            LoadingOverlay.Visibility = Visibility.Visible;
            await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Render);
            try
            {
                _currentDate = date.Date;
                BtnDate.Content = _currentDate.ToString("yyyy년 M월 d일 (ddd)", CultureInfo.GetCultureInfo("ko-KR"));
                string path = Path.Combine(LogStoragePaths.ShoutDirectory, _currentDate.ToString("yyyy-MM-dd") + ".html");
                List<string> parsedLines = new();
                if (File.Exists(path))
                {
                    parsedLines = await Task.Run(() =>
                    {
                        var list = new List<string>(512);
                        // 실시간 아카이브는 1초 모아 쓰므로 읽기 전에 내려 쓴다 (마지막 외치기를 놓치지 않게)
                        AppServices.Get<ReadableLogArchiveService>().FlushAll();
                        string html = File.ReadAllText(path, Encoding.UTF8);
                        foreach (Match m in DivLogRegex.Matches(html))
                            list.Add(WebUtility.HtmlDecode(m.Groups["text"].Value));
                        return list;
                    });
                }

                // 실시간 저장 시 읽기 배치가 갈려 병합을 놓친 줄바꿈 외치기를 표시 단계에서 합친다
                parsedLines = MergeWrappedStoredShoutLines(parsedLines);

                _currentLines = parsedLines.Select(DecorateShoutEta).ToList();
                ApplyVisualStyle(); // 칸 너비를 글꼴로 재므로 줄을 놓기 전에 글꼴부터 맞춘다
                if (myVersion == _loadVersion)
                    RenderLines(SearchBox.Text, scrollToBottom: true);

                int idx = _dates.IndexOf(_currentDate);
                BtnPrev.IsEnabled = idx > 0;
                BtnNext.IsEnabled = idx >= 0 && idx < _dates.Count - 1;
                DatePickerLog.SelectedDate = _currentDate;
            }
            finally
            {
                LoadingOverlay.Visibility = Visibility.Collapsed;
                DatePopup.IsOpen = false;
                Mouse.Capture(null);
                LogRichText.IsHitTestVisible = true;
                Activate();
                _ = Dispatcher.BeginInvoke(new Action(() =>
                {
                    LogRichText.Focus();
                    Keyboard.Focus(LogRichText);
                }), DispatcherPriority.Input);
                _loadGate.Release();
            }
        }

        private static readonly Regex StoredShoutTimeRegex = new(@"^\s*\[(?<time>[^\]]+)\]\s*(?<rest>.*)$", RegexOptions.Compiled);

        /// <summary>
        /// 저장된 외치기 로그에서 줄바꿈으로 쪼개진 항목을 합친다.
        /// 같은 타임스탬프이면서 '외치기'로 시작하지 않는 줄은 앞 외치기 줄의 이어짐으로 본다.
        /// (실시간 수집 시 두 줄이 서로 다른 읽기 배치로 들어오면 병합을 놓치고 따로 저장됨)
        /// </summary>
        private static List<string> MergeWrappedStoredShoutLines(List<string> lines)
        {
            static string NormalizeTime(string value) => Regex.Replace(value ?? string.Empty, @"\s+", " ").Trim();

            var merged = new List<string>(lines.Count);
            foreach (string line in lines)
            {
                var current = StoredShoutTimeRegex.Match(line);
                if (merged.Count > 0 && current.Success)
                {
                    string rest = current.Groups["rest"].Value;
                    bool looksLikeContinuation = !rest.Contains("외치기", StringComparison.Ordinal);
                    if (looksLikeContinuation)
                    {
                        var previous = StoredShoutTimeRegex.Match(merged[^1]);
                        if (previous.Success &&
                            previous.Groups["rest"].Value.Contains("외치기", StringComparison.Ordinal) &&
                            string.Equals(NormalizeTime(previous.Groups["time"].Value), NormalizeTime(current.Groups["time"].Value), StringComparison.Ordinal))
                        {
                            merged[^1] += rest;
                            continue;
                        }
                    }
                }

                merged.Add(line);
            }

            return merged;
        }

        private void ApplyVisualStyle()
        {
            FontFamily = FontService.GetFont(_settings.FontFamily);
            FontSize = _settings.FontSize;
            try
            {
                object? converted = new BrushConverter().ConvertFromString(_settings.ShoutColor);
                LogRichText.Foreground = converted as Brush ?? Brushes.Orange;
            }
            catch { LogRichText.Foreground = Brushes.Orange; }
        }

        /// <summary>
        /// 외치기 라인 끝의 [보낸이] 대괄호에 에타 레벨/캐릭터를 덧붙인다. 메인 채팅과 동일한 방식.
        /// 프로필이 없거나 설정이 꺼져 있으면 원본을 그대로 반환한다.
        /// </summary>
        private string DecorateShoutEta(string line)
        {
            if (!_settings.ShowEtaLevel && !_settings.ShowEtaCharacter)
                return line;

            Match m = ShoutTrailingUserIdRegex.Match(line);
            if (!m.Success)
                return line;

            string rawId = m.Groups["id"].Value;
            string id = rawId.Trim();
            if (id.Length == 0)
                return line;

            if (!EtaProfileResolver.TryGetProfile(id, out var profile)
                && !EtaProfileResolver.TryGetProfile(rawId, out profile))
                return line;

            string suffix = string.Empty;
            if (_settings.ShowEtaLevel)
                suffix += $"[{profile.Level}]";
            if (_settings.ShowEtaCharacter && !string.IsNullOrWhiteSpace(profile.CharacterName))
                suffix += $"[{profile.CharacterName}]";
            if (suffix.Length == 0)
                return line;

            // 끝의 [보낸이] 대괄호 안 내용을 보존하며 접미사를 덧붙인다.
            return line.Substring(0, m.Index) + $"[{rawId}{suffix}]";
        }

        /// <summary>현재 날짜의 외치기 라인을 검색어로 필터링해 렌더한다. (파일 재로드 없이 즉시)</summary>
        /// <param name="scrollToBottom">날짜 로드처럼 최신 외치기를 보여줘야 할 때 최하단으로 스크롤.</param>
        private void RenderLines(string? filter, bool scrollToBottom = false)
        {
            // InitializeComponent 도중 TextChanged가 먼저 발생할 수 있으므로 요소 생성 여부를 확인.
            if (LogRichText is null || SearchInfo is null)
                return;

            string term = filter?.Trim() ?? string.Empty;
            bool hasFilter = term.Length > 0;

            // 시각 · 보낸이 · 내용을 세 칸으로 맞춘 표. 내용이 길면 자기 칸 안에서 줄을 바꾼다
            var rows = new TableRowGroup();
            _senders.Clear();
            int shown = 0;
            foreach (string line in _currentLines)
            {
                if (hasFilter && line.IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0)
                    continue;

                rows.Rows.Add(BuildRow(line, term));
                shown++;
            }

            _table = new Table { CellSpacing = 0 };
            for (int i = 0; i < 3; i++)
                _table.Columns.Add(new TableColumn());
            _table.RowGroups.Add(rows);
            UpdateColumnWidths();

            LogRichText.Document = new FlowDocument(_table) { PagePadding = new Thickness(0) };
            SearchInfo.Text = hasFilter ? $"{shown:N0} / {_currentLines.Count:N0}건" : $"{shown:N0}건";

            if (scrollToBottom)
            {
                // 레이아웃이 잡힌 뒤 최하단으로 스크롤해 가장 최근 외치기가 보이게 한다.
                _ = Dispatcher.BeginInvoke(new Action(() => LogRichText.ScrollToEnd()), DispatcherPriority.Loaded);
            }
        }

        // 칸 너비 (글자 크기의 배수). 보낸이 칸은 보이는 이름 가운데 가장 긴 것에 맞추되 이 범위를 넘지 않는다
        private const double TimeColumnEm = 3.6;
        private const double MinSenderColumnEm = 5;
        private const double MaxSenderColumnEm = 18;
        private const double SenderColumnGapEm = 1.4;
        private const double MinBodyColumnEm = 10;
        private const double ScrollBarRoom = 14;
        private static readonly Thickness RowPadding = new(0, 4, 0, 4);
        private readonly HashSet<string> _senders = new(StringComparer.Ordinal);
        private Table? _table;

        private void LogRichText_SizeChanged(object sender, SizeChangedEventArgs e)
        {
            if (e.WidthChanged)
                UpdateColumnWidths();
        }

        /// <summary>글자 크기 · 창 너비나 보이는 줄이 바뀌면 시각 · 보낸이 · 내용 칸의 너비를 다시 잰다.</summary>
        private void UpdateColumnWidths()
        {
            if (_table == null)
                return;

            double em = LogRichText.FontSize;
            var typeface = new Typeface(LogRichText.FontFamily, FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
            double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            double widest = 0;
            foreach (string sender in _senders)
            {
                var text = new FormattedText(sender, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, typeface, em, Brushes.White, pixelsPerDip);
                widest = Math.Max(widest, text.WidthIncludingTrailingWhitespace);
            }

            double senderWidth = Math.Clamp(widest, em * MinSenderColumnEm, em * MaxSenderColumnEm) + em * SenderColumnGapEm;
            _table.Columns[0].Width = new GridLength(em * TimeColumnEm);
            _table.Columns[1].Width = new GridLength(senderWidth);
            // RichTextBox 안의 표는 남는 너비를 * 칸이 아니라 모든 칸에 비율대로 나눠 주므로 내용 칸도 직접 잰다
            double bodyWidth = LogRichText.ActualWidth - LogRichText.Padding.Left - ScrollBarRoom - em * TimeColumnEm - senderWidth;
            _table.Columns[2].Width = new GridLength(Math.Max(em * MinBodyColumnEm, bodyWidth));
        }

        // 줄 앞의 "[ 6시 15분 49초]" 시각과, 끝의 "[아이디[레벨][캐릭터]]" 조각을 따로 칠하려고 나눈다
        private static readonly Regex LeadingTimeRegex = new(@"^\s*\[\s*(?<hour>\d+)시\s*(?<minute>\d+)분[^\]]*\]\s*", RegexOptions.Compiled);
        private static readonly Regex ShoutPrefixRegex = new(@"^\s*외치기\s*:\s*", RegexOptions.Compiled);
        private static readonly Regex ShoutKindTailRegex = new(@"\s*\b(?:From|Click)\s*$", RegexOptions.Compiled);
        private static readonly Regex TrailingIdBlockRegex = new(@"\[(?<id>[^\[\]]+)(?<deco>(?:\[[^\[\]]*\])*)\]\s*$", RegexOptions.Compiled);
        private static readonly Regex EtaLevelTokenRegex = new(@"^\[(?<level>\d+)\]$", RegexOptions.Compiled);
        private static readonly Regex DecoTokenRegex = new(@"\[[^\[\]]*\]", RegexOptions.Compiled);
        // 무료는 "From [보낸이]", 유료는 "Click [보낸이]"로 끝난다. 에타 표시를 붙이면 대괄호가 겹치므로 안쪽은 느슨하게 본다
        private static readonly Regex FreeShoutTailRegex = new(@"\bFrom\s*\[.*\]\s*$", RegexOptions.Compiled);
        private static readonly Regex PaidShoutTailRegex = new(@"\bClick\s*\[.*\]\s*$", RegexOptions.Compiled);

        /// <summary>
        /// 한 줄을 "시:분 · [보낸이][레벨] · 내용" 세 칸으로 놓는다. 무료 / 유료 / 공지는 내용 색으로 구분하므로 "외치기 :"와 From · Click 은 빼고,
        /// 아이디 · 에타 레벨은 채팅창과 같은 설정 색으로 칠한다.
        /// </summary>
        private TableRow BuildRow(string line, string term)
        {
            var time = new Paragraph();
            var sender = new Paragraph();
            var body = new Paragraph();
            Brush? bodyBrush = ResolveShoutBodyBrush(line);

            string rest = line;
            Match clock = LeadingTimeRegex.Match(rest);
            if (clock.Success)
            {
                string text = $"{int.Parse(clock.Groups["hour"].Value):00}:{int.Parse(clock.Groups["minute"].Value):00}";
                var run = new Run(text);
                run.SetResourceReference(TextElement.ForegroundProperty, "OverlayHintTextBrush");
                time.Inlines.Add(run);
                rest = rest.Substring(clock.Length);
            }

            rest = ShoutPrefixRegex.Replace(rest, string.Empty);
            Match tail = TrailingIdBlockRegex.Match(rest);
            if (tail.Success)
            {
                AppendSender(sender, tail, term);
                rest = ShoutKindTailRegex.Replace(rest.Substring(0, tail.Index), string.Empty);
            }
            AppendHighlighted(body, rest, term, bodyBrush);

            var row = new TableRow();
            foreach (Paragraph cell in new[] { time, sender, body })
                row.Cells.Add(new TableCell(cell) { Padding = RowPadding });
            return row;
        }

        private void AppendSender(Paragraph para, Match tail, string term)
        {
            string id = $"[{tail.Groups["id"].Value}]";
            _senders.Add(id + tail.Groups["deco"].Value);
            AppendHighlighted(para, id, term, ChatBrushResolver.ToBrush(_settings.SenderIdColor), FontWeights.SemiBold);

            foreach (Match deco in DecoTokenRegex.Matches(tail.Groups["deco"].Value))
            {
                Match level = EtaLevelTokenRegex.Match(deco.Value);
                if (level.Success && int.TryParse(level.Groups["level"].Value, out int value))
                {
                    // 채팅창 레벨 알약과 같은 구간 색
                    AppendHighlighted(para, deco.Value, term, ChatBrushResolver.ToBrush(ChatLineComposer.EtaLevelRangeHex(value, _settings)), FontWeights.SemiBold);
                    continue;
                }

                AppendHighlighted(para, deco.Value, term, ChatBrushResolver.ToBrush(_settings.EtaCharacterColor));
            }
        }

        /// <summary>본문 색 — 채팅창 설정 그대로 무료 / 유료 / 공지를 구분한다.</summary>
        private static Brush? ResolveShoutBodyBrush(string line)
        {
            ChatSettings? settings = AppServices.Get<ChatSettings>();
            if (settings == null)
                return null;

            string hex = FreeShoutTailRegex.IsMatch(line) ? settings.FreeShoutColor
                : PaidShoutTailRegex.IsMatch(line) ? settings.PaidShoutColor
                : settings.NoticeShoutColor;
            return ChatBrushResolver.ToBrush(hex);
        }

        /// <summary>글 조각을 넣는다. 검색어와 일치하는 부분은 강조한다.</summary>
        private static void AppendHighlighted(Paragraph para, string text, string term, Brush? brush, FontWeight? weight = null)
        {
            Run Plain(string value)
            {
                var run = new Run(value) { Foreground = brush };
                if (weight.HasValue)
                    run.FontWeight = weight.Value;
                return run;
            }

            int start = 0;
            while (term.Length > 0)
            {
                int idx = text.IndexOf(term, start, StringComparison.OrdinalIgnoreCase);
                if (idx < 0)
                    break;

                if (idx > start)
                    para.Inlines.Add(Plain(text.Substring(start, idx - start)));

                para.Inlines.Add(new Run(text.Substring(idx, term.Length))
                {
                    Background = new SolidColorBrush(Color.FromArgb(180, 255, 220, 0)),
                    Foreground = Brushes.Black,
                    FontWeight = FontWeights.Bold
                });

                start = idx + term.Length;
            }

            if (start < text.Length)
                para.Inlines.Add(Plain(text.Substring(start)));
        }

        private void SearchBox_TextChanged(object sender, TextChangedEventArgs e)
        {
            RenderLines(SearchBox.Text);
        }

        private void SearchBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                SearchBox.Clear();
                e.Handled = true;
            }
        }

        private void Prev_Click(object sender, RoutedEventArgs e)
        {
            int idx = _dates.IndexOf(_currentDate);
            if (idx > 0) _ = LoadDateAsync(_dates[idx - 1]);
        }

        private void Next_Click(object sender, RoutedEventArgs e)
        {
            int idx = _dates.IndexOf(_currentDate);
            if (idx >= 0 && idx < _dates.Count - 1) _ = LoadDateAsync(_dates[idx + 1]);
        }

        private void Date_Click(object sender, RoutedEventArgs e) => DatePopup.IsOpen = true;

        private void DatePickerLog_SelectedDateChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            if (DatePickerLog.SelectedDate is DateTime d && _dates.Contains(d.Date))
            {
                _ = LoadDateAsync(d.Date);
                DatePopup.IsOpen = false;
            }
        }

        private void LogArea_PreviewMouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (!IsActive)
                Activate();
            LogRichText.Focus();
        }

        private void LogRichText_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if (sender is not DependencyObject root)
                return;

            ScrollViewer? sv = FindDescendant<ScrollViewer>(root);
            if (sv == null)
                return;

            // LineUp/LineDown은 글자 크기와 상관없이 16px라 한 줄도 못 움직인다. 윈도우 휠 설정의 줄 수만큼 움직인다 (음수면 한 화면)
            int lines = SystemParameters.WheelScrollLines;
            double rowHeight = LogRichText.FontSize * LogRichText.FontFamily.LineSpacing + RowPadding.Top + RowPadding.Bottom;
            double step = lines < 0 ? sv.ViewportHeight : lines * rowHeight;
            sv.ScrollToVerticalOffset(sv.VerticalOffset - step * e.Delta / Mouse.MouseWheelDeltaForOneLine);
            sv.UpdateLayout(); // 빠르게 굴릴 때 다음 휠이 옮긴 자리에서 이어지게 바로 반영한다

            e.Handled = true;
        }

        private static T? FindDescendant<T>(DependencyObject root) where T : DependencyObject
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is T found)
                    return found;

                T? nested = FindDescendant<T>(child);
                if (nested != null)
                    return nested;
            }
            return null;
        }

        private void EnsureMouseHitTestEnabled()
        {
            IntPtr hwnd = new WindowInteropHelper(this).EnsureHandle();
            int exStyle = NativeMethods.GetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE);
            int cleared = exStyle & ~NativeMethods.WS_EX_TRANSPARENT;
            if (cleared != exStyle)
            {
                NativeMethods.SetWindowLong(hwnd, NativeMethods.GWL_EXSTYLE, cleared);
            }
        }
    }
}
