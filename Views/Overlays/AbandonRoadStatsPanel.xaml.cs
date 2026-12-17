using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using TWChatOverlay.Models;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    /// <summary>'주간 통계' 창의 어밴던로드 탭: 한 주의 합계 금액과 마정석 개수를 보여준다.</summary>
    public partial class AbandonRoadStatsPanel : UserControl, IWeeklyStatsPanel, INotifyPropertyChanged
    {
        private static readonly string AbandonDirectoryPath = LogStoragePaths.AbandonDirectory;

        private const string AbandonDaySummarySuffix = ".summary.day.json";

        private readonly ObservableCollection<AbandonMonthlyStoneSummaryEntryViewModel> _stoneEntries = new();
        private string _weekText = string.Empty;
        private string _summaryText = string.Empty;
        private bool _isLoading;
        private int _loadVersion;
        private DateTime _displayWeekStart;

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>사용자가 이 탭을 만졌을 때 (주 이동).</summary>
        public event Action? UserInteracted;

        public AbandonRoadStatsPanel()
        {
            InitializeComponent();
            DataContext = this;
            _displayWeekStart = GetCurrentWeekRange().WeekStart;
            UpdateHeaderText(GetCurrentWeekRange());
        }

        public ObservableCollection<AbandonMonthlyStoneSummaryEntryViewModel> StoneEntries => _stoneEntries;

        public string WeekText
        {
            get => _weekText;
            private set
            {
                if (_weekText == value)
                    return;
                _weekText = value;
                OnPropertyChanged(nameof(WeekText));
            }
        }

        public string SummaryText
        {
            get => _summaryText;
            private set
            {
                if (_summaryText == value)
                    return;
                _summaryText = value;
                OnPropertyChanged(nameof(SummaryText));
            }
        }

        public bool IsLoading
        {
            get => _isLoading;
            private set
            {
                if (_isLoading == value)
                    return;
                _isLoading = value;
                OnPropertyChanged(nameof(IsLoading));
            }
        }

        /// <summary>탭이 열렸다: 보고 있던 주를 기록에서 다시 읽는다.</summary>
        public void Activate() => _ = LoadWeekAsync(_displayWeekStart);

        public void Deactivate()
        {
        }

        /// <summary>표시 주를 이동한다 (이번 주 이후로는 이동 불가).</summary>
        private void ChangeWeek(int deltaWeeks)
        {
            DateTime currentWeekStart = GetCurrentWeekRange().WeekStart;
            DateTime target = _displayWeekStart.AddDays(7 * deltaWeeks);
            if (target > currentWeekStart)
                target = currentWeekStart;

            UserInteracted?.Invoke();
            _ = LoadWeekAsync(target);
        }

        private void PrevWeek_Click(object sender, RoutedEventArgs e) => ChangeWeek(-1);

        private void NextWeek_Click(object sender, RoutedEventArgs e) => ChangeWeek(1);

        private async Task LoadWeekAsync(DateTime today)
        {
            int version = ++_loadVersion;
            var (weekStart, weekEnd) = GetCurrentWeekRange(today);
            _displayWeekStart = weekStart;
            NextWeekButton.IsEnabled = weekStart < GetCurrentWeekRange().WeekStart;
            UpdateHeaderText((weekStart, weekEnd));
            IsLoading = true;

            try
            {
                AbandonMonthlySummarySnapshotEntry summary = await Task.Run(() => BuildWeeklySummary(weekStart, weekEnd)).ConfigureAwait(true);
                if (version != _loadVersion)
                    return;
                UpdateSummary(summary);
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to load Abandon weekly summary popup.", ex);
                if (version != _loadVersion)
                    return;
                UpdateSummary(new AbandonMonthlySummarySnapshotEntry { MonthStart = weekStart.Date });
            }
            finally
            {
                if (version == _loadVersion)
                    IsLoading = false;
            }
        }

        private AbandonMonthlySummarySnapshotEntry BuildWeeklySummary(DateTime weekStart, DateTime weekEnd)
        {
            var summary = new AbandonMonthlySummarySnapshotEntry { MonthStart = weekStart.Date };
            if (!Directory.Exists(AbandonDirectoryPath))
                return summary;

            // 실시간 요약은 1초 모아 쓰므로 읽기 전에 내려 쓴다
            AppServices.TryGet<ReadableLogArchiveService>()?.FlushAll();
            for (DateTime day = weekStart.Date; day <= weekEnd.Date; day = day.AddDays(1))
            {
                string dayPath = Path.Combine(AbandonDirectoryPath, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + AbandonDaySummarySuffix);
                if (!TryLoadSummarySnapshot(dayPath, out AbandonMonthlySummarySnapshotEntry daySummary))
                    continue;

                summary.TotalEntryFeeMan += daySummary.TotalEntryFeeMan;
                summary.Low += daySummary.Low;
                summary.LowLoss += daySummary.LowLoss;
                summary.Mid += daySummary.Mid;
                summary.High += daySummary.High;
                summary.Top += daySummary.Top;
            }

            return summary;
        }

        private static bool TryLoadSummarySnapshot(string path, out AbandonMonthlySummarySnapshotEntry summary)
        {
            summary = new AbandonMonthlySummarySnapshotEntry();
            if (!File.Exists(path))
                return false;

            try
            {
                string json = File.ReadAllText(path, Encoding.UTF8);
                var loaded = JsonSerializer.Deserialize<AbandonMonthlySummarySnapshotEntry>(json);
                if (loaded == null)
                    return false;

                summary = loaded;
                return true;
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Failed to read Abandon weekly summary snapshot '{path}'.", ex);
                return false;
            }
        }

        public void UpdateSummary(AbandonMonthlySummarySnapshotEntry summary)
            => FillSummary(summary.NetProfitMan, summary.Low, summary.Mid, summary.High, summary.Top, summary.LowLoss);

        public void UpdateSummary(AbandonSummaryValue summary)
        {
            // 실시간 갱신은 이번 주 데이터 — 과거 주를 보는 중이면 화면을 덮어쓰지 않는다
            if (_displayWeekStart != GetCurrentWeekRange().WeekStart)
                return;

            FillSummary(summary.NetProfitMan, summary.Low, summary.Mid, summary.High, summary.Top, summary.LowLoss);
        }

        private void FillSummary(long netProfitMan, long low, long mid, long high, long top, long lowLoss)
        {
            SummaryText = AbandonSummaryCalculator.FormatManAmount(netProfitMan);
            AbandonStoneRows.Fill(StoneEntries, low, mid, high, top, lowLoss);
        }

        private static (DateTime WeekStart, DateTime WeekEnd) GetCurrentWeekRange(DateTime? now = null)
        {
            DateTime weekStart = LogTextClassifier.GetWeekStart((now ?? DateTime.Today).Date);
            DateTime weekEnd = weekStart.AddDays(6);
            return (weekStart, weekEnd);
        }

        private void UpdateHeaderText((DateTime WeekStart, DateTime WeekEnd) range)
        {
            WeekText = $"{range.WeekStart:yyyy.MM.dd} ~ {range.WeekEnd:yyyy.MM.dd}";
        }

        private void OnPropertyChanged(string propertyName)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
