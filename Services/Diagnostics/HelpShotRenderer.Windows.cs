using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TWChatOverlay.Models;

namespace TWChatOverlay.Services
{
    /// <summary>실제 창 · 뷰에 견본 값을 채워 도움말 그림으로 쓴다.</summary>
    public static partial class HelpShotRenderer
    {
        // ===== 실제 프로그램 창 렌더: 진짜 창/뷰를 인스턴스화해 그 모습 그대로 찍는다 =====

        private static readonly FontFamily RealFont = new("Malgun Gothic");

        /// <summary>창을 화면에 띄우지 않고 루트 비주얼만 분리해 렌더 대상으로 쓴다.</summary>
        private static FrameworkElement WindowRoot(Window w)
        {
            var root = (FrameworkElement)w.Content;
            // 분리하면 창에 걸린 DataContext 상속이 끊기므로 루트에 로컬 값으로 옮긴다
            // (분리 전 root.DataContext는 상속값을 돌려주므로 null 검사로는 거를 수 없다)
            if (w.DataContext != null)
                root.DataContext = w.DataContext;
            w.Content = null;
            try { w.Close(); } catch { }
            root.HorizontalAlignment = HorizontalAlignment.Left;
            return root;
        }

        /// <summary>실제 외치기 토스트 창.</summary>
        private static FrameworkElement RealShoutToast(string message, double? fontSize = null)
        {
            var settings = new ChatSettings();
            if (fontSize.HasValue)
                settings.ShoutToastFontSize = fontSize.Value;
            var root = WindowRoot(new Views.ShoutToastWindow(message, RealFont, settings));
            return Fit(root);
        }

        /// <summary>실제 경험치 알림 창.</summary>
        private static FrameworkElement RealExpAlert(string message, double? fontSize = null)
        {
            var settings = new ChatSettings();
            if (fontSize.HasValue)
                settings.ExperienceAlertFontSize = fontSize.Value;
            var w = new Views.ExperienceAlertWindow(settings);
            w.SetMessage(message);
            var root = WindowRoot(w);
            return Fit(root);
        }

        /// <summary>실제 던전 알림 창 (입장 횟수·웨이브 등 공용).</summary>
        private static FrameworkElement RealDungeonAlert(string message)
        {
            var root = WindowRoot(new Views.DungeonCountDisplayWindow(message, RealFont, durationSeconds: 0, new ChatSettings()));
            return Fit(root);
        }

        /// <summary>실제 필드 보스 알림 팝업 창.</summary>
        private static FrameworkElement RealBossToast(string bossName, string label)
        {
            var w = new Views.BossAlertToastWindow();
            w.SetAlert(bossName, label);
            var root = WindowRoot(w);
            return Fit(root);
        }

        /// <summary>실제 아이템 획득 토스트 창.</summary>
        private static FrameworkElement RealItemToast(string itemName, ItemDropGrade grade)
        {
            var root = WindowRoot(new Views.ItemDropToastWindow(itemName, grade, RealFont));
            return Fit(root);
        }

        /// <summary>실제 경험치 추적 뷰 + 견본 값.</summary>
        private static FrameworkElement RealExpTracker()
        {
            return Fit(new Views.ExpTrackerView
            {
                DataContext = new ExpTrackerSample(),
                HorizontalAlignment = HorizontalAlignment.Left,
            });
        }

        private sealed class ExpTrackerSample
        {
            public string TotalExpValueDisplay { get; } = "852.4억";
            public string ExpPerHourDisplay { get; } = "82.3억";
            public string LastGainedExpDisplay { get; } = "152만";
            public string GainCountDisplay { get; } = "128";
            public bool ShowGainCountDisplay { get; } = true;
            public string ElapsedDisplay { get; } = "47분";
            public bool ShowElapsedDisplay { get; } = true;
            public bool IsMeasurementStopped { get; } = false;
            public System.Windows.Input.ICommand? ResetExpCommand { get; } = null;
        }

