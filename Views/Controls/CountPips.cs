using System;
using System.Windows;
using System.Windows.Media;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// 횟수를 칸으로 보여 주는 얇은 막대. 최대 횟수만큼 칸을 나누고 한 만큼 채운다.
    /// 칸이 너무 잘아지는 큰 횟수는 나누지 않은 막대로 그린다.
    /// </summary>
    public sealed class CountPips : FrameworkElement
    {
        private const double Gap = 2;
        private const double MinSegment = 3;

        public static readonly DependencyProperty ValueProperty = Register(nameof(Value), typeof(int), 0);
        public static readonly DependencyProperty MaximumProperty = Register(nameof(Maximum), typeof(int), 1);
        public static readonly DependencyProperty FillProperty = Register(nameof(Fill), typeof(Brush), null);
        public static readonly DependencyProperty TrackProperty = Register(nameof(Track), typeof(Brush), null);

        private static DependencyProperty Register(string name, Type type, object? value)
            => DependencyProperty.Register(name, type, typeof(CountPips),
                new FrameworkPropertyMetadata(value, FrameworkPropertyMetadataOptions.AffectsRender));

        public int Value { get => (int)GetValue(ValueProperty); set => SetValue(ValueProperty, value); }
        public int Maximum { get => (int)GetValue(MaximumProperty); set => SetValue(MaximumProperty, value); }
        public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }
        public Brush? Track { get => (Brush?)GetValue(TrackProperty); set => SetValue(TrackProperty, value); }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w <= 0 || h <= 0) return;

            int max = Math.Max(1, Maximum);
            int value = Math.Clamp(Value, 0, max);
            double radius = h / 2;
            double segment = (w - Gap * (max - 1)) / max;

            if (segment < MinSegment)
            {
                dc.DrawRoundedRectangle(Track, null, new Rect(0, 0, w, h), radius, radius);
                if (value > 0)
                    dc.DrawRoundedRectangle(Fill, null, new Rect(0, 0, Math.Max(h, w * value / max), h), radius, radius);
                return;
            }

            for (int i = 0; i < max; i++)
                dc.DrawRoundedRectangle(i < value ? Fill : Track, null, new Rect(i * (segment + Gap), 0, segment, h), radius, radius);
        }
    }
}
