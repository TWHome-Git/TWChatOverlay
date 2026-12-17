using System.Collections.Generic;

namespace TWChatOverlay.Services
{
    /// <summary>
    /// 설정 화면 도움말 칸(SettingsHelpPane)과 도움말 창(HelpWindow)의 내용 저장소.
    /// 항목을 채우려면 아래 Topics 딕셔너리에 키별로 (제목, 본문, 이미지)를 적으면 된다.
    /// 본문은 한눈에 읽히게 1~2문장으로 쓴다(줄 바꿈은 "\n"). 켰을 때 모습으로 충분하면 그림은 한 장만 넣는다. 이미지는 Data/images/Help/ 아래 파일명 (없으면 null).
    /// 이미지는 `TWChatOverlay.exe --render-help-shots 폴더` 로 다시 생성할 수 있다.
    /// </summary>
    public static class HelpTopics
    {
        private const string PlaceholderBody = "설명이 준비 중입니다.";

        public static (string Title, string Body, string[]? Frames) Get(string key)
        {
            if (!string.IsNullOrWhiteSpace(key) && Topics.TryGetValue(key, out var topic))
                return topic;

            return ("도움말", PlaceholderBody, null);
        }

        private static readonly Dictionary<string, (string Title, string Body, string[]? Frames)> Topics = new()
        {
            // ===== 화면별 기본 도움말: 설정 화면을 열었을 때 먼저 보인다 =====
            ["page.chat"] = ("채팅",
                "채팅창에 보일 줄과 색, 글꼴을 정합니다.\n" +
                "항목에 마우스를 올리면 예시가 나옵니다.",
                new[] { "chat_filter.png" }),
            ["page.shout"] = ("외치기",
                "새 외치기를 화면에 알림으로 띄웁니다.",
                new[] { "shout_toast_on.png" }),
            ["page.display"] = ("화면",
                "창 크기와 투명도, 자리를 정합니다.",
                new[] { "display_unlock_on.png" }),
            ["page.hotkeys"] = ("단축키",
                "칸을 누르고 쓸 키를 누르면 저장됩니다.\n" +
                "게임에서 쓰지 않는 키를 고르세요.",
                new[] { "page_hotkeys.png" }),
            ["page.profiles"] = ("프로필",
                "지금 설정을 저장해 두고 통째로 불러옵니다.\n" +
                "채팅 로그 폴더는 바뀌지 않습니다.",
                new[] { "page_profiles.png" }),
            ["page.system"] = ("시스템",
                "로그 폴더, 업데이트, 초기화를 다룹니다.",
                new[] { "system_log_folder.png" }),
            ["page.keyword"] = ("키워드 알림",
                "적어 둔 낱말이 채팅에 나오면 색과 소리로 알려 줍니다.",
                new[] { "keyword_color_on.png" }),
            ["page.exp"] = ("경험치 추적",
                "얻은 경험치와 1시간 예상치를 작은 창으로 보여 줍니다.",
                new[] { "exp_tracker_on.png" }),
            ["page.dungeon"] = ("던전 도우미",
                "던전별 알림과 음성, 타이머를 고릅니다.\n" +
                "카드를 누르면 알림 자리가 화면에 미리 보입니다.",
                new[] { "dungeon_reflect_on.png" }),
            ["page.item"] = ("아이템 알림",
                "고른 아이템을 얻으면 화면에 알립니다.",
                new[] { "item_drop_on.png" }),

            // ===== 채팅 =====
            ["chat.filter"] = ("기본 채팅 필터",
                "기본 탭에 보일 채팅을 고릅니다.\n" +
                "색 버튼으로 글자 색을 바꿉니다.",
                new[] { "chat_filter.png" }),
            ["chat.id.sender"] = ("아이디 색상",
                "동기화를 켜면 줄 색을 따르고, 끄면 고른 색이 됩니다.",
                new[] { "chat_id_sender_sync_on.png", "chat_id_sender_sync_off.png" }),
            ["chat.id.eta_level"] = ("에타 레벨 표시",
                "아이디 뒤에 [레벨]을 붙입니다.\n" +
                "TW DB 랭킹에 없는 아이디는 표시하지 않습니다.",
                new[] { "chat_id_eta_level_on.png" }),
            ["chat.id.eta_range"] = ("레벨별 색상",
                "에타 레벨의 동기화를 끄면 구간별 색이 적용됩니다.\n" +
                "칸을 누르면 색을 바꿉니다.",
                new[] { "chat_id_eta_range_on.png" }),
            ["chat.id.character"] = ("캐릭터 표시",
                "아이디 뒤에 [캐릭터]를 붙입니다.",
                new[] { "chat_id_character_on.png" }),
            ["chat.id.id_tag"] = ("아이디 태그",
                "아이디 뒤에 내가 적은 [태그]를 붙입니다.\n" +
                "[편집]을 눌러 \"아이디=태그\"로 한 줄씩 적으세요.",
                new[] { "chat_id_tag_on.png" }),
            ["chat.id.club_boss"] = ("클럽 보스 메시지",
                "클럽 보스 생성 · 참가 · 퇴장 공지를 표시합니다.",
                new[] { "chat_id_club_boss_on.png" }),
            ["chat.id.timestamp"] = ("타임 스탬프",
                "줄 앞에 시각을 붙입니다.",
                new[] { "chat_id_timestamp_on.png" }),
            ["chat.font"] = ("폰트",
                "모든 채팅창의 글꼴과 크기를 바꿉니다.\n" +
                "'사용자 설정'은 Font 폴더의 UserDefine.ttf를 씁니다.",
                new[] { "chat_font_13.png", "chat_font_17.png" }),
            ["chat.clone1"] = ("서브 채팅창 1",
                "따로 띄우는 채팅창입니다. 보일 채팅을 탭으로 고릅니다.",
                new[] { "chat_clone_shout.png" }),
            ["chat.clone2"] = ("서브 채팅창 2",
                "따로 띄우는 채팅창입니다. 보일 채팅을 탭으로 고릅니다.",
                new[] { "chat_clone_shout.png" }),
            ["chat.filter.category_prefix"] = ("말머리",
                "줄 앞에 [일반] · [팀] 같은 종류를 붙입니다.",
                new[] { "chat_category_prefix_on.png" }),

            // ===== 외치기 =====
            ["shout.toast"] = ("외치기 팝업",
                "외치기가 올라오면 화면에 알림을 띄웁니다.\n" +
                "지난 것은 메뉴의 외치기 로그에 있습니다.",
                new[] { "shout_toast_on.png" }),
            ["shout.autocopy"] = ("닉네임 자동복사",
                "외친 사람의 이름을 복사합니다. Ctrl+V로 붙여 넣으세요.",
                new[] { "shout_autocopy_on.png" }),
            ["shout.toast_font"] = ("토스트 글자 크기",
                "외치기 알림의 글자 크기입니다 (10~40).",
                new[] { "shout_toast_font_13.png", "shout_toast_font_20.png" }),

            // ===== 화면 =====
            ["display.opacity"] = ("투명도",
                "창 배경만 투명해지고 글자는 그대로입니다.",
                new[] { "display_opacity_100.png", "display_opacity_50.png" }),
            ["display.unlock"] = ("잠금 해제 모드",
                "창을 끌어 옮기고 크기를 바꿉니다.\n" +
                "좌표를 직접 적을 수도 있습니다.",
                new[] { "display_unlock_on.png" }),
            ["calendar.aggregation"] = ("달력 집계 방식",
                "시드 · 엘소 · 어밴던로드 합계는 그 주 월요일이 속한 달에 더합니다.\n" +
                "날짜 칸의 아이템은 실제 날짜 기준입니다.",
                new[] { "calendar_aggregation.png" }),
            ["display.toast_unified"] = ("알림 표시 위치 통합",
                "켜면 알림이 한자리에 쌓이고, 끄면 종류마다 따로 뜹니다.\n" +
                "자리는 잠금 해제 모드에서 옮깁니다.",
                new[] { "display_toast_unified_off.png", "display_toast_unified_on.png" }),
            ["display.menu_horizontal"] = ("메뉴 바 가로형",
                "메뉴 바를 가로로 놓습니다.",
                new[] { "display_menu_h_off.png", "display_menu_h_on.png" }),
            ["display.theme"] = ("배경색",
                "모든 창의 배경색을 바꿉니다.\n" +
                "'게임 창'은 게임의 창을 닮은 밝은 색입니다. 채팅과 알림은 글이 잘 보이게 어둡게 둡니다.",
                new[] { "display_theme.png" }),
            ["display.menu_size"] = ("메뉴 바 크기",
                "메뉴 바의 아이콘과 글자를 함께 키웁니다.\n" +
                "고르면 바로 바뀝니다.",
                new[] { "display_menu_size.png" }),
            ["display.always_on_top"] = ("항상 위",
                "게임이 앞으로 와도 창이 가려지지 않습니다.\n" +
                "메뉴 바는 늘 맨 위입니다.",
                new[] { "display_ontop_off.png", "display_ontop_on.png" }),
            ["display.hardware_render"] = ("하드웨어 렌더링",
                "켜면 그래픽 카드, 끄면 CPU로 창을 그립니다.\n" +
                "화면이 깨지면 꺼 보세요.",
                new[] { "display_hardware.png" }),

            // ===== 키워드 알림 =====
            ["keyword.color"] = ("색상 강조",
                "키워드가 든 줄을 색으로 강조합니다.\n" +
                "@단어1 @단어2 처럼 적습니다.",
                new[] { "keyword_color_on.png" }),

            // ===== 경험치 추적 =====
            ["exp.tracker"] = ("경험치 추적",
                "최근에 얻은 경험치를 크게, 누적 · 1시간 예상과 처치 수를 옆에 보여 줍니다.",
                new[] { "exp_tracker_on.png" }),
            ["exp.cumulative_alert"] = ("경험치 누적 알림",
                "누적 경험치를 알림 창으로 보여 줍니다.\n" +
                "경험의 정수 자동 전환을 쓰면 알림이 뜨지 않습니다.",
                new[] { "exp_cum_on.png" }),
            ["exp.current_total"] = ("현재 누적 경험치(억)",
                "게임의 누적 경험치를 적고 [적용]을 누르면 이어서 셉니다.",
                new[] { "exp_current_total.png" }),
            ["exp.loweff"] = ("저효율 알림",
                "얻은 경험치가 기준치보다 적으면 소리로 알립니다.",
                new[] { "exp_loweff_on.png" }),
            ["exp.loweff_threshold"] = ("기준치(만 EXP 미만)",
                "이 값보다 적게 얻으면 저효율로 봅니다.",
                new[] { "exp_loweff_threshold.png" }),
            ["exp.loweff_font"] = ("누적 알림 폰트 크기",
                "누적 알림 창의 글자 크기입니다.",
                new[] { "exp_loweff_font_13.png", "exp_loweff_font_20.png" }),

            // ===== 던전 도우미 =====
            ["dungeon.wave_end"] = ("웨이브 종료 알림",
                "룬 경험치 · 테시스 코어에서 웨이브가 끝나면 소리로 알립니다.",
                new[] { "dungeon_wave_on.png" }),
            ["dungeon.abyss_reflect"] = ("반사 패턴 알림",
                "어비스 제2사도의 반사 패턴을 소리로 알립니다.",
                new[] { "dungeon_reflect_on.png" }),
            ["dungeon.treasury_gold"] = ("보물창고 금화 카운트",
                "이번 주 회차별 금화 주머니 수와 합계를 보여 줍니다.\n" +
                "메뉴의 '주간 통계'에서 다시 봅니다.",
                new[] { "dungeon_treasury_gold_on.png" }),
            ["dungeon.etos_direction"] = ("에토스 방향 알림",
                "이클립스에서 에토스가 나타날 방향을 보여 줍니다.",
                new[] { "dungeon_etos.png" }),
            ["dungeon.recapture_pad_order"] = ("보급품 탈환 발판",
                "밟을 발판 세 개를 순서대로 보여 줍니다.\n" +
                "'유지 시간'이 지나면 닫힙니다.",
                new[] { "dungeon_pad_order.png" }),
            ["dungeon.goetia_voice"] = ("고이티아 패턴 음성",
                "고이티아의 패턴 대사가 나오면 음성으로 알립니다.\n" +
                "볼륨은 '설계자 패턴 음성 볼륨'을 같이 씁니다.",
                new[] { "dungeon_goetia_on.png" }),
            ["dungeon.number_guess"] = ("숫자 맞추기 도우미",
                "힌트를 읽어 남은 범위와 다음에 넣을 숫자를 알려 줍니다.",
                new[] { "dungeon_number_guess.png" }),
            ["dungeon.architect_voice"] = ("설계자 패턴 음성",
                "설계자의 패턴 대사가 나오면 음성으로 알립니다.",
                new[] { "dungeon_architect_on.png" }),
            ["dungeon.content_timer"] = ("던전 타이머",
                "클리어하면 구간별 시간을 지난 기록과 견줘 보여 줍니다.\n" +
                "일부 던전은 예상 값입니다.",
                new[] { "dungeon_timer.png" }),
            ["dungeon.recapture_map"] = ("보급품 탈환 미니 지도",
                "보급품 위치(별)가 그려진 지도를 던전 안에서만 띄웁니다.",
                new[] { "dungeon_recapture_map.png" }),
            ["dungeon.abandon_count"] = ("어밴던로드 입장 횟수",
                "입장할 때 지역별 횟수를 알려 줍니다.",
                new[] { "dungeon_abandon_count_on.png" }),
            ["dungeon.abandon_gold"] = ("어밴던로드 통계",
                "이번 주 합계 금액과 마정석 개수를 보여 줍니다.\n" +
                "메뉴의 '주간 통계'에서 다시 봅니다.",
                new[] { "dungeon_abandon_gold_on.png" }),
            ["dungeon.craving_count"] = ("갈망하는 즐거움 입장 횟수",
                "입장할 때 사용한 횟수를 알려 줍니다.",
                new[] { "dungeon_craving_count_on.png" }),

            // ===== 아이템 알림 =====
            ["item.drop_alert"] = ("아이템 획득 알림",
                "알림 필터에 있는 아이템을 얻으면 알립니다.\n" +
                "어밴던로드의 최상급 마정석도 알립니다.",
                new[] { "item_drop_on.png" }),
            ["item.filter"] = ("알림 필터",
                "'기본'은 자동으로 갱신되는 전체 목록입니다.\n" +
                "'사용자 정의'를 켜면 골라 담은 것만 알립니다.",
                new[] { "item_filter.png" }),

            // ===== 버프 추적 =====
            ["buff.tracker"] = ("버프 추적",
                "버프의 남은 시간을 보여 주고, 곧 끝나면 소리로 알립니다.",
                new[] { "buff_tracker_on.png" }),

            // ===== 필드 보스 =====
            ["boss.alert"] = ("필드 보스 알림",
                "등장 3분 · 1분 · 5초 전에 소리와 함께 알립니다.\n" +
                "보스마다 따로 끌 수 있습니다.",
                new[] { "boss_alert_spawn.png" }),

            // ===== 시스템 =====
            ["system.log_folder"] = ("채팅 로그 폴더",
                "테일즈위버의 ChatLog 폴더입니다.\n" +
                "게임을 다른 곳에 설치했다면 바꿔 주세요.",
                new[] { "system_log_folder.png" }),
            ["system.debug_log"] = ("Debug.log 활성화",
                "문제를 찾기 위한 자세한 기록을 남깁니다.\n" +
                "평소에는 꺼 두세요.",
                new[] { "system_debug_log.png" }),
            ["system.manual_update"] = ("수동 업데이트",
                "최신 버전(시험판 포함)을 받아 설치합니다.\n" +
                "설치하는 동안 프로그램이 꺼졌다 켜집니다.",
                new[] { "system_manual_update.png" }),
            ["system.log_reload"] = ("로그 다시 읽기",
                "원본 채팅 로그로 채팅창과 달력 · 통계를 다시 채웁니다.\n" +
                "원본이 없는 날짜의 기록은 그대로 둡니다.",
                new[] { "system_log_reload.png" }),
            ["system.reset"] = ("설정 초기화",
                "모든 설정을 기본값으로 되돌립니다. 되돌릴 수 없습니다.",
                new[] { "system_reset.png" }),
        };
    }
}