        /// <summary>실제 버프 추적 창 + 견본 버프 (Has* 세터가 private이라 같은 모양의 견본 DataContext로 교체).</summary>
        private static FrameworkElement RealBuffTracker()
        {
            var settings = new ChatSettings();
            var tracker = new BuffTrackerService(settings, suppressEndSound: true);
            var root = WindowRoot(new Views.BuffTrackerWindow(tracker, settings));
            root.DataContext = new BuffTrackerSample();
            return Fit(root);
        }

        private sealed class BuffTrackerSample
        {
            public bool HasRareBuffs { get; } = true;
            public bool HasExpBuffs { get; } = true;
            public System.Collections.ObjectModel.ObservableCollection<BuffTrackerService.BuffDisplayItem> ActiveRareBuffs { get; } = new();
            public System.Collections.ObjectModel.ObservableCollection<BuffTrackerService.BuffDisplayItem> ActiveExpBuffs { get; } = new();

            public BuffTrackerSample()
            {
                ActiveRareBuffs.Add(new BuffTrackerService.BuffDisplayItem("레어 하트", "00:08", BuffIcon("RareHeart.png"), 0, isRare: true));
                ActiveExpBuffs.Add(new BuffTrackerService.BuffDisplayItem("경험의 하트", "14:32", BuffIcon("ExpHeart.png"), 0));
                ActiveExpBuffs.Add(new BuffTrackerService.BuffDisplayItem("EOS", "02:05", BuffIcon("EOS.png"), 1));
            }

            private static ImageSource BuffIcon(string file)
            {
                try
                {
                    return PackImageCache.Get($"pack://application:,,,/Data/images/Buff/{file}");
                }
                catch
                {
                    // 리소스가 없어도 예시 렌더링은 계속되도록 빈 이미지로 대체한다 (BuffDisplayItem은 null 아이콘을 받지 않는다)
                    var empty = new DrawingImage();
                    empty.Freeze();
                    return empty;
                }
            }
        }

        /// <summary>주간 통계 창은 탭 줄이 있어 합계 카드까지 보이려면 더 길게 남긴다.</summary>
        private const double StatsTopHeight = 208;

        /// <summary>실제 주간 통계 창의 보물창고 탭 + 견본 회차 데이터.</summary>
        private static FrameworkElement RealTreasurySummary()
        {
            var window = Views.WeeklyStatsWindow.CreateForRender(new ChatSettings(), Views.WeeklyStatsTab.Treasury);
            window.TreasuryPanel.ShowLive(new[] { 12, 9, 11 }, 3);
            return Fit(WindowRoot(window));
        }

        /// <summary>실제 주간 통계 창의 어밴던로드 탭 + 견본 주간 데이터.</summary>
        private static FrameworkElement RealAbandonSummary()
        {
            var window = Views.WeeklyStatsWindow.CreateForRender(new ChatSettings(), Views.WeeklyStatsTab.AbandonRoad);
            window.AbandonPanel.DataContext = new AbandonSummarySample();
            return Fit(WindowRoot(window));
        }

        private sealed class AbandonSummarySample
        {
            public string WeekText { get; } = "12/14 (월) ~ 12/20 (일)";
            public string SummaryText { get; } = "1억 2350만";
            public System.Collections.ObjectModel.ObservableCollection<AbandonMonthlyStoneSummaryEntryViewModel> StoneEntries { get; } = new()
            {
                new("하급 마정석", "pack://application:,,,/Data/images/Item/하급마정석.png", 42),
                new("중급 마정석", "pack://application:,,,/Data/images/Item/중급마정석.png", 17),
                new("상급 마정석", "pack://application:,,,/Data/images/Item/상급마정석.png", 5),
                new("최상급 마정석", "pack://application:,,,/Data/images/Item/최상급마정석.png", 1),
            };
        }

