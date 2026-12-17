using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TWChatOverlay.Models;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// 던전 타이머 창. 서비스가 만든 <see cref="TimerView"/>를 그리기만 한다.
    /// 위에 보스 그림과 던전 이름, 아래에 구간(묶음이면 던전)마다 타일 하나 — 최근 판 시간을 크게, 가운데 열(이달 최고 등)과의 차이를 알약으로 붙인다.
    /// 진행 중에는 아무것도 보여주지 않고, 클리어되는 순간 결과를 지정한 시간 동안 남긴 뒤 저절로 닫힌다.
    /// 창 크기는 '타이머 글자 크기' 설정에 맞춰 잡히고, 잠금 상태와 무관하게 끌어서 옮길 수 있다.
    /// </summary>
    public partial class ContentTimerWindow : ToastWindowBase
    {
        protected override bool StaysDark => false; // 늘 떠 있는 정보 창이라 테마를 따른다

        private const int LastWeekColumn = 0;
        private const int CurrentColumn = ContentTimerService.CurrentColumn;
        private const int PreviousColumn = CurrentColumn - 1;
        private const string TotalRowName = "합계";
        private const string TextKey = "TextBrush", MutedKey = "OverlayMutedTextBrush", HintKey = "OverlayHintTextBrush", AccentKey = "OverlayAccentTextBrush";
        /// <summary>글자 크기 설정값이 이 값일 때 배율 1이다.</summary>
        private const double BaseFontSize = 16.0;
        private const double FullWidth = 416, CompactMinWidth = 316, CompactTileWidth = 92, CompactWideTileWidth = 108, CompactGap = 6;
        /// <summary>작은 모드에서 이름과 진행도가 이보다 길면 넓은 타일을 쓴다.</summary>
        private const int CompactLongLabel = 10;

        private readonly ChatSettings? _settings;
        private readonly Popup _groupPopup;
        private readonly Dictionary<string, Button> _groupButtons = new(StringComparer.Ordinal);
        private string _selectedGroupKey = string.Empty;
        private TimerView? _view;
        private bool _isPreviewMode;
        /// <summary>작은 모드: 실시간 클리어 결과용. 화살표 · 지난주 평균 · 아래 버튼 줄을 접고 타일을 가로로 나란히 놓는다.</summary>
        private bool _compact;

        public ContentTimerWindow(ChatSettings? settings)
        {
            _settings = settings;
            InitializeComponent();
            _groupPopup = OverlayTiles.MakePopup(NameButton, BuildGroupList());
            Body.Children.Add(_groupPopup); // 창 글꼴을 물려받게

            // 창 어디를 잡아도 옮길 수 있다 (잠금 상태와 무관). 버튼과 펼친 던전 목록은 그대로 눌려야 하므로 가로채지 않는다.
            PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (OverlayChrome.IsOnInteractiveControl(e.OriginalSource as DependencyObject) || _groupPopup.IsOpen)
                {
                    AppServices.Get<UiLockService>().Select(this); // 잠금 상태면 내부에서 무시된다
                    return;
                }
                TryBeginDrag(e, markHandled: true);
            };

            if (_settings != null)
            {
                ApplyFontSize(_settings.ContentTimerFontSize);
                _settings.PropertyChanged += Settings_PropertyChanged;
            }
        }

        /// <summary>창은 잠금 상태에서도 끌어 옮길 수 있다 (기록만 보는 창이라 자리 잡기가 잦다).</summary>
        protected override bool DragRequiresUnlock => false;

        // ===== 던전 목록 =====

        /// <summary>던전 이름을 누르면 펼치는 목록. 고르면 그 던전 기록으로 바로 간다.</summary>
        private StackPanel BuildGroupList()
        {
            var list = new StackPanel { MinWidth = 150 };
            foreach (var (key, name) in AppServices.Get<ContentTimerService>().Groups)
            {
                var button = new Button
                {
                    Content = name,
                    Height = 28,
                    Margin = new Thickness(0, 0, 0, 2),
                    Style = (Style)FindResource("OverlayNavChipButtonStyle"),
                };
                button.Click += (_, _) =>
                {
                    _groupPopup.IsOpen = false;
                    AppServices.Get<ContentTimerService>().ShowGroup(key);
                    DungeonTimerDetailWindow.SyncGroupIfOpen(key); // 자세히 창이 열려 있으면 같은 던전으로
                };
                _groupButtons[key] = button;
                list.Children.Add(button);
            }
            return list;
        }

        private void NameButton_Click(object sender, RoutedEventArgs e) => _groupPopup.IsOpen = true;

        /// <summary>목록에서 현재 보고 있는 던전을 강조한다. 칩 스타일이 Tag="Selected"를 보고 민트 칸으로 그린다.</summary>
        private void HighlightGroup(string groupKey)
        {
            _selectedGroupKey = groupKey;
            foreach (var pair in _groupButtons)
                pair.Value.Tag = pair.Key == groupKey ? "Selected" : null;
        }

        private void Settings_PropertyChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (_settings == null)
                return;
            // 빈 이름 = 설정 전체 교체(프로필 불러오기)
            if (string.IsNullOrEmpty(e.PropertyName) || e.PropertyName == nameof(ChatSettings.ContentTimerFontSize))
                Dispatcher.BeginInvoke(new Action(() => ApplyFontSize(_settings.ContentTimerFontSize)));
        }

        /// <summary>디버그용: 창을 계속 띄워 둔다. 결과 유지 시간이 지나도 닫지 않고 대기 상태로 돌아간다.</summary>
        public bool KeepOpen { get; set; }

        /// <summary>설정의 글자 크기를 창 전체 배율로 적용한다.</summary>
        public void ApplyFontSize(double size)
            => OverlayTiles.ApplyScale(RootBorder, Math.Clamp(size, 10.0, 40.0) / BaseFontSize);

        // ===== 표시 =====

        /// <summary>클리어. 결과를 보여주고 N초 뒤 닫는다.</summary>
        public void ShowResult(TimerView view, int holdSeconds)
        {
            _isPreviewMode = false;
            _compact = true; // 실시간 결과는 작은 모드
            Render(view);
            Reveal();
            StartAutoClose(holdSeconds);
        }

        /// <summary>잠금 해제 모드에서 위치를 잡을 수 있게 띄운다. 마지막에 쓰던 모드 그대로 띄워야 자리를 제대로 잡는다. 저절로 닫히지 않는다.</summary>
        public void ShowPreview(TimerView view, bool compact = false)
        {
            _isPreviewMode = true;
            _compact = compact;
            CancelAutoClose();
            Render(view);
            Reveal();
        }

        /// <summary>표시 모드(작게/크게·미리보기·자동 닫힘)는 그대로 두고 내용만 다시 그린다. 직전 판 ↔ Best 전환용.</summary>
        public void RefreshView(TimerView view) => Render(view);

        /// <summary>기록 보기(메뉴 버튼·화살표·디버그 대기). 완료 기록만 보여주고 저절로 닫히지 않는다.</summary>
        public void ShowIdle(TimerView view, bool compact = false)
        {
            _isPreviewMode = false;
            _compact = compact;
            CancelAutoClose();
            Render(view);
            Reveal();
        }

        /// <summary>내용을 그린다. 타일은 그릴 때마다 새로 만든다.</summary>
        private void Render(TimerView view)
        {
            _view = view;
            HighlightGroup(view.GroupKey);
            RenderHeader(view);

            TileGrid.Children.Clear();
            TileGrid.RowDefinitions.Clear();
            TileGrid.ColumnDefinitions.Clear();
            List<TimerRow> rows = view.ShowTotal ? view.Rows.Append(MakeTotalRow(view)).ToList() : view.Rows;
            if (_compact)
                RenderCompactTiles(view, rows);
            else
                RenderFullTiles(view, rows);

            Visibility full = _compact ? Visibility.Collapsed : Visibility.Visible;
            ActionRow.Visibility = full;
            string summary = DescribeColumns(view);
            SummaryText.Text = summary;
            SummaryText.Visibility = summary.Length > 0 ? full : Visibility.Collapsed;
            FootnoteText.Margin = new Thickness(0, SummaryText.Visibility == Visibility.Visible ? 3 : 9, 0, 0);
        }

        private void RenderHeader(TimerView view)
        {
            Visibility full = _compact ? Visibility.Collapsed : Visibility.Visible;
            Visibility small = _compact ? Visibility.Visible : Visibility.Collapsed;
            PrevGroupButton.Visibility = full;
            NextGroupButton.Visibility = full;
            CompactTrendButton.Visibility = small;
            CompactModeButton.Visibility = small;
            NameArrow.Visibility = full;
            NameButton.IsHitTestVisible = !_compact; // 작은 모드에서는 이름을 잡고도 끌 수 있게

            if (_compact)
                HeaderTile.Background = Brushes.Transparent;
            else
                HeaderTile.SetResourceReference(Border.BackgroundProperty, "OverlayTileBackgroundBrush");
            HeaderTile.Padding = _compact ? new Thickness(2, 0, 0, 0) : new Thickness(12, 9, 8, 9);

            ImageSource? image = ContentImageCatalog.GetTrimmed(GroupName(view));
            BossImage.Source = image;
            BossImage.Visibility = image != null ? Visibility.Visible : Visibility.Collapsed;
            BossImage.Height = _compact ? 32 : 57;
            BossImage.Margin = new Thickness(0, 0, _compact ? 10 : 14, 0);

            TitleText.Text = view.Title;
            TitleText.FontSize = _compact ? 15 : 20;
            ProgressText.Text = view.TitleSub ?? string.Empty;
            ProgressText.Visibility = string.IsNullOrEmpty(view.TitleSub) ? Visibility.Collapsed : Visibility.Visible;

            string? latest = view.ColumnSub[CurrentColumn];
            WhenText.Text = string.IsNullOrEmpty(latest) ? string.Empty : latest == "진행 중" ? latest : "최근 판 " + latest;
            WhenText.Visibility = WhenText.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private static string GroupName(TimerView view)
            => AppServices.Get<ContentTimerService>().Groups.FirstOrDefault(g => g.Key == view.GroupKey).Name ?? view.Title;

        /// <summary>타일에 들어가지 않는 열 설명: 가운데 열 판의 시각과 지난주 판 수.</summary>
        private static string DescribeColumns(TimerView view)
        {
            var parts = new List<string>();
            if (!string.IsNullOrEmpty(view.ColumnSub[PreviousColumn]))
                parts.Add($"{MiddleName(view)} {view.ColumnSub[PreviousColumn]}");
            if (!string.IsNullOrEmpty(view.ColumnSub[LastWeekColumn]))
                parts.Add($"지난주 {view.ColumnSub[LastWeekColumn]}");
            return string.Join(" · ", parts);
        }

        private static string MiddleName(TimerView view)
            => string.IsNullOrWhiteSpace(view.PreviousHeaderText) ? "직전 판" : view.PreviousHeaderText;

        private static TimerRow MakeTotalRow(TimerView view)
        {
            var row = new TimerRow { Name = TotalRowName };
            for (int c = 0; c < ContentTimerService.ColumnCount; c++)
            {
                row.Seconds[c] = view.Totals[c];
                row.Capped[c] = view.TotalsCapped[c];
            }
            return row;
        }

        // ===== 타일 =====

        /// <summary>크게: 두 열. 홀수면 마지막 타일이 한 줄을 다 쓴다.</summary>
        private void RenderFullTiles(TimerView view, List<TimerRow> rows)
        {
            Body.Width = FullWidth;
            TileGrid.Margin = new Thickness(0);
            TileGrid.ColumnDefinitions.Add(new ColumnDefinition());
            TileGrid.ColumnDefinitions.Add(new ColumnDefinition());
            double half = OverlayTiles.Gap / 2;
            for (int i = 0; i < rows.Count; i++)
            {
                bool left = i % 2 == 0;
                if (left)
                    TileGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                bool wide = left && i == rows.Count - 1;
                Border tile = MakeFullTile(view, rows[i]);
                tile.Margin = new Thickness(left ? 0 : half, OverlayTiles.Gap, left && !wide ? half : 0, 0);
                Grid.SetRow(tile, i / 2);
                Grid.SetColumn(tile, i % 2);
                Grid.SetColumnSpan(tile, wide ? 2 : 1);
                TileGrid.Children.Add(tile);
            }
        }

        private Border MakeFullTile(TimerView view, TimerRow row)
        {
            // 가운데: 최근 판 시간, 묶음이면 그 판의 시각도
            var middle = new DockPanel();
            TextBlock when = OverlayTiles.MakeText(row.Times[CurrentColumn] ?? string.Empty, 11, HintKey);
            when.VerticalAlignment = VerticalAlignment.Bottom;
            when.Margin = new Thickness(0, 0, 0, 7);
            DockPanel.SetDock(when, Dock.Right);
            middle.Children.Add(when);
            middle.Children.Add(OverlayTiles.MakeText(FormatTime(row, CurrentColumn), 31, row.Highlight ? AccentKey : TextKey, bold: true));

            var stack = new StackPanel();
            stack.Children.Add(MakeTileHeading(row));
            stack.Children.Add(middle);
            stack.Children.Add(MakeTileComparison(view, row));
            return OverlayTiles.MakeTile(stack, new Thickness(14, 8, 12, 8), TileBackgroundKey(row));
        }

        /// <summary>윗줄: (보스 그림) 이름 · 진행도, 오른쪽에 차이 알약.</summary>
        private static DockPanel MakeTileHeading(TimerRow row)
        {
            var heading = new DockPanel { Height = 24 };
            Border? pill = MakeDeltaPill(row);
            if (pill != null)
            {
                DockPanel.SetDock(pill, Dock.Right);
                heading.Children.Add(pill);
            }
            if (ContentImageCatalog.GetTrimmed(row.Name) is ImageSource image)
            {
                var picture = new Image { Source = image, Height = 24, Margin = new Thickness(0, 0, 7, 0) };
                RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
                DockPanel.SetDock(picture, Dock.Left);
                heading.Children.Add(picture);
            }
            TextBlock name = OverlayTiles.MakeText(row.Name, 13, row.Highlight ? AccentKey : MutedKey);
            DockPanel.SetDock(name, Dock.Left);
            heading.Children.Add(name);
            TextBlock progress = OverlayTiles.MakeText(row.NameSub ?? string.Empty, 11, HintKey);
            progress.Margin = new Thickness(6, 1, 0, 0);
            heading.Children.Add(progress);
            return heading;
        }

        /// <summary>아랫줄: 가운데 열(누르면 이달 최고 → 직전 판 → 전체 최고) · 지난주 평균.</summary>
        private DockPanel MakeTileComparison(TimerView view, TimerRow row)
        {
            var line = new DockPanel();
            TextBlock lastWeek = MakeLabeledTime("지난주", FormatTime(row, LastWeekColumn));
            lastWeek.ToolTip = "지난주에 돈 판들의 평균";
            DockPanel.SetDock(lastWeek, Dock.Right);
            line.Children.Add(lastWeek);

            string name = MiddleName(view);
            string when = row.Times[PreviousColumn] is string time ? $"{name} {time}\n" : string.Empty;
            Button middle = OverlayTiles.MakePlainButton(MakeLabeledTime(name, FormatTime(row, PreviousColumn)),
                when + "눌러서 이달 최고 → 직전 판 → 전체 최고 (기본: 이달 최고)", ToggleMiddleColumn);
            middle.Padding = new Thickness(5, 1, 5, 2);
            middle.Margin = new Thickness(-5, 0, 0, 0);
            middle.HorizontalAlignment = HorizontalAlignment.Left;
            line.Children.Add(middle);
            return line;
        }

        /// <summary>작게: 가로로 나란히. 넷을 넘으면 여러 줄로 접는다.</summary>
        private void RenderCompactTiles(TimerView view, List<TimerRow> rows)
        {
            int columns = rows.Count <= 4 ? Math.Max(1, rows.Count) : rows.Count <= 6 ? 3 : 4;
            double tileWidth = rows.Any(r => CompactLabel(r).Length > CompactLongLabel) ? CompactWideTileWidth : CompactTileWidth;
            Body.Width = Math.Max(CompactMinWidth, columns * tileWidth + (columns - 1) * CompactGap);
            TileGrid.Margin = new Thickness(-CompactGap / 2, CompactGap / 2, -CompactGap / 2, 0);
            for (int c = 0; c < columns; c++)
                TileGrid.ColumnDefinitions.Add(new ColumnDefinition());
            for (int i = 0; i < rows.Count; i++)
            {
                if (i % columns == 0)
                    TileGrid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Border tile = MakeCompactTile(view, rows[i]);
                tile.Margin = new Thickness(CompactGap / 2, CompactGap, CompactGap / 2, 0);
                Grid.SetRow(tile, i / columns);
                Grid.SetColumn(tile, i % columns);
                TileGrid.Children.Add(tile);
            }
        }

        private static string CompactLabel(TimerRow row)
            => string.IsNullOrEmpty(row.NameSub) ? row.Name : $"{row.Name}  {row.NameSub}";

        private static Border MakeCompactTile(TimerView view, TimerRow row)
        {
            int? delta = DeltaSeconds(row);
            string deltaKey = delta > 0 ? "OverlaySlowerTextBrush" : delta < 0 ? AccentKey : HintKey;
            var lines = new[]
            {
                OverlayTiles.MakeText(CompactLabel(row), 12, row.Highlight ? AccentKey : MutedKey),
                OverlayTiles.MakeText(FormatTime(row, CurrentColumn), 22, row.Highlight ? AccentKey : TextKey, bold: true),
                OverlayTiles.MakeText(delta.HasValue ? FormatDelta(delta.Value) : " ", 12, deltaKey, bold: true),
                OverlayTiles.MakeText($"{MiddleName(view)} {FormatTime(row, PreviousColumn)}", 11, HintKey),
            };
            var stack = new StackPanel();
            foreach (TextBlock line in lines)
            {
                line.HorizontalAlignment = HorizontalAlignment.Center;
                stack.Children.Add(line);
            }

            Border tile = OverlayTiles.MakeTile(stack, new Thickness(4, 7, 4, 7), TileBackgroundKey(row));
            if (row.Times[CurrentColumn] != null)
                tile.ToolTip = $"최근 판 {row.Times[CurrentColumn]}";
            return tile;
        }

        /// <summary>방금 끝난 구간은 타일 바탕부터 다르게 둔다.</summary>
        private static string TileBackgroundKey(TimerRow row)
            => row.Highlight ? "OverlayTileBestBackgroundBrush" : "OverlayTileBackgroundBrush";

        private static TextBlock MakeLabeledTime(string label, string time)
        {
            TextBlock block = OverlayTiles.MakeText(string.Empty, 12, MutedKey);
            block.Inlines.Add(label + " ");
            var value = new System.Windows.Documents.Run(time) { FontWeight = FontWeights.SemiBold };
            value.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "OverlayInfoTextBrush");
            block.Inlines.Add(value);
            return block;
        }

        private static Border? MakeDeltaPill(TimerRow row)
            => DeltaSeconds(row) switch
            {
                null => null,
                > 0 and int slower => OverlayTiles.MakePill(FormatDelta(slower), 12, "OverlaySlowerTextBrush", "OverlayTileSlowPillBrush"),
                < 0 and int faster => OverlayTiles.MakePill(FormatDelta(faster), 12, AccentKey, "OverlayTileBestBackgroundBrush"),
                _ => OverlayTiles.MakePill(FormatDelta(0), 12, MutedKey, "OverlayTileEvenPillBrush"),
            };

        /// <summary>최근 판 − 가운데 열(초). 상한 값("30초 이하")은 정확한 시간이 아니므로 차이를 내지 않는다.</summary>
        private static int? DeltaSeconds(TimerRow row)
        {
            if (row.Capped[CurrentColumn] || row.Capped[PreviousColumn])
                return null;
            double? delta = row.Seconds[CurrentColumn] - row.Seconds[PreviousColumn];
            return delta.HasValue ? (int)Math.Round(delta.Value) : null;
        }

        private static string FormatDelta(int seconds)
            => seconds == 0 ? "±0" : $"{(seconds > 0 ? "+" : "−")}{Math.Abs(seconds)}초";

        private static string FormatTime(TimerRow row, int column)
            => row.Seconds[column] is not double seconds ? "-"
                : row.Capped[column] ? $"{(int)Math.Round(seconds)}초↓"
                : FormatClock(seconds);

        /// <summary>"4:20" 꼴. 1시간 넘으면 "1:04:20".</summary>
        private static string FormatClock(double seconds)
        {
            if (seconds < 0) seconds = 0;
            int total = (int)Math.Round(seconds);
            int h = total / 3600, m = total % 3600 / 60, s = total % 60;
            return h > 0 ? $"{h}:{m:00}:{s:00}" : $"{m}:{s:00}";
        }

        /// <summary>가운데 열을 이달 최고 → 직전 판 → 전체 최고 순으로 돌린다. 위치를 잡는 중에는 넘긴다.</summary>
        private void ToggleMiddleColumn()
        {
            if (AppServices.Get<UiLockService>().IsUnlocked || _isPreviewMode)
                return;
            AppServices.Get<ContentTimerService>().TogglePreviousColumn();
        }

        private void Reveal()
        {
            ResetPresentation();
            if (!IsVisible)
                Show();
            BringToFront();
        }

        /// <summary>결과 표시 시간이 끝났을 때. 미리보기는 닫지 않고, 디버그 상시 표시(KeepOpen)면 대기 상태로 바꾼다.</summary>
        protected override void OnAutoCloseElapsed()
        {
            if (_isPreviewMode || IsFadingOut)
                return;

            if (KeepOpen)
            {
                AppServices.Get<ContentTimerService>().ShowIdle(); // 디버그: 닫는 대신 대기 상태로
                return;
            }

            CloseWithFade();
        }

        // ===== 이동 · 저장 =====

        // 위치는 베이스 경로로 저장한다 (LocationChanged·드래그 끝·닫힘). 크기는 글자 크기에 맞춰 잡히므로(SizeToContent) 위치만.
        // (알림 베이스의 기본은 꺼짐이지만 이 창은 자리를 사용자가 정한다)
        protected override bool PersistBoundsOnChange => true;
        protected override bool PersistBoundsOnClose => true;
        protected override ChatSettings? ResolveSettings() => _settings;

        protected override bool PersistBounds(ChatSettings settings)
        {
            if (!IsVisible)
                return false;

            settings.ContentTimerWindowLeft = Left;
            settings.ContentTimerWindowTop = Top;
            return true;
        }

        protected override (double? Left, double? Top, double? Width, double? Height)? StoredBounds(ChatSettings settings)
            => (settings.ContentTimerWindowLeft, settings.ContentTimerWindowTop, null, null);

        /// <summary>작게/크게 버튼: 작은 모드 ↔ 전체 모드. 바꾼 모드는 설정에 남겨 다음에 메뉴 버튼으로 열 때 그 모드로 연다.</summary>
        private void ModeButton_Click(object sender, RoutedEventArgs e)
        {
            _compact = !_compact;
            if (_view != null)
                Render(_view);
            if (_settings != null)
            {
                _settings.ContentTimerCompact = _compact;
                try { ConfigService.SaveDeferred(_settings); } catch { }
            }
        }

        /// <summary>지금 보고 있는 던전 묶음의 기록 추이를 새 창으로 연다.</summary>
        private void DetailButton_Click(object sender, RoutedEventArgs e)
        {
            string groupKey = string.IsNullOrEmpty(_selectedGroupKey)
                ? AppServices.Get<ContentTimerService>().Groups[0].Key
                : _selectedGroupKey;
            DungeonTimerDetailWindow.ShowFor(groupKey);
        }

        private void PrevGroup_Click(object sender, RoutedEventArgs e) => StepGroup(-1);
        private void NextGroup_Click(object sender, RoutedEventArgs e) => StepGroup(+1);

        /// <summary>앞뒤 던전으로 넘기고, 자세히 창이 열려 있으면 같은 던전으로 맞춘다.</summary>
        private void StepGroup(int direction)
        {
            AppServices.Get<ContentTimerService>().ShowNextGroup(direction);
            DungeonTimerDetailWindow.SyncGroupIfOpen(_selectedGroupKey); // ShowNextGroup이 다시 그리며 _selectedGroupKey를 바꿔 둔다
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            KeepOpen = false; // X는 디버그 상시 표시보다 우선한다
            CancelAutoClose();
            Close(); // 기록만 보는 창이므로 뒤에서 진행 중인 판은 건드리지 않는다
        }

        protected override void OnClosed(EventArgs e)
        {
            _groupPopup.IsOpen = false;
            if (_settings != null)
                _settings.PropertyChanged -= Settings_PropertyChanged;
            // 위치는 OnClosing에서 베이스가 지연 저장으로 썼다. 종료 직전 대기분은 앱 종료 경로가 FlushPendingSave로 기록한다.
            base.OnClosed(e);
        }
    }
}
