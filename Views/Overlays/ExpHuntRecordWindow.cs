using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using TWChatOverlay.Models;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// 사냥 기록 창. 고른 날의 합계를 큰 타일로, 판들을 하루 시간축 위의 막대(가로 = 사냥한 시간대, 세로 = 번 경험치)와 한 판 한 줄 타일로 보여준다.
    /// 최고 판만 민트로 드러내고 나머지는 물러나 있게 한다. 기록은 <see cref="ExpHuntSessionService"/>가 쌓아 둔 요약 파일에서 읽는다.
    /// </summary>
    public sealed class ExpHuntRecordWindow : OverlayWindowBase
    {
        private static ExpHuntRecordWindow? _instance;
        private static readonly CultureInfo Korean = CultureInfo.GetCultureInfo("ko-KR");

        /// <summary>날짜 목록에 둘 날 수.</summary>
        private const int MaxDays = 90;
        private const double ContentWidth = 516;
        private const double ChartWidth = ContentWidth - 32;   // 타일 안쪽 폭
        private const double BarAreaHeight = 72, ChartHeight = BarAreaHeight + 22;
        private const double RowsMaxHeight = 290;
        private const double BaseFont = 15;
        private const double MinFont = 11, MaxFont = 26;

        private readonly ExpHuntSessionService _service;
        private readonly ChatSettings? _settings;

        private readonly Border _root;
        private readonly Button _smallerButton;
        private readonly Button _biggerButton;
        private readonly Button _dateButton;
        private readonly Button _prevButton;
        private readonly Button _nextButton;
        private readonly Popup _datePopup;
        private readonly ListBox _dayList;
        private readonly Grid _summary;
        private readonly Canvas _chart;
        private readonly Border _chartTile;
        private readonly StackPanel _rowsPanel;
        private readonly Border _tooltip;
        private readonly TextBlock _tooltipTitle;
        private readonly TextBlock _tooltipValue;
        private readonly TextBlock _tooltipDetail;

        private List<ExpHuntSession> _all = new();
        private List<DateTime> _days = new();
        private DateTime _selectedDay;
        private double _fontSize = 15;

        protected override bool UseToolWindowStyle => true;
        /// <summary>기록만 보는 창이라 잠금 상태에서도 끌어 옮길 수 있게 둔다.</summary>
        protected override bool DragRequiresUnlock => false;
        protected override bool PersistBoundsOnChange => false; // 드래그 끝·닫힘에 저장
        protected override ChatSettings? ResolveSettings() => _settings ?? base.ResolveSettings();

        protected override bool PersistBounds(ChatSettings settings)
        {
            settings.ExpHuntRecordWindowLeft = Left;
            settings.ExpHuntRecordWindowTop = Top;
            return true;
        }

        protected override (double? Left, double? Top, double? Width, double? Height)? StoredBounds(ChatSettings settings)
            => (settings.ExpHuntRecordWindowLeft, settings.ExpHuntRecordWindowTop, null, null);

        private ExpHuntRecordWindow(ExpHuntSessionService service, ChatSettings? settings)
        {
            _service = service;
            _settings = settings;
            _fontSize = settings?.ExpHuntRecordFontSize ?? BaseFont;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            Title = "사냥 기록";

            // ── 윗줄: 이름 · 날짜 알약 · 글자 크기 · 닫기 ──
            _smallerButton = OverlayTiles.MakePlainButton("A−", "글자 작게", () => ApplyFontSize(_fontSize - 1));
            _biggerButton = OverlayTiles.MakePlainButton("A+", "글자 크게", () => ApplyFontSize(_fontSize + 1));
            Button close = OverlayChrome.MakeCloseButton(() => Close());
            close.VerticalAlignment = VerticalAlignment.Center;
            var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            tools.Children.Add(_smallerButton);
            tools.Children.Add(_biggerButton);
            tools.Children.Add(close);

            _prevButton = OverlayTiles.MakeArrowButton(next: false, "이전 기록 날짜", () => MoveDay(-1));
            _nextButton = OverlayTiles.MakeArrowButton(next: true, "다음 기록 날짜", () => MoveDay(+1));
            _dateButton = OverlayTiles.MakePlainButton("-", "날짜 고르기", () => _datePopup!.IsOpen = !_datePopup.IsOpen);
            _dateButton.FontSize = 14;
            _dateButton.FontWeight = FontWeights.Bold;
            _dateButton.SetResourceReference(ForegroundProperty, "TextBrush");
            var datePanel = new StackPanel { Orientation = Orientation.Horizontal };
            datePanel.Children.Add(_prevButton);
            datePanel.Children.Add(_dateButton);
            datePanel.Children.Add(_nextButton);
            Border datePill = OverlayTiles.MakeTile(datePanel, new Thickness(4, 1, 4, 1));
            datePill.CornerRadius = new CornerRadius(16);
            datePill.HorizontalAlignment = HorizontalAlignment.Center;

            TextBlock title = OverlayTiles.MakeText("사냥 기록", 16, "TextBrush", bold: true);
            title.Margin = new Thickness(6, 0, 0, 0);
            var header = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            header.Children.Add(title);
            header.Children.Add(datePill);
            header.Children.Add(tools);

            _dayList = new ListBox { Width = 250, MaxHeight = 360, BorderThickness = new Thickness(0), Background = Brushes.Transparent, Padding = new Thickness(0) };
            ScrollViewer.SetHorizontalScrollBarVisibility(_dayList, ScrollBarVisibility.Disabled);
            _dayList.SetResourceReference(ForegroundProperty, "TextBrush");

            _datePopup = OverlayTiles.MakePopup(_dateButton, _dayList);
            header.Children.Add(_datePopup);

            _dayList.SelectionChanged += (_, _) =>
            {
                if (_dayList.SelectedItem is ListBoxItem item && item.Tag is DateTime day && day != _selectedDay)
                {
                    _selectedDay = day;
                    _datePopup.IsOpen = false;
                    RenderDay();
                }
            };

            // ── 요약: 큰 합계 타일 + 작은 타일 둘 ──
            _summary = new Grid { Margin = new Thickness(0, 0, 0, OverlayTiles.Gap) };
            _summary.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
            _summary.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            _summary.RowDefinitions.Add(new RowDefinition());
            _summary.RowDefinitions.Add(new RowDefinition());

            // ── 시간대 막대 ──
            _chart = new Canvas { Width = ChartWidth, Height = ChartHeight, Background = Brushes.Transparent };
            _chart.MouseLeave += (_, _) => HideTooltip();
            _tooltipTitle = new TextBlock { FontSize = 11 };
            _tooltipTitle.SetResourceReference(TextBlock.ForegroundProperty, "OverlayMutedTextBrush");
            _tooltipValue = new TextBlock { FontSize = 13, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 1, 0, 1) };
            _tooltipValue.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            _tooltipDetail = new TextBlock { FontSize = 11 };
            _tooltipDetail.SetResourceReference(TextBlock.ForegroundProperty, "OverlayMutedTextBrush");
            var tooltipStack = new StackPanel();
            tooltipStack.Children.Add(_tooltipTitle);
            tooltipStack.Children.Add(_tooltipValue);
            tooltipStack.Children.Add(_tooltipDetail);
            _tooltip = new Border
            {
                Child = tooltipStack,
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(9, 6, 9, 7),
                BorderThickness = new Thickness(1),
                Visibility = Visibility.Collapsed,
                IsHitTestVisible = false,
            };
            _tooltip.SetResourceReference(Border.BackgroundProperty, "OverlayWindowBackgroundBrush");
            _tooltip.SetResourceReference(Border.BorderBrushProperty, "OverlayWindowBorderBrush");

            _chartTile = OverlayTiles.MakeTile(_chart, new Thickness(16, 14, 16, 8));
            _chartTile.Margin = new Thickness(0, 0, 0, OverlayTiles.Gap);
            Panel.SetZIndex(_chartTile, 1); // 말풍선이 위 타일에 가리지 않게

            // ── 판 목록 ──
            _rowsPanel = new StackPanel();
            var rowScroll = new ScrollViewer { MaxHeight = RowsMaxHeight, Content = _rowsPanel };
            rowScroll.SetResourceReference(StyleProperty, "OverlayPanelScrollStyle");
            rowScroll.Padding = new Thickness(0);

            TextBlock footnote = OverlayTiles.MakeText("3분 넘게 사냥하고 100억 넘게 벌면 한 판으로 남습니다 · 채팅 로그 기준", 11, "OverlayHintTextBrush");
            footnote.HorizontalAlignment = HorizontalAlignment.Center;
            footnote.Margin = new Thickness(0, 10, 0, 0);

            var body = new StackPanel { Width = ContentWidth };
            body.Children.Add(header);
            body.Children.Add(_summary);
            body.Children.Add(_chartTile);
            body.Children.Add(rowScroll);
            body.Children.Add(footnote);
            _root = OverlayTiles.MakeWindow(body, new Thickness(14, 12, 14, 12));
            Content = _root;

            // 저장된 자리가 있으면 거기서 열고(Manual), 없으면 화면 가운데(CenterScreen)
            ApplyStoredBounds(ResolveSettings());

            // 창 어디를 잡아도 옮길 수 있다. 버튼·목록·스크롤은 눌려야 하므로 가로채지 않는다
            PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (OverlayChrome.IsOnInteractiveControl(e.OriginalSource as DependencyObject))
                    return;
                TryBeginDrag(e, markHandled: true);
            };

            _service.SessionsChanged += OnSessionsChanged;
            Closed += (_, _) =>
            {
                _service.SessionsChanged -= OnSessionsChanged;
                if (ReferenceEquals(_instance, this))
                    _instance = null;
                try { VisibilityChanged?.Invoke(false); } catch { }
            };

            ApplyScale();
            Reload();
        }

        /// <summary>창이 열리거나 닫힐 때 (메뉴 바 버튼 표시용).</summary>
        public static event Action<bool>? VisibilityChanged;

        /// <summary>메뉴 버튼: 떠 있으면 닫고, 없으면 연다.</summary>
        public static void Toggle(ExpHuntSessionService service, ChatSettings? settings = null)
        {
            if (_instance != null && _instance.IsLoaded)
            {
                try { _instance.Close(); } catch { }
                return;
            }

            _instance = new ExpHuntRecordWindow(service, settings);
            _instance.Show();
            TopmostWindowHelper.BringToTopmost(_instance);
            try { VisibilityChanged?.Invoke(true); } catch { }
        }

        private void OnSessionsChanged()
            => Dispatcher.BeginInvoke(new Action(Reload));

        /// <summary>글자 크기를 바꾸고 설정에 남긴다. 창 전체가 같은 비율로 커진다.</summary>
        private void ApplyFontSize(double size)
        {
            _fontSize = Math.Max(MinFont, Math.Min(MaxFont, size));
            if (_settings != null)
            {
                _settings.ExpHuntRecordFontSize = _fontSize;
                try { ConfigService.SaveDeferred(_settings); } catch { }
            }
            ApplyScale();
        }

        private void ApplyScale()
        {
            OverlayTiles.ApplyScale(_root, _fontSize / BaseFont);
            int size = (int)Math.Round(_fontSize);
            _smallerButton.ToolTip = $"글자 작게 (지금 {size})";
            _biggerButton.ToolTip = $"글자 크게 (지금 {size})";
            _smallerButton.IsEnabled = _fontSize > MinFont;
            _biggerButton.IsEnabled = _fontSize < MaxFont;
        }

        // ===== 데이터 =====

        /// <summary>파일을 다시 읽어 날짜 목록을 만들고, 고른 날(없으면 가장 최근 날)을 그린다.</summary>
        private void Reload()
        {
            _all = _service.Load().OrderBy(static s => s.StartedAt).ToList();
            _days = _all.Select(static s => s.StartedAt.Date).Distinct().OrderByDescending(static d => d).Take(MaxDays).ToList();
            if (_selectedDay == default || !_days.Contains(_selectedDay))
                _selectedDay = _days.Count > 0 ? _days[0] : DateTime.Today;

            _dayList.Items.Clear();
            foreach (DateTime day in _days)
            {
                var runs = _all.Where(s => s.StartedAt.Date == day).ToList();
                _dayList.Items.Add(MakeDayItem(day, runs.Count, runs.Sum(static s => s.TotalExp)));
            }
            SelectDayItem();
            RenderDay();
        }

        /// <summary>날짜 목록 한 줄: 날짜 · 판 수 · 합계. 고른 날은 민트 글자.</summary>
        private ListBoxItem MakeDayItem(DateTime day, int runs, long total)
        {
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var dateText = new TextBlock { Text = day.ToString("M.d (ddd)", Korean), FontSize = 12.5 };
            var sumText = new TextBlock { Text = $"{runs}판 · {FormatExpShort(total)}", FontSize = 11.5, Margin = new Thickness(12, 0, 0, 0) };
            sumText.SetResourceReference(TextBlock.ForegroundProperty, "OverlayMutedTextBrush");
            Grid.SetColumn(sumText, 1);
            grid.Children.Add(dateText);
            grid.Children.Add(sumText);
            var item = new ListBoxItem { Content = grid, Tag = day, Padding = new Thickness(10, 5, 10, 5), BorderThickness = new Thickness(0), Background = Brushes.Transparent };
            item.SetResourceReference(ForegroundProperty, "TextBrush");
            return item;
        }

        private void SelectDayItem()
        {
            foreach (object? entry in _dayList.Items)
            {
                if (entry is ListBoxItem item && item.Tag is DateTime day && day == _selectedDay)
                {
                    _dayList.SelectedItem = item;
                    break;
                }
            }
        }

        /// <summary>앞뒤 날짜로 옮긴다 (목록은 최근이 위라 ◀가 과거).</summary>
        private void MoveDay(int direction)
        {
            int index = _days.IndexOf(_selectedDay);
            if (index < 0)
                return;
            int next = index + (direction < 0 ? 1 : -1);
            if (next < 0 || next >= _days.Count)
                return;
            _selectedDay = _days[next];
            SelectDayItem();
            RenderDay();
        }

        // ===== 그리기 =====

        private void RenderDay()
        {
            var sessions = _all.Where(s => s.StartedAt.Date == _selectedDay).OrderBy(static s => s.StartedAt).ToList();

            string format = _selectedDay.Year == DateTime.Today.Year ? "M.d (ddd)" : "yyyy.M.d (ddd)";
            _dateButton.Content = _selectedDay.ToString(format, Korean);
            int index = _days.IndexOf(_selectedDay);
            _prevButton.IsEnabled = index >= 0 && index < _days.Count - 1;
            _nextButton.IsEnabled = index > 0;

            RenderSummary(sessions);
            DrawChart(sessions);
            RenderRows(sessions);
        }

        /// <summary>경험의 정수 하나가 되는 경험치 (100억).</summary>
        private const long ExpPerEssence = 10_000_000_000;

        /// <summary>왼쪽 큰 민트 타일에 하루 합계(정수 개수로), 오른쪽에 시간당 평균과 최고 판.</summary>
        private void RenderSummary(List<ExpHuntSession> sessions)
        {
            _summary.Children.Clear();
            bool hasRuns = sessions.Count > 0;
            long dayTotal = sessions.Sum(static s => s.TotalExp);
            double seconds = sessions.Sum(static s => s.Duration.TotalSeconds);
            long perHour = seconds > 0 ? (long)(dayTotal / seconds * 3600) : 0;
            ExpHuntSession? best = hasRuns ? sessions.MaxBy(static s => s.TotalExp) : null;

            var total = new DockPanel();
            TextBlock label = OverlayTiles.MakeText(_selectedDay == DateTime.Today ? "오늘 획득한 정수" : "하루에 획득한 정수", 13, "OnAccentMutedTextBrush");
            DockPanel.SetDock(label, Dock.Top);
            TextBlock runs = OverlayTiles.MakeText(hasRuns ? $"{sessions.Count}판 · {FormatDuration(TimeSpan.FromSeconds(seconds))}" : "기록 없음", 13, "OnAccentMutedTextBrush");
            DockPanel.SetDock(runs, Dock.Bottom);
            total.Children.Add(label);
            total.Children.Add(runs);
            total.Children.Add(new Viewbox
            {
                Child = MakeBigNumber(hasRuns ? $"{dayTotal / ExpPerEssence:N0}개" : "-"),
                StretchDirection = StretchDirection.DownOnly, // 길어지면 타일 안에 맞춰 줄인다
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Center,
            });
            Border hero = OverlayTiles.MakeTile(total, new Thickness(20, 14, 20, 15), "AccentBrush");
            Grid.SetRowSpan(hero, 2);
            _summary.Children.Add(hero);

            AddSummaryTile(0, "시간당 평균", hasRuns ? FormatExp(perHour) : "-", "TextBrush");
            AddSummaryTile(1, best != null ? $"최고 판 · {best.StartedAt:HH:mm}" : "최고 판", best != null ? FormatExp(best.TotalExp) : "-", "OverlayAccentTextBrush");
        }

        private void AddSummaryTile(int row, string label, string value, string valueKey)
        {
            TextBlock valueText = OverlayTiles.MakeText(value, 21, valueKey, bold: true);
            valueText.TextTrimming = TextTrimming.CharacterEllipsis;
            var stack = new StackPanel();
            stack.Children.Add(OverlayTiles.MakeText(label, 13, "OverlayMutedTextBrush"));
            stack.Children.Add(valueText);
            Border tile = OverlayTiles.MakeTile(stack, new Thickness(16, 9, 12, 10));
            tile.Margin = new Thickness(OverlayTiles.Gap, row == 0 ? 0 : OverlayTiles.Gap, 0, 0);
            Grid.SetColumn(tile, 1);
            Grid.SetRow(tile, row);
            _summary.Children.Add(tile);
        }

        /// <summary>큰 숫자. 단위(개)는 작게 적는다.</summary>
        private static TextBlock MakeBigNumber(string text)
        {
            TextBlock block = OverlayTiles.MakeText(string.Empty, 40, "OnAccentTextBrush", bold: true);
            foreach (char c in text)
            {
                var run = new System.Windows.Documents.Run(c.ToString());
                if (c is '개')
                    run.FontSize = 20;
                block.Inlines.Add(run);
            }
            return block;
        }

        /// <summary>하루 시간축 위의 막대: 가로 자리·폭 = 사냥한 시간대, 세로 = 번 경험치. 축은 그 날 기록을 시 단위로 감싸는 범위.</summary>
        private void DrawChart(List<ExpHuntSession> sessions)
        {
            _chart.Children.Clear();
            HideTooltip();
            _chartTile.Visibility = sessions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (sessions.Count == 0)
                return;

            // 가로축: 첫 판 시작 시 ~ 마지막 판 끝 시, 최소 6시간
            DateTime day = _selectedDay;
            double startHour = Math.Floor((sessions[0].StartedAt - day).TotalHours);
            double endHour = Math.Ceiling((sessions[^1].EndedAt - day).TotalHours);
            if (endHour - startHour < 6) { double mid = (startHour + endHour) / 2; startHour = Math.Max(0, Math.Floor(mid - 3)); endHour = startHour + 6; }
            endHour = Math.Min(24, Math.Max(endHour, startHour + 6));
            startHour = Math.Max(0, endHour - Math.Max(6, endHour - startHour));
            double hours = endHour - startHour;
            double X(double hour) => (hour - startHour) / hours * ChartWidth;

            var axis = new Border { Width = ChartWidth, Height = 1 };
            axis.SetResourceReference(Border.BackgroundProperty, "OverlayTileEvenPillBrush");
            Canvas.SetTop(axis, BarAreaHeight);
            _chart.Children.Add(axis);

            const double labelWidth = 44;
            int tick = hours <= 8 ? 1 : hours <= 14 ? 2 : 3;
            for (double h = startHour; h <= endHour + 0.001; h += tick)
            {
                TextBlock label = OverlayTiles.MakeText($"{(int)h % 24}시", 11, "OverlayHintTextBrush");
                label.Width = labelWidth;
                // 양 끝 글자는 타일 밖으로 나가지 않게 안쪽으로 붙인다
                double x = Math.Clamp(X(h) - labelWidth / 2, 0, ChartWidth - labelWidth);
                label.TextAlignment = x <= 0 ? TextAlignment.Left : x >= ChartWidth - labelWidth ? TextAlignment.Right : TextAlignment.Center;
                Canvas.SetLeft(label, x);
                Canvas.SetTop(label, BarAreaHeight + 6);
                _chart.Children.Add(label);
            }

            long max = sessions.Max(static s => s.TotalExp);
            foreach (ExpHuntSession session in sessions)
            {
                string restKey = session.TotalExp == max ? "AccentBrush" : "OverlayTileBarBrush";
                double height = Math.Max(6, BarAreaHeight * session.TotalExp / Math.Max(1, max));
                double x1 = X((session.StartedAt - day).TotalHours);
                double width = Math.Max(10, X((session.EndedAt - day).TotalHours) - x1);
                x1 = Math.Min(x1, ChartWidth - width);
                var bar = new Border { Width = width, Height = height, CornerRadius = new CornerRadius(Math.Min(6, height / 2)) };
                bar.SetResourceReference(Border.BackgroundProperty, restKey);
                Canvas.SetLeft(bar, x1);
                Canvas.SetTop(bar, BarAreaHeight - height);
                bar.MouseEnter += (_, _) => { bar.SetResourceReference(Border.BackgroundProperty, "AccentBrush"); ShowTooltip(session, x1 + width / 2, BarAreaHeight - height); };
                bar.MouseLeave += (_, _) => { bar.SetResourceReference(Border.BackgroundProperty, restKey); HideTooltip(); };
                _chart.Children.Add(bar);
            }

            _chart.Children.Add(_tooltip);
        }

        private void ShowTooltip(ExpHuntSession session, double anchorX, double anchorY)
        {
            _tooltipTitle.Text = $"{session.StartedAt:HH:mm} ~ {session.EndedAt:HH:mm} · {FormatDuration(session.Duration)}";
            _tooltipValue.Text = FormatExp(session.TotalExp);
            _tooltipDetail.Text = $"시간당 {FormatExp(session.ExpPerHour)} · {session.GainCount:N0}마리";
            _tooltip.Visibility = Visibility.Visible;
            _tooltip.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double w = _tooltip.DesiredSize.Width, h = _tooltip.DesiredSize.Height;
            double left = Math.Max(2, Math.Min(ChartWidth - w - 2, anchorX - w / 2));
            double top = anchorY - h - 8; // 타일 위로 넘어가도 된다
            Canvas.SetLeft(_tooltip, left);
            Canvas.SetTop(_tooltip, top);
        }

        private void HideTooltip() => _tooltip.Visibility = Visibility.Collapsed;

        /// <summary>판마다 타일 한 줄, 최근 판이 위. 최고 판은 바탕과 값을 민트로 둔다.</summary>
        private void RenderRows(List<ExpHuntSession> sessions)
        {
            _rowsPanel.Children.Clear();
            if (sessions.Count == 0)
            {
                TextBlock empty = OverlayTiles.MakeText("이 날은 남은 판이 없습니다", 13, "OverlayHintTextBrush");
                empty.HorizontalAlignment = HorizontalAlignment.Center;
                _rowsPanel.Children.Add(OverlayTiles.MakeTile(empty, new Thickness(16, 18, 16, 19)));
                return;
            }

            long max = sessions.Max(static s => s.TotalExp);
            for (int i = sessions.Count - 1; i >= 0; i--)
            {
                ExpHuntSession session = sessions[i];
                bool isBest = session.TotalExp == max;
                string detailKey = isBest ? "OverlayInfoTextBrush" : "OverlayMutedTextBrush";

                var time = new StackPanel { Orientation = Orientation.Horizontal, Width = 108 };
                time.Children.Add(OverlayTiles.MakeText($"{session.StartedAt:HH:mm}", 16, "TextBrush", bold: true));
                TextBlock end = OverlayTiles.MakeText($" ~ {session.EndedAt:HH:mm}", 12.5, detailKey);
                end.Margin = new Thickness(0, 2, 0, 0);
                time.Children.Add(end);
                TextBlock detail = OverlayTiles.MakeText($"{FormatDuration(session.Duration)} · {session.GainCount:N0}마리", 12.5, detailKey);
                detail.TextTrimming = TextTrimming.CharacterEllipsis;
                TextBlock perHour = OverlayTiles.MakeText($"시간당 {FormatExp(session.ExpPerHour)}", 12.5, detailKey);
                perHour.Margin = new Thickness(8, 0, 14, 0);
                TextBlock total = OverlayTiles.MakeText(FormatExp(session.TotalExp), 16, isBest ? "OverlayAccentTextBrush" : "TextBrush", bold: true);
                total.MinWidth = 74;
                total.TextAlignment = TextAlignment.Right;

                var row = new DockPanel();
                DockPanel.SetDock(time, Dock.Left);
                DockPanel.SetDock(total, Dock.Right);
                DockPanel.SetDock(perHour, Dock.Right);
                row.Children.Add(time);
                row.Children.Add(total);
                row.Children.Add(perHour);
                row.Children.Add(detail);

                Border tile = OverlayTiles.MakeTile(row, new Thickness(16, 9, 16, 10), isBest ? "OverlayTileBestBackgroundBrush" : "OverlayTileBackgroundBrush");
                tile.Margin = new Thickness(0, 0, 0, i > 0 ? 6 : 0);
                _rowsPanel.Children.Add(tile);
            }
        }

        // ===== 숫자 =====

        /// <summary>"1시간 15분" · "45분" 꼴.</summary>
        private static string FormatDuration(TimeSpan span)
        {
            int minutes = span > TimeSpan.Zero ? (int)span.TotalMinutes : 0;
            if (minutes < 60)
                return $"{minutes}분";
            return minutes % 60 == 0 ? $"{minutes / 60}시간" : $"{minutes / 60}시간 {minutes % 60}분";
        }

        /// <summary>좁은 자리(축·날짜 목록)용 짧은 표기 — "9.2조", "1,725억".</summary>
        private static string FormatExpShort(long value)
        {
            if (value >= 1_000_000_000_000)
                return $"{value / 1_000_000_000_000d:F1}조";
            if (value >= 100_000_000)
                return $"{value / 100_000_000d:N0}억";
            return $"{value / 10_000d:N0}만";
        }

        /// <summary>경험치 표기 — 경험치 추적창과 같은 단위(조·억·만).</summary>
        private static string FormatExp(long value)
        {
            if (value >= 1_000_000_000_000)
            {
                long jo = value / 1_000_000_000_000;
                double eok = (value % 1_000_000_000_000) / 100_000_000.0;
                return $"{jo}조 {Math.Floor(eok * 10) / 10.0:N1}억";
            }
            if (value >= 100_000_000)
                return $"{Math.Floor(value / 100_000_000.0 * 10) / 10.0:N1}억";
            if (value >= 10_000)
                return $"{value / 10_000d:N1}만";
            return value.ToString("N0");
        }
    }
}
