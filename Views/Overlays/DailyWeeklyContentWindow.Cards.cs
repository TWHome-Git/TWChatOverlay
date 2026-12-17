using System.Collections.Generic;
using System.Linq;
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
        private bool _isCompletedExpanded;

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
            NotifyCardSections();
        }

        public bool IsCompletedExpanded
        {
            get => _isCompletedExpanded;
            set
            {
                if (_isCompletedExpanded == value) return;
                _isCompletedExpanded = value;
                OnPropertyChanged();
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
