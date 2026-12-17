using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using TWChatOverlay.Models;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// '주간 통계' 창의 보물창고 탭: 이번 주 1~7회차의 금화 주머니 획득 수와 합계·평균을 보여준다.
    /// </summary>
    public sealed class TreasuryStatsPanel : UserControl, IWeeklyStatsPanel
    {
        private const int MaxRuns = 7;
        private const double BarAreaHeight = 96;
        private const string SeedPouchIconUri = "pack://application:,,,/Data/images/Item/시드.png";
        // 한 회차는 2분 30초. 그동안은 기록을 다시 읽지 않고 실시간으로 센 값을 보인다
        private static readonly TimeSpan LiveRunDuration = TimeSpan.FromMinutes(2.5);

        private readonly TextBlock[] _runValues = new TextBlock[MaxRuns];
        private readonly TextBlock[] _runSeeds = new TextBlock[MaxRuns];
        private readonly TextBlock[] _runLabels = new TextBlock[MaxRuns];
        private readonly Border[] _runColumns = new Border[MaxRuns];
        private readonly Border[] _runBars = new Border[MaxRuns];
        private readonly TextBlock _totalText;
        private readonly TextBlock _averageText;
        private readonly ChatSettings _settings;
        private DateTime _liveUntilUtc;
        private int _rebuildVersion;

        public TreasuryStatsPanel(ChatSettings settings)
        {
            _settings = settings;

            TextBlock caption = OverlayTiles.MakeText("이번 주 금화 주머니 획득", 12, "OverlayMutedTextBrush");
            caption.HorizontalAlignment = HorizontalAlignment.Center;
            caption.Margin = new Thickness(0, 11, 0, 11);

            // 합계 · 회차 평균
            _totalText = OverlayTiles.MakeText(string.Empty, 28, "OnAccentTextBrush", bold: true);
            _averageText = OverlayTiles.MakeText(string.Empty, 12, "OnAccentMutedTextBrush");
            var texts = new StackPanel();
            texts.Children.Add(OverlayTiles.MakeText("합계", 12, "OnAccentMutedTextBrush"));
            texts.Children.Add(_totalText);
            texts.Children.Add(_averageText);
            var pouch = new Image { Width = 44, Height = 44, Margin = new Thickness(10, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center, Source = PackImageCache.Get(SeedPouchIconUri) };
            RenderOptions.SetBitmapScalingMode(pouch, BitmapScalingMode.NearestNeighbor);
            DockPanel.SetDock(pouch, Dock.Right);
            var totals = new DockPanel();
            totals.Children.Add(pouch);
            totals.Children.Add(texts);
            var body = new StackPanel();
            body.Children.Add(OverlayTiles.MakeTile(totals, new Thickness(18, 11, 14, 13), "AccentBrush"));

            // 회차마다 세로 막대 하나
            var runs = new UniformGrid { Rows = 1 };
            for (int i = 0; i < MaxRuns; i++)
                runs.Children.Add(MakeRunColumn(i));
            Border runsTile = OverlayTiles.MakeTile(runs, new Thickness(6));
            runsTile.Margin = new Thickness(0, OverlayTiles.Gap, 0, 0);
            body.Children.Add(runsTile);

            Content = OverlayChrome.MakeScrollBody(caption, body);
        }

        /// <summary>탭이 열렸다: 저장된 이번 주 값을 보이고, 기록에서 다시 세어 채운다.</summary>
        public void Activate()
        {
            if (DateTime.UtcNow < _liveUntilUtc)
                return;

            UpdateState(_settings.Alerts.Dungeon.TreasuryRunCounts.ToArray(), currentRun: 0);
            // 실시간 감지가 놓친 판(기능 꺼짐·앱 미실행)까지 이번 주 로그 아카이브로 복원
            _ = RefreshFromLogArchiveAsync();
        }

        public void Deactivate()
        {
        }

        /// <summary>던전에서 실시간으로 센 값을 보인다.</summary>
        public void ShowLive(IReadOnlyList<int> runCounts, int currentRun)
        {
            _liveUntilUtc = DateTime.UtcNow + LiveRunDuration;
            _rebuildVersion++;
            UpdateState(runCounts, currentRun);
        }

        /// <summary>회차 한 칸: 가장 많은 회차를 가득으로 한 막대, 그 아래 금화 주머니 수 · 값 · 회차 이름.</summary>
        private Border MakeRunColumn(int index)
        {
            _runValues[index] = OverlayTiles.MakeText(string.Empty, 14, "TextBrush", bold: true);
            _runSeeds[index] = OverlayTiles.MakeText(string.Empty, 11, "OverlayMutedTextBrush");
            _runLabels[index] = OverlayTiles.MakeText($"{index + 1}회차", 11, "OverlayHintTextBrush");
            _runLabels[index].Margin = new Thickness(0, 5, 0, 0);
            _runBars[index] = new Border { Width = 22, CornerRadius = new CornerRadius(6), VerticalAlignment = VerticalAlignment.Bottom };

            var stack = new StackPanel();
            stack.Children.Add(new Border { Child = _runBars[index], Height = BarAreaHeight, Margin = new Thickness(0, 0, 0, 6) });
            foreach (TextBlock text in new[] { _runValues[index], _runSeeds[index], _runLabels[index] })
            {
                text.HorizontalAlignment = HorizontalAlignment.Center;
                stack.Children.Add(text);
            }
            _runColumns[index] = new Border { Child = stack, Padding = new Thickness(0, 10, 0, 8), CornerRadius = new CornerRadius(9) };
            return _runColumns[index];
        }

        // 금화 주머니 1개당 시드 가치 (50만)
        private const long GoldPouchSeedValue = 500_000;

        private static string FormatGoldValue(long count)
            => AppServices.Get<WeeklySeedRewardService>().FormatSeed(count * GoldPouchSeedValue);

        private void UpdateState(IReadOnlyList<int> runCounts, int currentRun)
        {
            int most = Math.Max(1, runCounts.DefaultIfEmpty(0).Max());
            for (int i = 0; i < MaxRuns; i++)
            {
                bool started = i < runCounts.Count;
                bool isCurrent = i == currentRun - 1;
                _runValues[i].Text = started ? $"{runCounts[i]}개" : "-";
                _runValues[i].SetResourceReference(TextBlock.ForegroundProperty,
                    isCurrent ? "OverlayAccentTextBrush" : started ? "TextBrush" : "OverlayHintTextBrush");
                _runSeeds[i].Text = started ? FormatGoldValue(runCounts[i]) : " ";
                _runLabels[i].SetResourceReference(TextBlock.ForegroundProperty, isCurrent ? "TextBrush" : "OverlayHintTextBrush");

                // 아직 안 돈 회차는 바닥에 얇은 자리만 남긴다
                _runBars[i].Height = Math.Max(4, started ? BarAreaHeight * runCounts[i] / most : 0);
                _runBars[i].SetResourceReference(Border.BackgroundProperty,
                    isCurrent ? "AccentBrush" : started ? "OverlayTileBarBrush" : "OverlayTileEvenPillBrush");
                if (isCurrent)
                    _runColumns[i].SetResourceReference(Border.BackgroundProperty, "OverlayTileBestBackgroundBrush");
                else
                    _runColumns[i].Background = Brushes.Transparent;
            }

            int total = runCounts.Sum();
            _totalText.Text = $"{total}개 · {FormatGoldValue(total)}";
            if (runCounts.Count > 0)
            {
                double average = (double)total / runCounts.Count;
                long averageSeed = (long)Math.Round(average * GoldPouchSeedValue);
                _averageText.Text = $"회차 평균 {average:F1}개 · {AppServices.Get<WeeklySeedRewardService>().FormatSeed(averageSeed)}";
            }
            else
            {
                _averageText.Text = "회차 평균 -";
            }
        }

        /// <summary>이번 주 보물창고 이력을 로그 아카이브에서 재집계해 화면과 저장값을 갱신한다. 그 사이 회차가 시작되면 결과를 버린다.</summary>
        private async Task RefreshFromLogArchiveAsync()
        {
            int version = ++_rebuildVersion;
            try
            {
                DateTime today = DateTime.Today;
                DateTime weekStart = LogTextClassifier.GetWeekStart(today);
                var (counts, _) = await AppServices.Get<TreasuryHistoryService>().GetWeekAsync(_settings.ChatLogFolderPath, weekStart);
                if (version != _rebuildVersion)
                    return;

                var dungeon = _settings.Alerts.Dungeon;
                dungeon.TreasuryWeekKey = LogTextClassifier.GetIsoWeekKey(today);
                dungeon.TreasuryRunCounts.Clear();
                foreach (int count in counts)
                    dungeon.TreasuryRunCounts.Add(count);
                ConfigService.SaveDeferred(_settings);
                UpdateState(counts, currentRun: 0);
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to rebuild treasury counts from log archive.", ex);
            }
        }
    }
}
