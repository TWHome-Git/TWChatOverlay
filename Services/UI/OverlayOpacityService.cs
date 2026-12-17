using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using TWChatOverlay.Models;

namespace TWChatOverlay.Services
{
    /// <summary>오버레이 배경 불투명도. 구현은 <see cref="OverlayOpacityService"/>, 등록은 AppServices.</summary>
    public interface IOverlayOpacityService
    {
        /// <summary>그룹 값이 바뀌면 발생한다. 인자는 그룹 키, null이면 전체 변경(설정 초기화 등).</summary>
        event Action<string?>? GroupOpacityChanged;

        /// <summary>앱 전역 값을 적용하고, 이후 열리는 창에 그룹별 값이 자동 적용되도록 등록한다.</summary>
        void Initialize();

        void NotifyAllGroupsChanged();
        double GetGroupOpacity(string groupKey);
        void SetGroupOpacity(string groupKey, double opacityPercent);
        void ApplyToOpenWindows(string? groupKey = null);
        void Apply(double opacityPercent);

        /// <summary>앱 전역과 열린 창 모두에 저장된 값을 다시 적용한다 (배경색 테마가 바뀐 뒤).</summary>
        void ReapplyAll();
    }

    /// <summary>
    /// 오버레이 창 배경 불투명도를 리소스 브러시의 알파값으로 적용합니다.
    ///
    /// - 메뉴에서 따로 여는 창(달력·컨텐츠·어밴던)은 그룹별 값을 따로 저장하고,
    ///   Window.Resources에 브러시를 덮어써 앱 전역 리소스를 가리는 방식으로 개별 적용합니다.
    /// - 메인/서브 채팅창과 자동으로 뜨는 창(트래커·토스트 등)은 통합 값 하나로 관리하며,
    ///   앱 전역 리소스에 적용합니다.
    ///
    /// 텍스트/아이콘/테두리는 영향을 받지 않아 가독성이 유지됩니다.
    /// 그룹 정의 같은 상수 데이터는 정적으로 두고, 설정 연결·이벤트는 인스턴스 상태다.
    /// </summary>
    public sealed class OverlayOpacityService : IOverlayOpacityService
    {
        /// <summary>메인·서브 채팅창과 자동으로 뜨는 창을 함께 관리하는 통합 값.</summary>
        public const string GroupShared = "Shared";
        public const string GroupContent = "Content";
        public const string GroupCalendar = "Calendar";
        public const string GroupAbaddon = "Abaddon";

        /// <summary>그룹 정의: 키, 해당 창 타입 이름 목록.</summary>
        private sealed class GroupDefinition
        {
            public string Key = string.Empty;
            public string[] WindowTypes = Array.Empty<string>();
        }

        /// <summary>창에서 직접 조절하는 그룹. 여기 없는 창은 모두 통합 값(GroupShared)을 따른다.</summary>
        private static readonly GroupDefinition[] Groups =
        {
            new GroupDefinition
            {
                Key = GroupContent,
                WindowTypes = new[] { "DailyWeeklyContentWindow" },
            },
            new GroupDefinition
            {
                Key = GroupCalendar,
                WindowTypes = new[] { "ItemCalendarWindow" },
            },
            new GroupDefinition
            {
                Key = GroupAbaddon,
                WindowTypes = new[] { "WeeklyStatsWindow" },
            },
        };

        /// <summary>
        /// 배경 면적을 채우는 리소스 브러시 키 목록. RGB는 현재 리소스 값을 그대로 유지하고
        /// 알파만 슬라이더 값(%)에 그대로 매핑한다. 100%면 알파 255 = 뒤가 전혀 비치지 않는다.
        /// </summary>
        private static readonly string[] Targets =
        {
            "OverlayWindowBackgroundBrush",
            "ChatBackgroundBrush",
            "DarkInsetBrush",
            "OverlayPanelBackgroundBrush",
            "OverlayShellBackgroundBrush",
            "OverlaySurfaceBackgroundBrush",
            "OverlaySurfaceAltBackgroundBrush",
            "OverlayCardBackgroundBrush",
            "OverlayTileBackgroundBrush",
            "OverlayTileBestBackgroundBrush",
            "OverlayHeaderBackgroundBrush",
            "OverlayDragBarBackgroundBrush",
        };

        private readonly ChatSettings _settings;
        private bool _classHandlerRegistered;

        public OverlayOpacityService(ChatSettings settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        }

        public event Action<string?>? GroupOpacityChanged;

        /// <summary>설정 초기화처럼 여러 그룹이 한꺼번에 바뀐 뒤 창의 슬라이더를 갱신시킨다.</summary>
        public void NotifyAllGroupsChanged() => GroupOpacityChanged?.Invoke(null);

        public void ReapplyAll()
        {
            Apply(_settings.OverlayOpacityPercent);
            ApplyToOpenWindows();
        }

        public void Initialize()
        {
            // 앱 전역 리소스는 통합 값을 따른다. (메인·서브 채팅창 + 자동으로 뜨는 창)
            Apply(_settings.OverlayOpacityPercent);

            if (!_classHandlerRegistered)
            {
                EventManager.RegisterClassHandler(
                    typeof(Window),
                    FrameworkElement.LoadedEvent,
                    new RoutedEventHandler(OnWindowLoaded));
                _classHandlerRegistered = true;
            }

            ApplyToOpenWindows();
        }

