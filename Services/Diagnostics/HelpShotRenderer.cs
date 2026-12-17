using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.DependencyInjection;
using TWChatOverlay.Models;

namespace TWChatOverlay.Services
{
    /// <summary>
    /// 설정 화면의 '미리보기 도움말' 칸에 넣을 예시 그림을 만든다. 실행: TWChatOverlay.exe --render-help-shots [출력폴더]
    /// 켰을 때의 모습만 담고 상태 글은 넣지 않는다 — 두 장을 견줄 때의 상태는 도움말 칸이 파일 이름 끝(_on · _off · _13 …)을 보고 그림 아래에 적는다.
    /// 칸의 글 폭에 맞춰 그려 줄이지 않고 그대로 보인다. 생성된 PNG는 Data/images/Help/ 에 넣고 리소스로 빌드한다.
    /// </summary>
    public static partial class HelpShotRenderer
    {
        /// <summary>설정 도움말 칸의 그림 폭.</summary>
        private const double PaneWidth = 195;
        private const double PaneLineSize = 12;
        private const double PanelPadding = 8;
        private const double TopHeight = 120;

        private static double _panelWidth = PaneWidth;
        private static double _lineSize = PaneLineSize;

        private static readonly Color PanelBg = ThemeBrushes.GetColor("OverlayWindowBackgroundBrush");
        private static readonly Color BorderCol = ThemeBrushes.GetColor("OverlayWindowBorderBrush");
        private static readonly Color SubText = ThemeBrushes.GetColor("OverlayMutedTextBrush");
        private static readonly Color CardBg = ThemeBrushes.GetColor("OverlayCardBackgroundBrush");
        private static readonly Color TextCol = ThemeBrushes.GetColor("TextBrush");
        private static readonly Color KeywordCol = Color.FromRgb(0xFF, 0x5A, 0x5A);
        private static readonly Color ButtonBg = ThemeBrushes.GetColor("OverlaySurfaceAltBackgroundBrush");
        private static readonly Color ButtonBorderCol = ThemeBrushes.GetColor("ControlBorderBrush");
        private static readonly Color ActiveTabBg = ThemeBrushes.GetColor("SimButtonBackgroundBrush");
        private static readonly Color TabBorderCol = ThemeBrushes.GetColor("ChatTabBorderBrush");
        private static readonly Color TrackOffCol = ThemeBrushes.GetColor("ToggleTrackOffBrush");
        private static readonly Color Mint = ThemeBrushes.Accent;

        // 기본 채팅 색 (ChatSettings 기본값과 동일)
        private static readonly Color NormalCol = Colors.White;
        private static readonly Color TeamCol = Color.FromRgb(0x00, 0xBF, 0xFF);
        private static readonly Color ClubCol = Color.FromRgb(0x00, 0xFF, 0x00);
        private static readonly Color ShoutCol = Color.FromRgb(0xFF, 0x80, 0x00);
        private static readonly Color SystemCol = Color.FromRgb(0xFF, 0xFF, 0x00);
        private static readonly Color SkyCol = Color.FromRgb(0x5A, 0xC8, 0xE8);
        // 에타 레벨 구간별 기본 색 (IdDisplaySettings 기본값과 동일)
        private static readonly Color Range1Col = Color.FromRgb(0xC8, 0xCD, 0xD2);
        private static readonly Color Range2Col = Color.FromRgb(0x7E, 0xE0, 0x81);
        private static readonly Color Range3Col = Color.FromRgb(0x5A, 0xC8, 0xE8);
        private static readonly Color Range4Col = Color.FromRgb(0xC0, 0x8B, 0xFF);
        private static readonly Color Range5Col = Color.FromRgb(0xFF, 0xD8, 0x4A);

        public static void RenderAll(string outDir)
        {
            Directory.CreateDirectory(outDir);
            // 앱을 시작하기 전에 불리면 컨테이너가 비어 있다. 창 생성자가 찾는 것만 채운다
            if (AppServices.TryGet<UiLockService>() == null)
                AppServices.Initialize(services => services.AddSingleton(new ChatSettings())
                    .AddSingleton<UiLockService>().AddSingleton<ContentTimerService>().AddSingleton<WeeklySeedRewardService>());

            RenderChatShots(outDir);
            RenderShoutShots(outDir);
            RenderDisplayShots(outDir);
            RenderTrackerShots(outDir);
            RenderDungeonShots(outDir);
            RenderSystemShots(outDir);
            RenderReadmeShots(outDir);
        }

        private static void SavePanel(string outDir, string name, params UIElement[] lines) => Save(outDir, name + ".png", Panel(lines));

