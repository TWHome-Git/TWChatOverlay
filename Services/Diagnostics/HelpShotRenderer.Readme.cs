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
    /// <summary>README 전용 그림: 켬/끔 스위치 없이 내용만 넓은 판에 그린다.</summary>
    public static partial class HelpShotRenderer
    {
        private const double ReadmePanelWidth = 448;
        private const double ReadmeLineSize = 13;

        private static void RenderReadmeShots(string outDir)
        {
            (_panelWidth, _lineSize) = (ReadmePanelWidth, ReadmeLineSize);
            Save(outDir, "readme_category_prefix.png", PanelPlain(
                Line(("[일반] ", NormalCol), ("아나이스 : 어비스 가실 분?", NormalCol)),
                Line(("[팀] ", TeamCol), ("로아미니 : 상실의 섬으로 와주세요", TeamCol)),
                Line(("[클럽] ", ClubCol), ("벤야 : 클럽 보스 5초 후 잡아요", ClubCol)),
                Line(("[외치기] ", ShoutCol), ("티치엘", ShoutCol), (" : 훈장 50개 삽니다", ShoutCol))));

            Save(outDir, "readme_eta_range.png", PanelPlain(
                Line(("보리스", NormalCol), ("[15]", Range1Col), (" : ㅎㅇ", NormalCol)),
                Line(("루시안", NormalCol), ("[33]", Range2Col), (" : 에오니스 라피스 팝니다", NormalCol)),
                Line(("벤야", NormalCol), ("[55]", Range3Col), (" : 어비스 가실 분?", NormalCol)),
                Line(("로아미니", NormalCol), ("[71]", Range4Col), (" : 상실의 섬으로 와주세요", NormalCol)),
                Line(("아나이스", NormalCol), ("[92]", Range5Col), (" : 클럽 보스 5초 후 잡아요", NormalCol))));

            Save(outDir, "readme_messenger_eta.png", RealMessengerEta());

            Save(outDir, "readme_shout_toast.png", PanelPlain(
                Line(("외치기 : 훈장 50개 삽니다 [티치엘]", ShoutCol)),
                RealShoutToast("훈장 50개 삽니다 [티치엘]")));

            Save(outDir, "readme_keyword_color.png", PanelPlain(
                Line(("외치기 : ", ShoutCol), ("세크리드 주화 주머니", Color.FromRgb(0xFF, 0x5A, 0x5A)), (" 팝니다 [김주화]", ShoutCol)),
                Line(("외치기 : 클럽원 모집 [김클럽]", ShoutCol)),
                DimLine("(키워드: @세크리드 주화 주머니)")));

            Save(outDir, "readme_exp_tracker.png", PanelPlain(RealExpTracker()));
            Save(outDir, "readme_exp_cum.png", PanelPlain(RealExpAlert("150억 달성")));
            Save(outDir, "readme_hunt_record.png", RealHuntRecord());
            Save(outDir, "readme_dungeon_timer.png", PanelPlain(RealContentTimer()));
            Save(outDir, "readme_abandon_count.png", PanelPlain(RealDungeonAlert("어밴던로드 - 필멸의 땅 3/10")));
            Save(outDir, "readme_abandon_gold.png", PanelPlain(RealAbandonSummary()));

            Save(outDir, "readme_item_drop.png", PanelPlain(
                Line(("[설계자의 반지] 을 획득하였습니다.", SystemCol)),
                RealItemToast("설계자의 반지", ItemDropGrade.Rare)));

            Save(outDir, "readme_buff_tracker.png", PanelPlain(RealBuffTracker()));

            // 일일/주간 컨텐츠 창 — 실제 창의 일반 상태와 설정 상태
            Save(outDir, "readme_daily_weekly.png", RealDailyWeekly(settingsOpen: false));
            Save(outDir, "readme_daily_weekly_settings.png", RealDailyWeekly(settingsOpen: true));

            // 수익 월별 통계 달력 — 실제 창 + 샘플 데이터
            Save(outDir, "readme_item_calendar.png", RealItemCalendar());
            (_panelWidth, _lineSize) = (PaneWidth, PaneLineSize);
        }

        /// <summary>실제 수익 월별 통계(달력) 창 — 이번 달 달력에 샘플 획득 내역을 채워 찍는다.</summary>
        private static FrameworkElement RealItemCalendar()
        {
            var settings = new ChatSettings();
            var w = new Views.ItemCalendarWindow(settings, new LogAnalysisService(settings));

            DateTime monthStart = new(DateTime.Today.Year, DateTime.Today.Month, 1);
            var samples = new System.Collections.Generic.List<ItemLogSnapshotEntry>
            {
                new() { Date = monthStart.AddDays(4), ItemName = "설계자의 반지", DisplayName = "설계자의 반지", Grade = ItemDropGrade.Rare, Count = 1 },
                new() { Date = monthStart.AddDays(11), ItemName = "세크리드 주화", DisplayName = "세크리드 주화", Grade = ItemDropGrade.Normal, Count = 3 },
                new() { Date = monthStart.AddDays(11), ItemName = "경험의 정수", DisplayName = "경험의 정수", Grade = ItemDropGrade.Normal, Count = 1, ExperienceEssenceCount = 1 },
                new() { Date = monthStart.AddDays(19), ItemName = "레어의 심장", DisplayName = "레어의 심장", Grade = ItemDropGrade.Rare, Count = 1 },
            };
            w.ApplySampleMonthForRender(samples);

            var root = WindowRoot(w);
            root.Width = 1240;
            root.Height = 780;
            return root;
        }

        /// <summary>실제 1:1 대화 에타 확인 창 + 지어낸 아이디 (닮은 아이디 주의 줄까지 보이게).</summary>
        private static FrameworkElement RealMessengerEta()
        {
            var window = new Views.MessengerEtaToastWindow(RealFont, new ChatSettings());
            window.SetEntries(new[]
            {
                new MessengerEtaEntry("티치엘", 71, "티치엘"),
                new MessengerEtaEntry("티치앨", null, null, new[] { new EtaLookalike("티치엘", 71, EtaLookalikeKind.Confusable) }),
                new MessengerEtaEntry("티치엘1", null, null, new[] { new EtaLookalike("티치엘", 71, EtaLookalikeKind.OneEdit) }),
            });
            return Fit(WindowRoot(window));
        }

        /// <summary>실제 사냥 기록 창 + 지어낸 판 다섯 개. 창의 조회 함수는 기록 파일을 읽으므로 그리는 함수만 부른다.</summary>
        private static FrameworkElement RealHuntRecord()
        {
            DateTime day = DateTime.Today;
            (double Hour, int Minutes, long Essences)[] runs = { (9.2, 42, 34), (11.5, 55, 47), (14, 63, 58), (19.4, 38, 31), (21.3, 71, 66) };
            var sessions = new System.Collections.Generic.List<ExpHuntSession>();
            foreach (var (hour, minutes, essences) in runs)
            {
                DateTime start = day.AddHours(hour);
                sessions.Add(new ExpHuntSession { StartedAt = start, EndedAt = start.AddMinutes(minutes), TotalExp = essences * 10_000_000_000, GainCount = minutes * 85 });
            }

            var window = (Window)Activator.CreateInstance(typeof(Views.ExpHuntRecordWindow), Hidden, null, new object?[] { new ExpHuntSessionService(), new ChatSettings() }, null)!;
            SetField(window, "_all", sessions);
            SetField(window, "_days", new System.Collections.Generic.List<DateTime> { day });
            SetField(window, "_selectedDay", day);
            Invoke(window, "RenderDay");
            FrameworkElement root = WindowRoot(window);
            root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            root.Width = root.DesiredSize.Width; // README 판보다 넓은 창이라 폭을 정해 두지 않으면 오른쪽이 잘린다
            return root;
        }

        /// <summary>배지 없는 어두운 채팅 판 (README 삽입용).</summary>
        private static FrameworkElement PanelPlain(params UIElement[] lines)
        {
            var stack = new StackPanel { Margin = new Thickness(10, 10, 10, 8) };
            foreach (var line in lines)
                stack.Children.Add(line);

            return new Border
            {
                Width = _panelWidth,
                Background = new SolidColorBrush(PanelBg),
                BorderBrush = new SolidColorBrush(BorderCol),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Child = stack,
            };
        }

        /// <summary>실제 일일/주간 컨텐츠 창 (일반/설정 상태). 실제 창 크기로 잘라 내부 스크롤 상태 그대로 찍는다.</summary>
        private static FrameworkElement RealDailyWeekly(bool settingsOpen)
        {
            var w = new Views.DailyWeeklyContentWindow(new ChatSettings());
            w.IsSettingsOpen = settingsOpen;
            var root = WindowRoot(w);
            root.Width = 280;
            root.Height = 540;
            return root;
        }
    }
}