        /// <summary>그룹에 저장된 불투명도(%). 저장값이 없으면 통합 값을 따른다.</summary>
        public double GetGroupOpacity(string groupKey)
        {
            if (string.IsNullOrEmpty(groupKey) || groupKey == GroupShared)
                return _settings.OverlayOpacityPercent;
            return _settings.GetOverlayOpacity(groupKey);
        }

        /// <summary>그룹 불투명도를 저장하고 해당 그룹의 열린 창에 즉시 반영한다.</summary>
        public void SetGroupOpacity(string groupKey, double opacityPercent)
        {
            if (string.IsNullOrEmpty(groupKey)) return;

            if (groupKey == GroupShared)
            {
                if (Math.Abs(_settings.OverlayOpacityPercent - opacityPercent) < 0.001) return;
                _settings.OverlayOpacityPercent = opacityPercent;
                Apply(_settings.OverlayOpacityPercent);
            }
            else
            {
                if (!_settings.SetOverlayOpacity(groupKey, opacityPercent)) return;
                ApplyToOpenWindows(groupKey);
            }

            GroupOpacityChanged?.Invoke(groupKey);
            ConfigService.SaveDeferred(_settings);
        }

        /// <summary>열린 창 전체(또는 지정 그룹)에 저장된 불투명도를 다시 적용한다.</summary>
        public void ApplyToOpenWindows(string? groupKey = null)
        {
            var app = Application.Current;
            if (app == null) return;

            foreach (Window window in app.Windows)
            {
                var group = ResolveGroup(window);
                if (group == null) continue;
                if (groupKey != null && group.Key != groupKey) continue;

                ApplyToWindow(window, GetGroupOpacity(group.Key));
            }
        }

        /// <summary>앱 전역 리소스에 적용한다. (통합 값을 따르는 모든 창)</summary>
        public void Apply(double opacityPercent)
        {
            try
            {
                var app = Application.Current;
                if (app == null) return;

                byte alpha = ToAlpha(opacityPercent);

                // 최상위 리소스 딕셔너리에 덮어써서 병합 딕셔너리(Styles.xaml) 값을 가린다.
                // DynamicResource 참조는 키 변경 알림을 받아 즉시 다시 그린다.
                Override(app.Resources, app.Resources, alpha);
                // 밝은 테마에서 어둡게 남는 자리도 같은 값을 따른다 (다른 테마에서는 비어 있다)
                Override(DarkScope.Palette, DarkScope.Palette, alpha);
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Failed to apply overlay opacity ({opacityPercent}%).", ex);
            }
        }

        /// <summary>지정한 창에만 적용한다. Window.Resources가 앱 전역 리소스를 가린다.</summary>
        private void ApplyToWindow(Window window, double opacityPercent)
        {
            if (window == null) return;

            try
            {
                var app = Application.Current;
                if (app == null) return;

                byte alpha = ToAlpha(opacityPercent);

                Override(window.Resources, app.Resources, alpha);
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Failed to apply overlay opacity to {window.GetType().Name} ({opacityPercent}%).", ex);
            }
        }

        /// <summary><paramref name="source"/>의 병합 사전에 있는 원색에 알파를 입혀 <paramref name="target"/> 맨 위에 덮는다.</summary>
        private static void Override(ResourceDictionary target, ResourceDictionary source, byte alpha)
        {
            foreach (var key in Targets)
            {
                // 이 테마에 없거나 칠하지 않는(투명한) 바탕이면 다른 테마에서 덮어 둔 것을 걷는다
                if (TryGetBaseColor(source, key, out var baseColor) && baseColor.A > 0)
                    target[key] = CreateBrush(alpha, baseColor);
                else
                    target.Remove(key);
            }
        }

        private static GroupDefinition? ResolveGroup(Window? window)
        {
            if (window == null) return null;
            string typeName = window.GetType().Name;
            return Groups.FirstOrDefault(g => Array.IndexOf(g.WindowTypes, typeName) >= 0);
        }

        private void OnWindowLoaded(object sender, RoutedEventArgs e)
        {
            if (sender is not Window window) return;

            var group = ResolveGroup(window);
            if (group == null) return;

            ApplyToWindow(window, GetGroupOpacity(group.Key));
        }

        private static byte ToAlpha(double opacityPercent)
        {
            double clamped = Math.Clamp(opacityPercent, 20.0, 100.0);
            return (byte)Math.Clamp((int)Math.Round(255.0 * (clamped / 100.0)), 0, 255);
        }

        private static SolidColorBrush CreateBrush(byte alpha, Color baseColor)
        {
            var brush = new SolidColorBrush(Color.FromArgb(alpha, baseColor.R, baseColor.G, baseColor.B));
            brush.Freeze();
            return brush;
        }

        /// <summary>
        /// 지금 테마의 원색. 리소스 맨 위에는 이 서비스가 덮어쓴 붓이 있으므로 병합 사전(Styles.xaml · 테마)에서 찾는다.
        /// 나중에 얹은 사전이 이긴다.
        /// </summary>
        private static bool TryGetBaseColor(ResourceDictionary resources, string key, out Color baseColor)
        {
            var dictionaries = resources.MergedDictionaries;
            for (int i = dictionaries.Count - 1; i >= 0; i--)
            {
                if (dictionaries[i].Contains(key) && dictionaries[i][key] is SolidColorBrush brush)
                {
                    baseColor = brush.Color;
                    return true;
                }
            }

            baseColor = default;
            return false;
        }
    }
}
