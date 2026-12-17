using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using TWChatOverlay.Models;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    /// <summary>보기 방식(글자 · 그림)과 그림 보기(<see cref="DailyWeeklyCardView"/>)가 쓰는 표시용 속성.</summary>
    public partial class DailyWeeklyContentWindow
    {
        // 글자 크기에 곱한 값이 카드 한 칸의 최소 너비. 글자가 커지면 한 줄의 칸 수가 줄어든다
        private const double CardWidthPerFontSize = 7.2;

        private bool _showDaily = true;
        private bool _showWeekly = true;

        public bool UseImageCards
        {
            get => _settings.DailyWeeklyUseImageCards;
            set
            {
                if (_settings.DailyWeeklyUseImageCards == value) return;
                _settings.DailyWeeklyUseImageCards = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(UseTextList));
                ConfigService.SaveDeferred(_settings);
            }
        }

        public bool UseTextList { get => !UseImageCards; set => UseImageCards = !value; }

        public double CardMinWidth => DailyWeeklyContentFontSize * CardWidthPerFontSize;

        public IEnumerable<DailyWeeklyContentLog> WeeklyRegions => _weeklyContentItems.Where(x => x.IsRegionGroup);

        /// <summary>위쪽 일일 · 주간 단추. 켠 것만 보이고, 둘 다 끌 수는 없다.</summary>
        public bool ShowDaily
        {
            get => _showDaily;
            set
            {
                if (value || _showWeekly) _showDaily = value;
                NotifyShownSections();
            }
        }

        public bool ShowWeekly
        {
            get => _showWeekly;
            set
            {
                if (value || _showDaily) _showWeekly = value;
                NotifyShownSections();
            }
        }

        /// <summary>둘 다 보일 때는 일일 카드 위에 이름을 붙여 주간과 나눈다.</summary>
        public bool ShowDailyHeader => ShowDaily && ShowWeekly;

        private void NotifyShownSections()
        {
            OnPropertyChanged(nameof(ShowDaily));
            OnPropertyChanged(nameof(ShowWeekly));
            OnPropertyChanged(nameof(ShowDailyHeader));
            NotifyDailyCards();
            NotifyCardSections();
        }

        // 구역을 접고 펴는 상태. 키는 settings.json에 저장되는 이름이라 바꾸면 사용자의 접은 상태가 풀린다
        private const string RegionKeyPrefix = "Region:";

        public bool IsInProgressExpanded { get => IsSectionExpanded("InProgress"); set => SetSectionExpanded("InProgress", value); }

        public bool IsDailyExpanded
        {
            get => IsSectionExpanded("Daily");
            set
            {
                SetSectionExpanded("Daily", value);
                NotifyDailyCards();
            }
        }

        /// <summary>글자 보기의 주간 전체. 지역은 두 보기 모두 따로 접는다.</summary>
        public bool IsWeeklyExpanded { get => IsSectionExpanded("Weekly"); set => SetSectionExpanded("Weekly", value); }

        /// <summary>그림 보기의 완료 목록. 처음에는 접혀 있다.</summary>
        public bool IsCompletedExpanded { get => IsSectionExpanded("CompletedCards", false); set => SetSectionExpanded("CompletedCards", value); }

        /// <summary>글자 보기의 완료 목록. 처음에는 펴져 있어 그림 보기와 따로 저장한다.</summary>
        public bool IsCompletedListExpanded { get => IsSectionExpanded("CompletedList"); set => SetSectionExpanded("CompletedList", value); }

        /// <summary>일일만 볼 때는 접는 머리 줄이 없으므로 접어 두었어도 보인다.</summary>
        public bool ShowDailyCards => IsDailyExpanded || !ShowDailyHeader;

        public Thickness DailyCardsMargin => new(0, ShowDailyHeader ? 5 : 0, 0, 0);

        private void NotifyDailyCards()
        {
            OnPropertyChanged(nameof(ShowDailyCards));
            OnPropertyChanged(nameof(DailyCardsMargin));
        }

        private bool IsSectionExpanded(string key, bool defaultValue = true)
            => _settings.DailyWeeklySectionExpanded.TryGetValue(key, out bool expanded) ? expanded : defaultValue;

        private void SetSectionExpanded(string key, bool expanded, [CallerMemberName] string? propertyName = null)
        {
            SaveSectionExpanded(key, expanded);
            OnPropertyChanged(propertyName);
        }

        private void SaveSectionExpanded(string key, bool expanded)
        {
            // 저장이 다른 스레드에서 읽는 중일 수 있어 고치지 않고 새로 만들어 바꾼다
            _settings.DailyWeeklySectionExpanded = new Dictionary<string, bool>(_settings.DailyWeeklySectionExpanded) { [key] = expanded };
            ConfigService.SaveDeferred(_settings);
        }

        /// <summary>주간 지역 묶음에 저장된 접은 상태를 넣고, 바뀌면 저장한다.</summary>
        private void InitializeRegionExpansion()
        {
            foreach (var region in WeeklyRegions)
            {
                string key = RegionKeyPrefix + region.Name;
                region.IsExpanded = IsSectionExpanded(key);
                region.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(DailyWeeklyContentLog.IsExpanded))
                        SaveSectionExpanded(key, region.IsExpanded);
                };
            }
        }

        public bool HasVisibleDaily => ShowDaily && _dailyContentItems.Any(x => x.IsEnabled && !x.IsHidden);

        public bool HasVisibleInProgress => _inProgressItems.Any(IsShown);

        public string VisibleInProgressCountDisplay => $"{_inProgressItems.Count(IsShown)}개";

        public bool HasVisibleCompleted => _completedItems.Any(IsShown);

        public string CompletedCountDisplay => $"{_completedItems.Count(x => !x.HasChildren && IsShown(x))}개";

        private bool IsShown(DailyWeeklyContentLog item) => item.IsWeekly ? ShowWeekly : ShowDaily;

        private void NotifyCardSections()
        {
            OnPropertyChanged(nameof(HasVisibleDaily));
            OnPropertyChanged(nameof(HasVisibleInProgress));
            OnPropertyChanged(nameof(VisibleInProgressCountDisplay));
            OnPropertyChanged(nameof(HasVisibleCompleted));
            OnPropertyChanged(nameof(CompletedCountDisplay));
        }

        /// <summary>짧은 이름(<see cref="DailyWeeklyContentLog.ShortName"/>)이 처음 그릴 때부터 맞도록 묶음 이름을 미리 넣는다.</summary>
        private static void AssignParentNames(IEnumerable<DailyWeeklyContentLog> items)
        {
            foreach (var group in items.Where(x => x.HasChildren && !x.IsRegionGroup))
                foreach (var child in group.Children!.Where(x => x.IsSubItem))
                    child.ParentName = group.Name;
        }
    }
}