        private static void RenderChatShots(string outDir)
        {
            SavePanel(outDir, "chat_filter",
                Line(("[일반] 안녕하세요", NormalCol)),
                Line(("[팀] 입구로 오세요", TeamCol)),
                Line(("[클럽] 보스 가요", ClubCol)),
                Line(("[외치기] 훈장 삽니다", ShoutCol)),
                Line(("[시스템] 아이템 획득", SystemCol)));

            Save(outDir, "chat_id_sender_sync_on.png", SyncGuideMock(syncOn: true));
            Save(outDir, "chat_id_sender_sync_off.png", SyncGuideMock(syncOn: false));

            SavePanel(outDir, "chat_id_eta_level_on", Line(("벤야", NormalCol), ("[72]", Mint), (" : 어비스 가실 분?", NormalCol)));
            SavePanel(outDir, "chat_id_eta_range_on",
                Line(("보리스", NormalCol), ("[15]", Range1Col), (" : 반가워요", NormalCol)),
                Line(("벤야", NormalCol), ("[55]", Range3Col), (" : 어비스 가요", NormalCol)),
                Line(("리체", NormalCol), ("[85]", Range5Col), (" : 곧 잡아요", NormalCol)));
            SavePanel(outDir, "chat_id_character_on", Line(("비호", NormalCol), ("[아나이스]", SkyCol), (" : 같이 가요", NormalCol)));
            SavePanel(outDir, "chat_id_tag_on", Line(("벤야", NormalCol), ("[단골]", SkyCol), (" : 라피스 팝니다", NormalCol)));
            SavePanel(outDir, "chat_id_club_boss_on", Line(("클럽 공지 : '[클럽 보스] 그람존' 에 '벤야' 님이 참가하셨습니다.", SystemCol)));
            SavePanel(outDir, "chat_id_timestamp_on", Line(("[7시 15분 18초] ", SubText), ("벤야 : 출발!", NormalCol)));

            SavePanel(outDir, "chat_font_13", LineSized(13, ("벤야 : 안녕하세요", NormalCol)));
            SavePanel(outDir, "chat_font_17", LineSized(17, ("벤야 : 안녕하세요", NormalCol)));

            SavePanel(outDir, "chat_category_prefix_on",
                Line(("[일반] ", Mint), ("벤야 : 안녕하세요", NormalCol)),
                Line(("[팀] ", Mint), ("리체 : 입구로 오세요", TeamCol)),
                Line(("[클럽] ", Mint), ("보리스 : 보스 가요", ClubCol)));

            Save(outDir, "chat_clone_shout.png", CloneMock());
        }

        private static void RenderShoutShots(string outDir)
        {
            SavePanel(outDir, "shout_toast_on", RealShoutToast("훈장 삽니다 [티치엘]"));
            SavePanel(outDir, "shout_autocopy_on", RealShoutToast("주화 삽니다 [김주화]"), Chip("'김주화' 복사됨"));
            SavePanel(outDir, "shout_toast_font_13", RealShoutToast("도와드려요 [벤야]", 13));
            SavePanel(outDir, "shout_toast_font_20", RealShoutToast("도와드려요 [벤야]", 20));
            SavePanel(outDir, "keyword_color_on",
                Line(("세크리드 주화", KeywordCol), (" 팝니다", ShoutCol)),
                Line(("클럽원 모집합니다", ShoutCol)));
        }

        private static void RenderDisplayShots(string outDir)
        {
            Save(outDir, "display_opacity_100.png", OpacityMock(1.0));
            Save(outDir, "display_opacity_50.png", OpacityMock(0.5));
            Save(outDir, "display_unlock_on.png", UnlockMock());
            Save(outDir, "display_menu_h_off.png", MenuBarMock(false));
            Save(outDir, "display_menu_h_on.png", MenuBarMock(true));
            Save(outDir, "display_menu_size.png", MenuBarSizeMock());
            Save(outDir, "display_theme.png", ThemeMock());
            Save(outDir, "display_ontop_off.png", ZOrderMock(false));
            Save(outDir, "display_ontop_on.png", ZOrderMock(true));
            Save(outDir, "display_toast_unified_off.png", ToastPlacementMock(false));
            Save(outDir, "display_toast_unified_on.png", ToastPlacementMock(true));
            SavePanel(outDir, "display_hardware",
                Row(Text("켜짐", Mint, 11, bold: true), Text("그래픽 카드", TextCol)),
                Row(Text("꺼짐", SubText), Text("CPU", TextCol)));
        }

