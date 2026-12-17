using System;
using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace TWChatOverlay.Models
{
    // ============================================================================
    // settings.json v2의 실제 저장 구조.
    // 상태는 여기(섹션)에 저장되고, ChatSettings의 기존 평면 프로퍼티는
    // 호환용 위임(facade)으로 남아 호출부와 바인딩을 그대로 유지한다.
    // 값 검증(클램프)은 facade에서 수행하므로 섹션은 순수 데이터 홀더다.
    // ============================================================================

    /// <summary>창 위치/크기. null인 값은 저장하지 않는다.</summary>
    public class WindowRect
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Left { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Top { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Width { get; set; }
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Height { get; set; }
        /// <summary>오른쪽 가장자리 고정용(경험치 추적창).</summary>
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? Right { get; set; }
    }

    // ----------------------------- Chat -----------------------------

    public class ChatFilterSettings
    {
        public bool ShowNormal { get; set; } = true;
        public bool ShowTeam { get; set; } = true;
        public bool ShowClub { get; set; } = false;
        public bool ShowShout { get; set; } = true;
        public bool ShowSystem { get; set; } = false;
        public bool ShowClubBoss { get; set; } = true;
        /// <summary>보스·몬스터 대사("보스 이름 : 대사")를 채팅에 보인다. 끄면 숨긴다 (등장 안내 같은 화자 없는 안내문은 별개).</summary>
        public bool ShowBossDialogue { get; set; } = false;
        /// <summary>각 줄 앞에 [일반]/[팀]/[클럽]/[시스템] 종류 말머리를 붙인다.</summary>
        public bool ShowCategoryPrefix { get; set; } = false;
        public string NormalColor { get; set; } = "#FFFFFF";
        public string TeamColor { get; set; } = "#00BFFF";
        public string ClubColor { get; set; } = "#00FF00";
        public string SystemColor { get; set; } = "#FFFF00";
        public string ShoutColor { get; set; } = "#FF8000";
        // 외치기 세부 종류(무료 From / 유료 Click / 공지). null이면 위의 ShowShout·ShoutColor를 그대로 물려받는다.
        // 옛 설정 파일을 그대로 써도 기존 외치기 색·표시가 세 종류 모두에 이어지게 하기 위한 것이다.
        public bool? ShowFreeShout { get; set; }
        public bool? ShowPaidShout { get; set; }
        public bool? ShowNoticeShout { get; set; }
        public string? FreeShoutColor { get; set; }
        public string? PaidShoutColor { get; set; }
        public string? NoticeShoutColor { get; set; }
    }

    public class IdDisplaySettings
    {
        public bool ShowEtaLevel { get; set; } = true;
        public bool ShowEtaCharacter { get; set; } = false;
        public bool ShowIdTag { get; set; } = true;
        public bool ShowTimestamp { get; set; } = true;
        // 항목별 색상 동기화: 켜면 줄 색을 따르고, 끄면 아래 개별 색을 쓴다
        public bool SenderIdColorSync { get; set; } = false;
        public bool EtaLevelColorSync { get; set; } = false;
        public bool EtaCharacterColorSync { get; set; } = true;
        public bool TimestampColorSync { get; set; } = false;
        public bool IdTagColorSync { get; set; } = false;
        public string SenderIdColor { get; set; } = "#FFFFFF";
        // 에타 레벨 구간별 색상: 켜면 동기화/개별 색 대신 레벨 구간에 따라 칠한다 (레벨 0은 에타 정보 없음 → 표기 자체를 생략)
        public string EtaLevelRange1Color { get; set; } = "#C8CDD2"; // 1~20
        public string EtaLevelRange2Color { get; set; } = "#7EE081"; // 21~40
        public string EtaLevelRange3Color { get; set; } = "#5AC8E8"; // 41~60
        public string EtaLevelRange4Color { get; set; } = "#C08BFF"; // 61~80
        public string EtaLevelRange5Color { get; set; } = "#FFD84A"; // 81~90
        public string EtaLevelRange6Color { get; set; } = "#FF6B6B"; // 91~100
        public string EtaCharacterColor { get; set; } = "#5AC8E8";
        public string TimestampColor { get; set; } = "#FFFF00";
        public string IdTagColor { get; set; } = "#80FFFF";
        // 클럽 보스 공지 줄 색: 동기화를 끄면 클럽 색 대신 이 색을 쓴다
        public bool ClubBossColorSync { get; set; } = true;
        public string ClubBossColor { get; set; } = "#00FF00";
    }

    public class ChatFontSettings
    {
        public string Family { get; set; } = "쿠키런";
        public double Size { get; set; } = 17.0;
        public double LineMargin { get; set; } = 899.2;
        public double LineMarginLeft { get; set; } = 836.8;
    }

    public class ChatCloneSettings
    {
        public bool IsOpen { get; set; } = false;
        public bool FollowMainFont { get; set; } = true;
        public string FontFamily { get; set; } = "사용자 설정";
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public double? FontSize { get; set; }
        public string TabTag { get; set; } = "General";
    }

    public class ChatSection
    {
        public ChatFilterSettings Filters { get; set; } = new();
        public IdDisplaySettings IdDisplay { get; set; } = new();
        public ChatFontSettings Font { get; set; } = new();
        public string MainTabTag { get; set; } = "Basic";
        public ChatCloneSettings Clone1 { get; set; } = new() { IsOpen = true, TabTag = "Club" };
        public ChatCloneSettings Clone2 { get; set; } = new();
    }

    // ----------------------------- Shout -----------------------------

    public class ShoutSection
    {
        public bool ToastPopup { get; set; } = true;
        public bool AutoCopyNickname { get; set; } = false;
        public int ToastDurationSeconds { get; set; } = 5;
        public double ToastFontSize { get; set; } = 20.0;
        public double ReplayFontSize { get; set; } = 14.0;
    }

    // ----------------------------- Alerts -----------------------------

    public class KeywordAlertSettings
    {
        public bool Enabled { get; set; } = false;
        public bool UseColor { get; set; } = true;
        public bool UseSound { get; set; } = true;
        public double Volume { get; set; } = 1.0;
        public string Keywords { get; set; } = string.Empty;
    }

    public class ExperienceAlertSettings
    {
        public bool ShowTracker { get; set; } = true;
        public bool LowEfficiencyAlarm { get; set; } = false;
        public long Threshold { get; set; } = 52000000;
        public double Volume { get; set; } = 1.0;
        public double AlertFontSize { get; set; } = 18.0;
        public bool LimitAlertEnabled { get; set; } = true;
        public bool ShowLimitAlertWindow { get; set; } = false;
        public long LimitTotalExp { get; set; } = 0;
        public bool LimitStateInitialized { get; set; } = false;
        public string LimitLastRefreshWeekKey { get; set; } = string.Empty;
        public string LimitWeeklyPromptShownWeekKey { get; set; } = string.Empty;
    }

    public class DungeonAlertSettings
    {
        public bool MagicCircleAlert { get; set; } = true;
        public double MagicCircleVolume { get; set; } = 1.0;
        public bool EtosDirectionAlert { get; set; } = true;
        public bool ShowEtosHelperWindow { get; set; } = false;
        public bool ReflectionPatternAlert { get; set; } = true;
        /// <summary>설계자 레이저 패턴(보스 대사 "그대들의 영혼까지 절단시켜주마!"): "전방 조심해" 음성.</summary>
        public bool ArchitectLaserAlert { get; set; } = true;
        /// <summary>설계자 자리 이동 패턴(보스 대사 "공간의 저편에 너의 죽음이 기다리고 있다!"): "바닥 조심해" 음성.</summary>
        public bool ArchitectFloorAlert { get; set; } = true;
        /// <summary>고이티아(아페티리아 2보스) 대사 "불경한 것들, 한 줌의 재로 만들어주마!": "전방 조심해" 음성.</summary>
        public bool GoetiaFrontAlert { get; set; } = true;
        /// <summary>고대 렐릭의 성소 숫자 맞추기: 힌트 줄로 남은 범위와 다음에 넣을 숫자를 띄운다.</summary>
        public bool NumberGuessHelper { get; set; } = true;
        /// <summary>설계자 패턴 음성 볼륨 (0~1).</summary>
        public double ArchitectVoiceVolume { get; set; } = 1.0;
        /// <summary>감전 패턴: 방전에 걸린 동안 알림 창을 띄운다.</summary>
        public bool DischargeAlert { get; set; } = true;
        /// <summary>사냥 기록 창 글자 크기.</summary>
        public double ExpHuntRecordFontSize { get; set; } = 15.0;
        public double ReflectionPatternVolume { get; set; } = 1.0;
        public bool AbandonRoadCountAlert { get; set; } = true;
        /// <summary>심연의 보물창고: 입장 후 금화 주머니 획득 카운트 표시.</summary>
        public bool TreasuryGoldCountAlert { get; set; } = true;
        /// <summary>심연의 보물창고 주간 상태: 주 키(ISO)와 회차별 금화 주머니 획득 수.</summary>
        public string TreasuryWeekKey { get; set; } = string.Empty;
        public List<int> TreasuryRunCounts { get; set; } = new();
        public bool ShowAbandonRoadSummaryWindow { get; set; } = true;
        public bool CravingPleasureCountAlert { get; set; } = true;
        public bool ShowCountDisplayWindow { get; set; } = false;
        public int CountAlertDurationSeconds { get; set; } = 60;
        public double CountDisplayFontSize { get; set; } = 18.0;
        /// <summary>갈망하는 즐거움 알림 창 지속 시간(초). 어밴던로드와 별도.</summary>
        public int CravingDurationSeconds { get; set; } = 30;
        /// <summary>갈망하는 즐거움 알림 창 폰트 크기. 어밴던로드와 별도.</summary>
        public double CravingFontSize { get; set; } = 18.0;
        /// <summary>보급품 탈환 진입 시 미니 지도 창 표시.</summary>
        public bool ShowRecaptureSupplyMap { get; set; } = false;
        /// <summary>보급품 탈환에서 경보 장치 해제 문구가 뜨면 발판 색 순서 창 표시.</summary>
        public bool ShowRecaptureSupplyPadOrder { get; set; } = true;
        /// <summary>발판 순서 창 지속 시간(초).</summary>
        public int RecaptureSupplyPadOrderDurationSeconds { get; set; } = 10;
        /// <summary>컨텐츠 타이머 창 표시 (아페티리아 입장~클리어 소요 시간).</summary>
        public bool ShowContentTimer { get; set; } = true;
        /// <summary>컨텐츠 타이머 클리어 결과를 남겨 두는 시간(초). 지나면 창이 닫힌다.</summary>
        public int ContentTimerResultSeconds { get; set; } = 30;
        /// <summary>컨텐츠 타이머 창 글자 크기. 창 크기는 이 값에 맞춰 내용대로 잡힌다.</summary>
        public double ContentTimerFontSize { get; set; } = 16.0;
        /// <summary>던전 타이머 기록 창을 마지막에 작은 모드로 봤는지 (메뉴 버튼으로 열 때 그 모드로 연다)</summary>
        public bool ContentTimerCompact { get; set; }
        public Dictionary<string, DungeonItemConfig> ItemConfigs { get; set; } = new();
    }

    public class ItemDropAlertSettings
    {
        public bool Enabled { get; set; } = true;
        public double Volume { get; set; } = 0.1;
        public double ToastFontSize { get; set; } = 18.0;
        public bool ShowHelperWindow { get; set; } = false;
        public bool UseCustomFilter { get; set; } = false;
        public string CustomFilterJson { get; set; } = string.Empty;
    }

    public class BuffTrackerAlertSettings
    {
        public bool Enabled { get; set; } = true;
        public bool EndSound { get; set; } = true;
        public double EndSoundVolume { get; set; } = 1.0;
    }

    public class BossAlertSettings
    {
        public double Volume { get; set; } = 1.0;
        public double ToastFontSize { get; set; } = 18.0;
        /// <summary>혼란한 대지: 등장 후 입장 가능 시간(4분)을 팝업으로 카운트다운.</summary>
        public bool ConfusedLandEntryCountdown { get; set; } = true;
        /// <summary>파멸의 기원: 등장 후 문 닫힘까지(6분)를 팝업으로 카운트다운.</summary>
        public bool OriginOfDoomEntryCountdown { get; set; } = true;
        public Dictionary<string, BossAlertConfig> Configs { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    public class AlertsSection
    {
        public KeywordAlertSettings Keyword { get; set; } = new();
        public ExperienceAlertSettings Experience { get; set; } = new();
        public DungeonAlertSettings Dungeon { get; set; } = new();
        public ItemDropAlertSettings ItemDrop { get; set; } = new();
        public BuffTrackerAlertSettings Buff { get; set; } = new();
        public BossAlertSettings Boss { get; set; } = new();
    }

    // ----------------------------- Windows -----------------------------

    public class WindowsSection
    {
        public WindowRect Main { get; set; } = new() { Width = 547.2, Height = 180.0 };
        public WindowRect Menu { get; set; } = new() { Left = 416.8, Top = 8.0 };
        public WindowRect SubMenu { get; set; } = new() { Left = 188.8, Top = 261.6 };
        public WindowRect DailyWeekly { get; set; } = new() { Left = 2337.6, Top = 0.8, Width = 326.4, Height = 1040.8 };
        public WindowRect SubAddon { get; set; } = new() { Left = 1458.4, Top = 472.0 };
        public WindowRect ItemDropHelper { get; set; } = new() { Left = 1156.8, Top = 57.6 };
        public WindowRect BuffTracker { get; set; } = new() { Left = 864.0, Top = 784.8 };
        public WindowRect ItemCalendar { get; set; } = new() { Left = 671.2, Top = 53.6 };
        /// <summary>'주간 통계' 창의 첫 자리로만 쓴다 (<see cref="WeeklyItemSummary"/>가 비었을 때).</summary>
        public WindowRect AbandonRoadSummary { get; set; } = new() { Left = 1941.6, Top = 776.8 };
        /// <summary>쓰지 않는다. 설정 파일에 남은 값을 지우지 않으려고 키만 둔다.</summary>
        public WindowRect TreasurySummary { get; set; } = new();
        public WindowRect ShoutToast { get; set; } = new();
        public WindowRect MessengerToast { get; set; } = new();
        public WindowRect RecaptureSupply { get; set; } = new();
        /// <summary>보급품 탈환 발판 순서 창 위치 (미설정 시 화면 가운데).</summary>
        public WindowRect RecaptureSupplyPadOrder { get; set; } = new();
        /// <summary>컨텐츠 타이머 창 위치/크기 (미설정 시 화면 가운데).</summary>
        public WindowRect ContentTimer { get; set; } = new();
        public WindowRect ExperienceLimitAlert { get; set; } = new();
        public WindowRect BossAlertToast { get; set; } = new();
        /// <summary>
        /// 던전 알림 창 위치. 감전·반사·오를리·베스티지가 한 창을 함께 쓰므로 자리도 하나다.
        /// 저장 키는 예전 이름(PatternAlert) 그대로 둬서 이미 잡아 둔 자리를 잃지 않는다.
        /// </summary>
        public WindowRect PatternAlert { get; set; } = new();
        /// <summary>통합 알림 스택(외치기·던전·경험치·아이템·보스) 기준 위치.</summary>
        public WindowRect ToastStack { get; set; } = new();
        /// <summary>알림 표시 위치 통합 여부. false면 알림 종류별로 각자의 저장 위치에 표시한다.</summary>
        public bool UnifiedToastStack { get; set; } = true;
        public WindowRect DungeonCountDisplay { get; set; } = new();
        public WindowRect ExpTracker { get; set; } = new();
        public WindowRect Clone1 { get; set; } = new();
        public WindowRect Clone2 { get; set; } = new();
        public WindowRect ShoutReplay { get; set; } = new();
        public WindowRect Memo { get; set; } = new();
        /// <summary>던전 타이머 기록 추이 창 위치 (미설정 시 화면 가운데).</summary>
        public WindowRect DungeonTimerDetail { get; set; } = new();
        /// <summary>'주간 통계' 창 위치 (미설정 시 <see cref="AbandonRoadSummary"/>).</summary>
        public WindowRect WeeklyItemSummary { get; set; } = new();
        /// <summary>사냥 기록 창 위치 (미설정 시 화면 가운데).</summary>
        public WindowRect ExpHuntRecord { get; set; } = new();
        /// <summary>잠금 해제 인스펙터에서 지정한 창별 투명도(10~100%). 키 = 창 타입명.</summary>
        public Dictionary<string, double> OpacityPercents { get; set; } = new();
    }

    // ----------------------------- Ui -----------------------------

    public class MenuBarSettings
    {
        public bool Pinned { get; set; } = false;
        public bool Horizontal { get; set; } = false;
        /// <summary>크기: Small · Normal · Large (<see cref="MenuBarMetrics"/>).</summary>
        public string Size { get; set; } = MenuBarMetrics.Normal;
    }

    public class DailyWeeklyUiSettings
    {
        public bool Show { get; set; } = true;
        public bool AutoCollapseEnabled { get; set; } = false;
        public int AutoCollapseSeconds { get; set; } = 3;
        public double FontSize { get; set; } = 14.0;
        public bool UseImageCards { get; set; } = false;
        /// <summary>구역을 펴 두었는지. 키 = 구역 이름, 없으면 그 구역의 기본값.</summary>
        public Dictionary<string, bool> SectionExpanded { get; set; } = new();
    }

    public class CalendarUiSettings
    {
        public bool UseIcons { get; set; } = false;
        public double FontSize { get; set; } = 11.0;
    }

    public class MemoUiSettings
    {
        public string Text { get; set; } = string.Empty;
        /// <summary>
        /// 서식 있는 메모 — 편집 창(RichTextBox) 내용을 WPF 서식 글(DataFormats.Xaml)로 저장한 것.
        /// 비어 있으면 예전 판처럼 <see cref="Text"/> 를 아래 FontSize · Bold · Italic · ColorKey 서식으로 읽는다 (그 글의 [색]…[/] 표기는 실제 색으로 바뀐다).
        /// <see cref="Text"/> 에는 같은 내용의 글만 계속 남긴다.
        /// </summary>
        public string RichText { get; set; } = string.Empty;
        public bool TextOnlyMode { get; set; } = true;
        public double FontSize { get; set; } = 20.0;
        public bool Bold { get; set; } = false;
        public bool Italic { get; set; } = false;
        public string ColorKey { get; set; } = "White";
        /// <summary>글만 보기 배경 불투명도(%). 0~100.</summary>
        public double BackgroundOpacity { get; set; } = 0.0;
        /// <summary>앱을 끌 때 메모가 열려 있었는지 — 다음 실행 때 저장된 모드로 다시 띄운다.</summary>
        public bool IsOpen { get; set; } = false;
    }

    public class UiSection
    {
        /// <summary>메인·서브 채팅창과 자동으로 뜨는 창의 통합 배경 불투명도(%). 20~100.</summary>
        public double OverlayOpacityPercent { get; set; } = 100.0;
        /// <summary>오버레이 항상 위. 끄면 처음 실행 때만 위에 두고, 이후에는 일반 창처럼 다른 앱 뒤로 내려간다.</summary>
        public bool OverlaysAlwaysOnTop { get; set; } = false;
        /// <summary>창을 그래픽 카드(GPU)로 그릴지. 끄면 CPU로만 그린다 (소프트웨어 렌더).</summary>
        public bool HardwareRendering { get; set; } = true;
        /// <summary>
        /// 항상 위를 다시 올릴 대상 프로세스 이름(쉼표 구분, .exe 없이). 이 프로그램이 전경이 될 때만 오버레이를 최상단으로 재승격한다.
        /// 캡처 도구 같은 다른 앱이 전경이 될 때는 손대지 않아 그 위로 올라가지 않는다. 게임 클라이언트는 InphaseNXD로 뜬다.
        /// 설정 화면에는 내지 않는다. 게임 실행 파일 이름이 바뀌었을 때 settings.json에서만 고치는 값이다.
        /// </summary>
        public string TopmostGuardProcessNames { get; set; } = "InphaseNXD, Talesweaver";
        /// <summary>따로 여는 창(달력·컨텐츠·어밴던)의 배경 불투명도(%). 키는 OverlayOpacityService의 그룹 키.</summary>
        public Dictionary<string, double> OverlayOpacityByGroup { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public bool WindowSnapEnabled { get; set; } = false;
        public MenuBarSettings MenuBar { get; set; } = new();
        /// <summary>배경색 테마: Navy · Charcoal · Black · Brown (<see cref="Services.ThemeService"/>).</summary>
        public string Theme { get; set; } = Services.ThemeService.Navy;
        public DailyWeeklyUiSettings DailyWeekly { get; set; } = new();
        public CalendarUiSettings Calendar { get; set; } = new();
        public MemoUiSettings Memo { get; set; } = new();
        public double MessengerEtaFontSize { get; set; } = 18.0;
        /// <summary>설정 창 배율(%). 100~200. 설정 창(글자·칸)만 키우고 오버레이에는 영향이 없다. 모니터 배율이 100%인 큰 화면용.</summary>
        public double SettingsWindowScalePercent { get; set; } = 100.0;
        /// <summary>
        /// 메인 채팅창(메뉴 바 '대화창 열기/닫기' · 단축키)이 열려 있는지. 닫은 채로 끄면 다음 실행도 닫힌 채로 뜬다. 기본은 열림.
        /// </summary>
        public bool ChatWindowOpen { get; set; } = true;
    }

    // ----------------------------- Hotkeys / System / Presets -----------------------------

    public class HotkeysSection
    {
        public string Exit { get; set; } = string.Empty;
        public string ToggleOverlay { get; set; } = string.Empty;
        public string ToggleDailyWeekly { get; set; } = string.Empty;
        public string ToggleSettings { get; set; } = string.Empty;
        public string ToggleTrayAll { get; set; } = string.Empty;
        public string ToggleUnlock { get; set; } = string.Empty;
        public string ToggleTimer { get; set; } = string.Empty;
        public string ToggleHuntRecord { get; set; } = string.Empty;
        public string ToggleWeeklyStats { get; set; } = string.Empty;
        public string ToggleItemCalendar { get; set; } = string.Empty;
        public string ToggleShoutLog { get; set; } = string.Empty;
        public string ToggleMemo { get; set; } = string.Empty;
        public string OpenWebDb { get; set; } = string.Empty;
    }

    public class SystemSection
    {
        public string ChatLogFolderPath { get; set; } = @"C:\Nexon\TalesWeaver\ChatLog";
        public bool WizardCompleted { get; set; } = true;
        public bool StartupLogReadCanceled { get; set; } = false;
        public bool StartupTodayOnlyBootstrapCompleted { get; set; } = true;
    }

}
