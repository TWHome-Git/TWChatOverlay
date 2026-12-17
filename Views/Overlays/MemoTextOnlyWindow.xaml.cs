using System;
using System.Windows;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;

namespace TWChatOverlay.Views
{
    /// <summary>메모 텍스트만 띄우는 창. 잠금 모드와 무관하게 항상 끌 수 있고, 더블클릭으로 닫는다.</summary>
    public partial class MemoTextOnlyWindow : OverlayWindowBase
    {
        /// <summary>
        /// 글 상자 바탕색: 창 바탕과 같은 색. 불투명도는 메모의 '투명도' 값을 쓴다.
        /// </summary>
        private Color BoxColor => TryFindResource("OverlayWindowBackgroundBrush") is SolidColorBrush brush ? brush.Color : Colors.Black;
        private byte _boxAlpha;
        private static readonly Thickness BoxPadding = new(9, 5, 12, 6);

        public MemoTextOnlyWindow()
        {
            InitializeComponent();
            Loaded += (_, _) =>
            {
                UpdateTextBounds();
                SetMousePassthrough(true);
            };
            SizeChanged += (_, _) => UpdateTextBounds();
            Services.ThemeService.Changed += PaintBox;
            Closed += (_, _) => Services.ThemeService.Changed -= PaintBox;
        }

        protected override bool KeepBelowSettingsHost => false; // 메모는 설정 창과 무관하게 위에 둔다
        protected override bool DragRequiresUnlock => false;
        protected override bool PersistBoundsOnChange => false;

        /// <summary>편집 창 문서를 같은 서식(글자마다 색 · 크기 · 굵기 · 기울임)으로 그린다.</summary>
        public void SetDocument(FlowDocument document)
        {
            Services.MemoRichText.Render(document, MemoLines);
            UpdateTextBounds();
        }

        public void SetBackgroundOpacity(double opacity)
        {
            _boxAlpha = (byte)Math.Clamp((int)Math.Round((opacity / 100.0) * 255.0), 0, 255);
            PaintBox();
            OverlayBackground.Background = Brushes.Transparent;
            // 배경이 보일 때만 글자와 상자 가장자리 사이를 띄운다. 배경이 없으면 예전 자리 그대로
            MemoBox.Padding = _boxAlpha > 0 ? BoxPadding : new Thickness(0);
            UpdateTextBounds();
        }

        private void PaintBox()
            => MemoBox.Background = new SolidColorBrush(Color.FromArgb(_boxAlpha, BoxColor.R, BoxColor.G, BoxColor.B));

        private void Border_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ClickCount == 2)
                Close();
            else
                TryBeginDrag(e);
        }

        private void UpdateTextBounds()
        {
            double maxWidth = Math.Max(0, ActualWidth - MemoBox.Margin.Left - MemoBox.Margin.Right);
            MemoBox.MaxWidth = maxWidth;
        }
    }
}
