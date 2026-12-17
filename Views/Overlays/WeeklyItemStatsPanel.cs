using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using TWChatOverlay.Models;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// '주간 통계' 창의 주간 득템 탭: 달력(수익 월별 통계)이 쓰는 아이템 아카이브를 이번 주(월~일) 범위로
    /// 집계해 아이템별 획득 개수를 보여준다.
    /// </summary>
    public sealed class WeeklyItemStatsPanel : UserControl, IWeeklyStatsPanel
    {
        private readonly ChatSettings? _settings;
        /// <summary>합계 타일 안의 폭. 창 폭이 고정이라 정해져 있다.</summary>
        private const double SummaryWidth = 310;
        private readonly TextBlock _seedTotalText;
        private readonly TextBlock _seedGeneralText;
        private readonly TextBlock _seedRubiconaText;
        private readonly TextBlock _seedOtherText;
        private readonly UIElement _seedOtherRow;
        private readonly TextBlock _elsoTotalText;
        private readonly TextBlock _elsoDirectText;
        private readonly TextBlock _elsoScrollText;
        private readonly FrameworkElement _elsoScrollRow;
        private readonly System.Windows.Threading.DispatcherTimer _elsoRefreshTimer;
        private bool _elsoLoading;
        private readonly TextBlock _essenceValueText;
        private readonly TextBlock _subtitleText;
        private readonly Button _prevWeekButton;
        private readonly Button _nextWeekButton;
        private readonly StackPanel _listPanel;
        private DateTime _weekStart;
        private DateTime _weekEnd;
        private int _loadVersion;
        // 아이템 목록 읽기용. 시드 행(_loadVersion)과 따로 세어 시드 갱신이 목록 결과를 무효로 만들지 않게 한다.
        private int _itemLoadVersion;
        private bool _isActive;
        private bool _hasLoadedOnce;

        /// <summary>사용자가 이 탭을 만졌을 때 (주 이동).</summary>
        public event Action? UserInteracted;

        public WeeklyItemStatsPanel(ChatSettings? settings)
        {
            _settings = settings;

            DateTime today = DateTime.Today;
            DateTime weekStart = LogTextClassifier.GetWeekStart(today); // 월요일 시작
            DateTime weekEnd = weekStart.AddDays(6);
            _weekStart = weekStart;
            _weekEnd = weekEnd;

            _subtitleText = new TextBlock
            {
                Text = $"{weekStart:M.d(ddd)} ~ {weekEnd:M.d(ddd)}",
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Margin = new Thickness(4, 0, 4, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            _subtitleText.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

            _prevWeekButton = OverlayTiles.MakeArrowButton(next: false, "지난주", () => ChangeWeek(-1));
            _nextWeekButton = OverlayTiles.MakeArrowButton(next: true, "다음 주", () => ChangeWeek(1));
            _nextWeekButton.IsEnabled = false;

            var subtitleRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Center,
                Margin = new Thickness(0, 7, 0, 7),
            };
            subtitleRow.Children.Add(_prevWeekButton);
            subtitleRow.Children.Add(_subtitleText);
            subtitleRow.Children.Add(_nextWeekButton);

            // 아이템 목록·경험의 정수는 탭을 연 뒤 백그라운드에서 읽어 채운다 (LoadWeekItemsAsync)
            _listPanel = new StackPanel();

            var body = new StackPanel();

            // 달력의 시드 타일과 같은 짜임: 칸마다 합계를 크게, 내역 줄을 아래에
            var summary = new Grid { MinWidth = SummaryWidth };
            summary.ColumnDefinitions.Add(new ColumnDefinition());
            StackPanel seedColumn = MakeSummaryColumn("클리어 보상 시드", out _seedTotalText);
            AddSummaryRow(seedColumn, "일반지역", out _seedGeneralText);
            AddSummaryRow(seedColumn, "루비코나", out _seedRubiconaText);
            // 과거(개편 전) 주에만 존재하는 한도 외 몫 — 값이 있을 때만 표시
            _seedOtherRow = AddSummaryRow(seedColumn, "기타", out _seedOtherText);
            _seedOtherRow.Visibility = Visibility.Collapsed;
            summary.Children.Add(seedColumn);
            summary.ColumnDefinitions[0].Width = GridLength.Auto;
            summary.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            summary.ColumnDefinitions.Add(new ColumnDefinition());
            var divider = new Border { Width = 1, Margin = new Thickness(10, 2, 10, 2), Opacity = 0.3 };
            divider.SetResourceReference(Border.BackgroundProperty, "OnAccentMutedTextBrush");
            Grid.SetColumn(divider, 1);
            summary.Children.Add(divider);
            StackPanel elsoColumn = MakeSummaryColumn("엘소", out _elsoTotalText);
            FrameworkElement elsoDirectRow = AddSummaryRow(elsoColumn, "획득", out _elsoDirectText);
            elsoDirectRow.ToolTip =
                "포인트로 바로 들어온 ELSO입니다. 사냥 · 클리어 보상 · 미션 · 일일 보상과 루미나의 회랑 추가분을 더합니다.\n" +
                "스크롤 · 꾸러미 · 교환권을 사용해서 들어온 포인트는 세지 않습니다.";
            _elsoScrollRow = AddSummaryRow(elsoColumn, "스크롤", out _elsoScrollText);
            Grid.SetColumn(elsoColumn, 2);
            summary.Children.Add(elsoColumn);
            // 값이 길어 두 칸에 다 안 들어가면 잘리지 않게 타일 안 전체를 줄인다
            var summaryFit = new Viewbox { Child = summary, StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left };
            body.Children.Add(OverlayTiles.MakeTile(summaryFit, new Thickness(14, 10, 12, 11), "AccentBrush"));
            body.Children.Add(_listPanel);
            Border essence = MakeItemTile("경험의 정수", PackImageCache.Get("pack://application:,,,/Data/images/Item/경험의 정수.png"), null, out _essenceValueText, "OverlayExpAccentBrush");
            essence.Margin = new Thickness(0, OverlayTiles.Gap, 0, 0);
            body.Children.Add(essence);
            // 사냥 중에는 엘소 줄이 초당 여러 번 들어온다 — 줄마다 알리지 않고 이번 주를 보는 동안만 이어 읽는다
            _elsoRefreshTimer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _elsoRefreshTimer.Tick += (_, _) =>
            {
                if (_weekStart == GetCurrentWeekStart())
                    LoadElsoAsync(showPlaceholder: false);
            };

            Content = OverlayChrome.MakeScrollBody(subtitleRow, body);
        }

        /// <summary>탭이 열렸다: 값을 읽고, 보는 동안 바뀌는 값을 따라간다. 다시 열 때는 있던 값을 둔 채 읽는다.</summary>
        public void Activate()
        {
            if (_isActive)
                return;
            _isActive = true;

            bool isFirst = !_hasLoadedOnce;
            _hasLoadedOnce = true;
            // 시드 줄이 실시간으로 기록되거나 보충 스캔이 끝나면 시드 행을 다시 채운다
            AppServices.Get<WeeklySeedRewardService>().Changed += OnSeedArchiveChanged;
            LoadWeekItemsAsync(showPlaceholder: isFirst);
            LoadSeedSummaryAsync();
            LoadElsoAsync(showPlaceholder: isFirst);
            _elsoRefreshTimer.Start();
        }

        /// <summary>다른 탭으로 갔거나 창이 닫혔다.</summary>
        public void Deactivate()
        {
            if (!_isActive)
                return;
            _isActive = false;
            AppServices.Get<WeeklySeedRewardService>().Changed -= OnSeedArchiveChanged;
            _elsoRefreshTimer.Stop();
        }

        private static DateTime GetCurrentWeekStart()
        {
            return LogTextClassifier.GetWeekStart(DateTime.Today);
        }

        /// <summary>표시 주를 이동하고 아이템 목록·시드 행을 해당 주 기준으로 다시 집계한다.</summary>
        private void ChangeWeek(int deltaWeeks)
        {
            DateTime currentWeekStart = GetCurrentWeekStart();
            DateTime target = _weekStart.AddDays(7 * deltaWeeks);
            if (target > currentWeekStart)
                target = currentWeekStart;

            _weekStart = target;
            _weekEnd = target.AddDays(6);
            _subtitleText.Text = $"{_weekStart:M.d(ddd)} ~ {_weekEnd:M.d(ddd)}";
            _nextWeekButton.IsEnabled = _weekStart < currentWeekStart;

            UserInteracted?.Invoke();
            LoadWeekItemsAsync(showPlaceholder: true);

            _seedTotalText.Text = "계산 중…";
            _seedGeneralText.Text = string.Empty;
            _seedRubiconaText.Text = string.Empty;
            _seedOtherRow.Visibility = Visibility.Collapsed;
            LoadSeedSummaryAsync();
            LoadElsoAsync(showPlaceholder: true);
        }

        /// <summary>표시 주의 엘소 획득량을 채운다. 보관분이 없는 지난 주는 원본 로그를 읽느라 몇 초 걸릴 수 있다.</summary>
        private async void LoadElsoAsync(bool showPlaceholder)
        {
            if (showPlaceholder)
            {
                _elsoTotalText.Text = "계산 중…";
                _elsoDirectText.Text = string.Empty;
                _elsoScrollText.Text = string.Empty;
            }

            // 읽는 중에 주를 옮기면 끝난 뒤 새 주로 다시 읽는다
            if (_elsoLoading)
                return;
            _elsoLoading = true;
            try
            {
                DateTime weekStart;
                do
                {
                    weekStart = _weekStart;
                    ElsoTotals totals = await AppServices.Get<WeeklyElsoService>().SumAsync(
                        _settings?.ChatLogFolderPath, weekStart, weekStart.AddDays(6));
                    if (!_isActive)
                        return;
                    if (weekStart == _weekStart)
                        ShowElso(totals);
                }
                while (weekStart != _weekStart);
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to compute weekly ELSO gains.", ex);
                _elsoTotalText.Text = "-";
                _elsoDirectText.Text = "-";
                _elsoScrollText.Text = "-";
            }
            finally
            {
                _elsoLoading = false;
            }
        }

        private void ShowElso(ElsoTotals totals)
        {
            _elsoDirectText.Text = $"{totals.DirectPoints:N0}";
            _elsoScrollText.Text = $"{totals.ScrollPoints:N0}";
            _elsoTotalText.Text = totals.FormatTotal();
            _elsoScrollRow.ToolTip = totals.DescribeScrolls();
        }

        private static StackPanel MakeSummaryColumn(string title, out TextBlock totalText)
        {
            totalText = OverlayTiles.MakeText("계산 중…", 22, "OnAccentTextBrush", bold: true);
            totalText.Margin = new Thickness(0, 1, 0, 2);
            var column = new StackPanel();
            column.Children.Add(OverlayTiles.MakeText(title, 12, "OnAccentMutedTextBrush"));
            column.Children.Add(totalText);
            return column;
        }

        private static FrameworkElement AddSummaryRow(StackPanel column, string label, out TextBlock valueText)
        {
            TextBlock labelText = OverlayTiles.MakeText(label, 12, "OnAccentMutedTextBrush");
            labelText.Margin = new Thickness(0, 0, 8, 0);
            valueText = OverlayTiles.MakeText(string.Empty, 13, "OnAccentTextBrush", bold: true);
            // Background가 있어야 글자 사이의 빈 곳에서도 설명이 뜬다
            var row = new DockPanel { Margin = new Thickness(0, 3, 0, 0), Background = Brushes.Transparent };
            DockPanel.SetDock(valueText, Dock.Right);
            row.Children.Add(valueText);
            row.Children.Add(labelText);
            column.Children.Add(row);
            return row;
        }

        /// <summary>값 뒤에 작은 글자로 덧붙인다 (주간 한도).</summary>
        private static void SetValueWithNote(TextBlock target, string value, string? note)
        {
            target.Inlines.Clear();
            target.Inlines.Add(new Run(value));
            if (note != null)
                target.Inlines.Add(new Run($" {note}") { FontSize = 11, FontWeight = FontWeights.SemiBold });
        }

        /// <summary>타일 두 개를 나란히 놓은 한 줄. 두 번째가 없으면 자리를 비운다.</summary>
        private static Grid MakePair(FrameworkElement left, FrameworkElement? right)
        {
            var pair = new Grid { Margin = new Thickness(0, OverlayTiles.Gap, 0, 0) };
            pair.ColumnDefinitions.Add(new ColumnDefinition());
            pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(OverlayTiles.Gap) });
            pair.ColumnDefinitions.Add(new ColumnDefinition());
            pair.Children.Add(left);
            if (right != null)
            {
                Grid.SetColumn(right, 2);
                pair.Children.Add(right);
            }
            return pair;
        }

        private static Image MakeIcon(ImageSource? source, double size)
        {
            var icon = new Image { Source = source, Width = size, Height = size, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.NearestNeighbor);
            return icon;
        }

        /// <summary>그림 · 이름 · 개수 타일. 그림이 없는 아이템은 이름 첫 글자를 놓는다.</summary>
        private static Border MakeItemTile(string name, ImageSource? icon, Brush? nameBrush, out TextBlock countText, string nameKey = "OverlayInfoTextBrush")
        {
            FrameworkElement picture = MakeIcon(icon, 28);
            if (icon == null)
            {
                TextBlock initial = OverlayTiles.MakeText(name[..1], 13, "OverlayMutedTextBrush", bold: true);
                initial.HorizontalAlignment = HorizontalAlignment.Center;
                var box = new Border { Child = initial, Width = 28, Height = 28, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 8, 0) };
                box.SetResourceReference(Border.BackgroundProperty, "OverlayTileEvenPillBrush");
                picture = box;
            }

            TextBlock nameText = OverlayTiles.MakeText(name, 12, nameKey);
            nameText.TextWrapping = TextWrapping.Wrap;
            if (nameBrush != null)
                ReadableText.SetBrush(nameText, nameBrush);
            countText = OverlayTiles.MakeText(string.Empty, 15, "TextBrush", bold: true);
            var texts = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            texts.Children.Add(nameText);
            texts.Children.Add(countText);

            var row = new DockPanel();
            DockPanel.SetDock(picture, Dock.Left);
            row.Children.Add(picture);
            row.Children.Add(texts);
            return OverlayTiles.MakeTile(row, new Thickness(12, 7, 8, 8));
        }

        private void OnSeedArchiveChanged()
        {
            // 백그라운드 스레드에서 올라온다. 이미 진행 중인 계산은 _loadVersion으로 무효화된다.
            try
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (_isActive)
                        LoadSeedSummaryAsync();
                }), System.Windows.Threading.DispatcherPriority.Background);
            }
            catch { }
        }

        /// <summary>
        /// 보관본에서 실측 시드 합계를 채운다. 이번 주에는 체크리스트 기준 주간 한도를
        /// 병기하고, 과거 주에는 실측값만 표시한다 (당시 한도가 지금과 다를 수 있음).
        /// </summary>
        private async void LoadSeedSummaryAsync()
        {
            int version = ++_loadVersion;
            if (_settings is null)
            {
                _seedTotalText.Text = "-";
                _seedGeneralText.Text = "-";
                _seedRubiconaText.Text = "-";
                return;
            }

            bool isCurrentWeek = _weekStart == GetCurrentWeekStart();
            // 아페티리아 난이도(일반 7.35억/어려움 8.4억)는 로그로 판별하므로 주간 스캔 뒤에 예상치를 계산한다
            var (generalCap, rubiconaCap) = AppServices.Get<WeeklySeedRewardService>().ComputeWeeklySeedCaps(_settings);
            string generalCapText = AppServices.Get<WeeklySeedRewardService>().FormatSeed(generalCap);
            string rubiconaCapText = AppServices.Get<WeeklySeedRewardService>().FormatSeed(rubiconaCap);
            try
            {
                var (general, rubicona) = await AppServices.Get<WeeklySeedRewardService>().SumWeeklyClearSeedAsync(
                    _settings.ChatLogFolderPath, _weekStart, _weekEnd);
                if (version != _loadVersion) return;
                bool apetiriaHard = AppServices.Get<WeeklySeedRewardService>().GetApetiriaHard(_weekStart, _weekEnd);
                (generalCap, rubiconaCap) = AppServices.Get<WeeklySeedRewardService>().ComputeWeeklySeedCaps(_settings, apetiriaHard);
                generalCapText = AppServices.Get<WeeklySeedRewardService>().FormatSeed(generalCap);
                rubiconaCapText = AppServices.Get<WeeklySeedRewardService>().FormatSeed(rubiconaCap);
                _seedTotalText.Text = AppServices.Get<WeeklySeedRewardService>().FormatSeed(general + rubicona);
                (general, long other) = AppServices.Get<WeeklySeedRewardService>().SplitWeeklyOverflow(_weekStart, general);
                string generalText = AppServices.Get<WeeklySeedRewardService>().FormatSeed(general);
                string rubiconaText = AppServices.Get<WeeklySeedRewardService>().FormatSeed(rubicona);
                SetValueWithNote(_seedGeneralText, generalText, isCurrentWeek ? $"/ {generalCapText}" : null);
                SetValueWithNote(_seedRubiconaText, rubiconaText, isCurrentWeek ? $"/ {rubiconaCapText}" : null);
                _seedOtherRow.Visibility = other > 0 ? Visibility.Visible : Visibility.Collapsed;
                _seedOtherText.Text = AppServices.Get<WeeklySeedRewardService>().FormatSeed(other);
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to compute weekly seed summary.", ex);
                if (version == _loadVersion)
                {
                    _seedTotalText.Text = "-";
                    SetValueWithNote(_seedGeneralText, "-", isCurrentWeek ? $"/ {generalCapText}" : null);
                    SetValueWithNote(_seedRubiconaText, "-", isCurrentWeek ? $"/ {rubiconaCapText}" : null);
                }
            }
        }

        /// <summary>
        /// 표시 주의 아이템 목록과 경험의 정수 합계를 백그라운드에서 읽어 채운다.
        /// 그 사이 주를 옮기면 앞의 결과는 버린다.
        /// </summary>
        private async void LoadWeekItemsAsync(bool showPlaceholder)
        {
            int version = ++_itemLoadVersion;
            DateTime weekStart = _weekStart;
            DateTime weekEnd = _weekEnd;

            if (showPlaceholder)
            {
                _listPanel.Children.Clear();
                _listPanel.Children.Add(CreateHintText("계산 중…"));
                _essenceValueText.Text = "계산 중…";
            }

            List<(string Name, ItemDropGrade Grade, int Count)> aggregated;
            long essenceCount;
            try
            {
                (aggregated, essenceCount) = await Task.Run(() =>
                    (AggregateWeekItems(weekStart, weekEnd), ReadEssenceCount(weekStart, weekEnd)));
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to load weekly item summary.", ex);
                aggregated = new List<(string Name, ItemDropGrade Grade, int Count)>();
                essenceCount = 0;
            }

            if (version != _itemLoadVersion)
                return;

            _listPanel.Children.Clear();
            BuildRows(_listPanel, aggregated);
            _essenceValueText.Text = $"x{essenceCount:N0}";
        }

        private static long ReadEssenceCount(DateTime weekStart, DateTime weekEnd)
        {
            try
            {
                return ItemCalendarWindow.ReadExperienceEssenceCountForRange(weekStart, weekEnd);
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to read weekly experience essence count.", ex);
                return 0;
            }
        }

        private static TextBlock CreateHintText(string text)
        {
            var hint = new TextBlock
            {
                Text = text,
                FontSize = 12,
                Margin = new Thickness(14, 14, 2, 4),
            };
            hint.SetResourceReference(TextBlock.ForegroundProperty, "OverlayHintTextBrush");
            return hint;
        }

        /// <summary>기간 내 아이템 스냅샷을 이름·등급별로 합산해 표시 순서대로 돌려준다. (UI 요소를 만들지 않으므로 백그라운드에서 호출)</summary>
        private static List<(string Name, ItemDropGrade Grade, int Count)> AggregateWeekItems(DateTime weekStart, DateTime weekEnd)
        {
            List<ItemLogSnapshotEntry> snapshots;
            try
            {
                snapshots = ItemCalendarWindow.ReadItemSnapshotsForRange(weekStart, weekEnd);
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to read weekly item snapshots.", ex);
                snapshots = new List<ItemLogSnapshotEntry>();
            }

            return snapshots
                .Where(s => !string.IsNullOrWhiteSpace(s.ItemName))
                .GroupBy(s => (Name: ItemCalendarEntryViewModel.ApplyDisplayNameAlias(s.DisplayName ?? s.ItemName ?? string.Empty), s.Grade))
                .Select(g => (g.Key.Name, g.Key.Grade, Count: g.Sum(s => Math.Max(1, s.Count))))
                .OrderBy(x => x.Grade switch
                {
                    ItemDropGrade.Special => 0,
                    ItemDropGrade.Rare => 1,
                    _ => 2,
                })
                .ThenByDescending(x => x.Count)
                .ThenBy(x => x.Name, StringComparer.Ordinal)
                .ToList();
        }

        private static void BuildRows(StackPanel panel, List<(string Name, ItemDropGrade Grade, int Count)> aggregated)
        {
            if (aggregated.Count == 0)
            {
                panel.Children.Add(CreateHintText("해당 주의 획득 기록이 없습니다."));
                return;
            }

            var tiles = new List<Border>();
            foreach (var (name, grade, count) in aggregated)
            {
                // 아이콘은 달력과 같은 매핑, 이름 색은 아이템 필터(획득 알림·달력)와 같은 등급 색
                ImageSource? icon = null;
                try { icon = ItemIconLoader.LoadTrimmed(ItemCalendarEntryViewModel.GetIconUri(name)); }
                catch (Exception ex) { AppLogger.Warn($"Failed to load item icon '{name}'.", ex); }
                tiles.Add(MakeItemTile(name, icon, ChatBrushResolver.ForItemGrade(grade), out TextBlock countText));
                countText.Text = $"x{count:N0}";
            }

            for (int i = 0; i < tiles.Count; i += 2)
                panel.Children.Add(MakePair(tiles[i], i + 1 < tiles.Count ? tiles[i + 1] : null));
        }
    }
}
