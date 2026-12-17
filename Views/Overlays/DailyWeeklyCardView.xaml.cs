using System.ComponentModel;
using System.Windows.Controls;

namespace TWChatOverlay.Views
{
    /// <summary>일일/주간 컨텐츠 창의 '그림' 보기: 일일 · 주간 켜기 단추, 그림 카드, 접을 수 있는 지역 묶음.</summary>
    public partial class DailyWeeklyCardView : UserControl
    {
        public DailyWeeklyCardView()
        {
            InitializeComponent();
            DataContextChanged += (_, e) =>
            {
                if (e.OldValue is INotifyPropertyChanged before) before.PropertyChanged -= OnSourceChanged;
                if (e.NewValue is INotifyPropertyChanged after) after.PropertyChanged += OnSourceChanged;
            };
        }

        /// <summary>일일 · 주간을 켜고 끄면 맨 위부터 보인다.</summary>
        private void OnSourceChanged(object? sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(DailyWeeklyContentWindow.ShowDailyHeader))
                CardScroll.ScrollToTop();
        }
    }
}
