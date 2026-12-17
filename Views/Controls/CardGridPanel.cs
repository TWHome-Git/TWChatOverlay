using System;
using System.Windows;
using System.Windows.Controls;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// 카드를 같은 너비의 칸에 나란히 놓는다. 칸 수는 창 너비와 <see cref="MinColumnWidth"/>로 정한다.
    /// FullRow를 켠 자식은 한 줄을 통째로 쓴다.
    /// </summary>
    public sealed class CardGridPanel : Panel
    {
        public static readonly DependencyProperty MinColumnWidthProperty = DependencyProperty.Register(
            nameof(MinColumnWidth), typeof(double), typeof(CardGridPanel),
            new FrameworkPropertyMetadata(120d, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty GapProperty = DependencyProperty.Register(
            nameof(Gap), typeof(double), typeof(CardGridPanel),
            new FrameworkPropertyMetadata(4d, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty FullRowProperty = DependencyProperty.RegisterAttached(
            "FullRow", typeof(bool), typeof(CardGridPanel),
            new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

        public double MinColumnWidth { get => (double)GetValue(MinColumnWidthProperty); set => SetValue(MinColumnWidthProperty, value); }
        public double Gap { get => (double)GetValue(GapProperty); set => SetValue(GapProperty, value); }

        public static bool GetFullRow(DependencyObject element) => (bool)element.GetValue(FullRowProperty);
        public static void SetFullRow(DependencyObject element, bool value) => element.SetValue(FullRowProperty, value);

        protected override Size MeasureOverride(Size availableSize)
        {
            double width = double.IsInfinity(availableSize.Width) ? MinColumnWidth * 2 + Gap : availableSize.Width;
            return new Size(width, Layout(width, (child, rect) => child.Measure(new Size(rect.Width, double.PositiveInfinity)), measuring: true));
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            Layout(finalSize.Width, (child, rect) => child.Arrange(rect), measuring: false);
            return finalSize;
        }

        private double Layout(double width, Action<UIElement, Rect> place, bool measuring)
        {
            int columns = Math.Max(1, (int)Math.Floor((width + Gap) / (MinColumnWidth + Gap)));
            double column = (width - Gap * (columns - 1)) / columns;
            double y = 0;
            int i = 0;

            while (i < InternalChildren.Count)
            {
                UIElement first = InternalChildren[i];
                if (first.Visibility == Visibility.Collapsed)
                {
                    i++;
                    continue;
                }

                bool full = GetFullRow(first);
                int end = i;
                int used = 0;
                while (end < InternalChildren.Count && used < (full ? 1 : columns))
                {
                    UIElement child = InternalChildren[end];
                    if (child.Visibility != Visibility.Collapsed)
                    {
                        if (!full && GetFullRow(child)) break;
                        if (measuring) place(child, new Rect(0, 0, full ? width : column, 0));
                        used++;
                    }
                    end++;
                }

                double height = 0;
                for (int k = i; k < end; k++) height = Math.Max(height, InternalChildren[k].DesiredSize.Height);

                if (!measuring)
                {
                    int slot = 0;
                    for (int k = i; k < end; k++)
                    {
                        if (InternalChildren[k].Visibility == Visibility.Collapsed) continue;
                        place(InternalChildren[k], new Rect(slot * (column + Gap), y, full ? width : column, height));
                        slot++;
                    }
                }

                if (height > 0) y += height + Gap;
                i = end;
            }

            return Math.Max(0, y - Gap);
        }
    }
}