        private static void RenderTrackerShots(string outDir)
        {
            SavePanel(outDir, "exp_tracker_on", RealExpTracker());
            SavePanel(outDir, "exp_cum_on", RealExpAlert("150억 달성"));
            SavePanel(outDir, "exp_current_total",
                Row(Text("누적(억)", TextCol), Box(Text("852", TextCol), PanelBg, BorderCol, new Thickness(8, 1, 8, 2)), MockButton("적용", primary: true)));
            SavePanel(outDir, "exp_loweff_on", Line(("경험치가 1,200,000 올랐습니다.", SystemCol)), Chip("♪ 저효율 알림"));
            SavePanel(outDir, "exp_loweff_threshold",
                Row(Text("기준치", TextCol), Text("200만", TextCol, 11, bold: true)),
                Row(Text("120만 획득", TextCol), Text("♪ 알림", Mint, 10, bold: true)));
            SavePanel(outDir, "exp_loweff_font_13", RealExpAlert("150억", 13));
            SavePanel(outDir, "exp_loweff_font_20", RealExpAlert("150억", 20));

            SavePanel(outDir, "item_drop_on", RealItemToast("설계자의 반지", ItemDropGrade.Rare));
            SavePanel(outDir, "item_filter",
                Row(Text("설계자의 반지", TextCol), Text("알림", Mint, 10, bold: true)),
                Row(Text("월광석", SubText), Text("알리지 않음", SubText, 10)));
            SavePanel(outDir, "buff_tracker_on", RealBuffTracker());
            SavePanel(outDir, "boss_alert_spawn", RealBossToast("아칸", "5초 전"));
        }

        private static void RenderDungeonShots(string outDir)
        {
            SavePanel(outDir, "dungeon_wave_on", Line(("몬스터가 남아있으면 다음 웨이브로 …", SystemCol)), Chip("♪ 웨이브 종료"));
            SavePanel(outDir, "dungeon_reflect_on", RealSpecialAlert(Views.DungeonAlertSource.AbyssReflection, "반사", "반사 패턴"));
            SavePanel(outDir, "dungeon_etos", RealEtosDirection());
            SavePanel(outDir, "dungeon_pad_order", RealPadOrder());
            SavePanel(outDir, "dungeon_goetia_on", Line(("불경한 것들, 한 줌의 재로 …", NormalCol)), Chip("♪ 전방 조심해"));
            SavePanel(outDir, "dungeon_architect_on",
                Line(("그대들의 영혼까지 …", NormalCol)), Chip("♪ 전방 조심해"), Gap(),
                Line(("공간의 저편에 …", NormalCol)), Chip("♪ 바닥 조심해"));
            SavePanel(outDir, "dungeon_number_guess", RealSpecialAlert(Views.DungeonAlertSource.NumberGuess, "숫자 맞추기 (51 ~ 74)", "추천 62"));
            SavePanel(outDir, "dungeon_timer", RealContentTimer());
            SavePanel(outDir, "dungeon_abandon_count_on", RealDungeonAlert("필멸의 땅 3/10"));
            SavePanel(outDir, "dungeon_craving_count_on", RealDungeonAlert("갈망하는 즐거움 2/20"));
            SavePanel(outDir, "dungeon_abandon_gold_on", TopOf(RealAbandonSummary(), StatsTopHeight));
            SavePanel(outDir, "dungeon_treasury_gold_on", TopOf(RealTreasurySummary(), StatsTopHeight));
        }

        private static void RenderSystemShots(string outDir)
        {
            SavePanel(outDir, "page_hotkeys",
                Row(Text("채팅창", TextCol), KeyCap("Ctrl"), KeyCap("F2")),
                Row(Text("잠금 해제", TextCol), KeyCap("Alt"), KeyCap("L")));
            SavePanel(outDir, "page_profiles",
                Row(Text("사냥용", TextCol), MockButton("불러오기")),
                Row(Text("던전용", TextCol), MockButton("불러오기")));
            SavePanel(outDir, "system_log_folder",
                FileRow("TalesWeaver", folder: true),
                FileRow("ChatLog", folder: true, depth: 1));
            SavePanel(outDir, "calendar_aggregation",
                Row(Text("11/30(월) ~ 12/6", TextCol), Text("11월 합계", SubText, 10)),
                Row(Text("12/7(월) ~ 12/13", TextCol), Text("12월 합계", Mint, 10, bold: true)));
            SavePanel(outDir, "system_debug_log",
                FileRow("Config", folder: true),
                FileRow("Debug.log", folder: false, depth: 1));
            SavePanel(outDir, "system_manual_update",
                Row(Text("최신 버전", TextCol), Text("5.1.13", Mint, 11, bold: true), MockButton("설치", primary: true)));
            SavePanel(outDir, "system_log_reload",
                Row(Text("채팅창", TextCol), Text("다시 채움", Mint, 10)),
                Row(Text("달력 · 통계", TextCol), Text("다시 채움", Mint, 10)));
            SavePanel(outDir, "system_reset",
                Row(Text("모든 설정", TextCol), Text("기본값", KeywordCol, 10, bold: true)));
        }

        private static UIElement Gap() => new Border { Height = 5 };
    }
}