        /// <summary>실제 던전 특수 알림 창 (감전 · 반사 · 숫자 맞추기).</summary>
        private static FrameworkElement RealSpecialAlert(Views.DungeonAlertSource source, string title, string message)
        {
            var window = (Window)Activator.CreateInstance(typeof(Views.DungeonAlertWindow), Hidden, null, new object?[] { new ChatSettings(), source }, null)!;
            Field<HeaderedContentControl>(window, "_card").Header = title;
            Field<TextBlock>(window, "_bodyText").Text = message;
            Invoke(window, "ApplyBodyColor", window, source, false);
            return Fit(WindowRoot(window));
        }

        /// <summary>실제 보급품 탈환 발판 창 + 견본 순서.</summary>
        private static FrameworkElement RealPadOrder()
        {
            var window = new Views.RecaptureSupplyPadOrderWindow(new ChatSettings());
            Invoke(window, "ApplyColors", (object)new[] { "파", "노", "빨" });
            window.PhraseText.Text = "파란 하늘 · 개나리 · 붉은 장미";
            var root = WindowRoot(window);
            (root.Width, root.Height) = (window.Width, window.Height);
            return Fit(root);
        }

        /// <summary>실제 에토스 방향 안내.</summary>
        private static FrameworkElement RealEtosDirection()
        {
            var view = new Views.Addons.EclipseAddonView { HorizontalAlignment = HorizontalAlignment.Center };
            view.ArrowText.Text = "↗";
            view.DirectionImage.Source = PackImageCache.Get("pack://application:,,,/Data/images/Etos/NE.png");
            view.DirectionImage.Visibility = Visibility.Visible;
            return view;
        }

        /// <summary>실제 던전 타이머 결과 창(작은 모드) + 견본 기록.</summary>
        private static FrameworkElement RealContentTimer()
        {
            var view = new TimerView { GroupKey = "apetiria", Title = "아페티리아", TitleSub = "3/7", ShowTotal = true, PreviousHeaderText = "직전 판" };
            (string Name, double Average, double Previous, double Current)[] rows =
            {
                ("1보스", 58, 56, 52), ("석상", 74, 71, 73), ("2보스", 95, 98, 88),
            };
            foreach (var (name, average, previous, current) in rows)
            {
                var row = new TimerRow { Name = name, Highlight = name == "2보스" };
                (row.Seconds[0], row.Seconds[1], row.Seconds[2]) = (average, previous, current);
                view.Rows.Add(row);
                view.Totals[0] = (view.Totals[0] ?? 0) + average;
                view.Totals[1] = (view.Totals[1] ?? 0) + previous;
                view.Totals[2] = (view.Totals[2] ?? 0) + current;
            }

            var window = new Views.ContentTimerWindow(new ChatSettings());
            SetField(window, "_compact", true);
            window.RefreshView(view);
            return Fit(WindowRoot(window));
        }

        // 창의 표시 함수는 Show()까지 부르므로, 화면에 띄우지 않고 내용만 채우려고 내부 멤버를 직접 쓴다
        private const System.Reflection.BindingFlags Hidden = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static
            | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;

        private static T Field<T>(object target, string name) => (T)target.GetType().GetField(name, Hidden)!.GetValue(target)!;

        private static void SetField(object target, string name, object? value) => target.GetType().GetField(name, Hidden)!.SetValue(target, value);

        private static void Invoke(object target, string name, params object?[] args) => target.GetType().GetMethod(name, Hidden)!.Invoke(target, args);

        /// <summary>판 안쪽 폭보다 넓은 창은 비율 그대로 줄인다.</summary>
        private static FrameworkElement Fit(FrameworkElement element)
        {
            element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double inner = _panelWidth - 2 * (PanelPadding + 1);
            if (element.DesiredSize.Width <= inner)
                return element;
            return new Viewbox { Child = element, Width = inner, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left };
        }
    }
}
