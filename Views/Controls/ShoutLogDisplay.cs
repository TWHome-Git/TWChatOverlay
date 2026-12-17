using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;
using TWChatOverlay.Models;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// 외치기 로그의 본문. 시각 · 보낸이 · 내용을 세 칸으로 맞추고, 내용이 길면 자기 칸 안에서 줄을 바꾼다.
    /// 화면에 보이는 줄만 글자 배치를 한다 — RichTextBox의 표는 하루치를 한꺼번에 배치해서, 검색 한 글자에 500줄이 약 1초,
    /// 6,700줄인 날은 6분이 지나도 창이 열리지 않았다 (2026-12-17 측정).
    /// 아직 안 본 줄의 높이는 글자 수로 어림하고, 보이게 될 때 잰 값으로 바꾼다 (<see cref="ApplyView"/>).
    /// 스크롤 막대는 바깥 <see cref="ScrollViewer"/>가 맡는다 (<see cref="IScrollInfo"/>). 글 선택 · 복사는 ShoutLogDisplay.Selection.cs.
    /// </summary>
    public sealed partial class ShoutLogDisplay : FrameworkElement, IScrollInfo
    {
        // 칸 너비 (글자 크기의 배수). 보낸이 칸은 보이는 이름 가운데 가장 긴 것에 맞추되 이 범위를 넘지 않는다
        private const double TimeColumnEm = 3.6;
        private const double MinSenderColumnEm = 5;
        private const double MaxSenderColumnEm = 18;
        private const double SenderColumnGapEm = 1.4;
        private const double MinBodyColumnEm = 10;
        /// <summary>오른쪽에 겹쳐 놓인 스크롤 막대를 피하는 자리.</summary>
        private const double ScrollBarRoom = 9;
        private const double RowPaddingTop = 4;
        private const double RowPaddingBottom = 4;
        // 어림한 높이를 잰 값으로 바꾸면 보이는 줄이 달라질 수 있어 다시 맞추는 횟수의 한도. 보통 한두 번이면 끝난다
        private const int MaxViewPasses = 30;
        /// <summary>화면 밖으로 나간 줄도 이만큼은 배치를 남겨 둔다 (조금씩 오르내릴 때 다시 배치하지 않게).</summary>
        private const int KeptOffscreenRows = 60;

        private const int TimeCell = 0;
        private const int SenderCell = 1;
        private const int BodyCell = 2;
        private const int CellCount = 3;

        public static readonly DependencyProperty FontFamilyProperty =
            TextElement.FontFamilyProperty.AddOwner(typeof(ShoutLogDisplay), new FrameworkPropertyMetadata(OnAppearanceChanged));

        public static readonly DependencyProperty FontSizeProperty =
            TextElement.FontSizeProperty.AddOwner(typeof(ShoutLogDisplay), new FrameworkPropertyMetadata(OnAppearanceChanged));

        /// <summary>시각 칸의 글자색. 테마에 따라 바뀌므로 XAML에서 DynamicResource로 건다.</summary>
        public static readonly DependencyProperty TimeBrushProperty =
            DependencyProperty.Register(nameof(TimeBrush), typeof(Brush), typeof(ShoutLogDisplay), new FrameworkPropertyMetadata(Brushes.Gray, OnAppearanceChanged));

        private static readonly Brush HighlightBrush = CreateFrozen(Color.FromArgb(180, 255, 220, 0));

        /// <summary>칸 안의 글줄 하나.</summary>
        private readonly record struct CellLine(TextLine Text, int Cell, double X, double Top, int Start);
        private readonly record struct Segment(string Text, Brush Brush, FontWeight Weight, Brush? Background = null);

        /// <summary>글자 배치를 마친 한 줄.</summary>
        private sealed class RowLayout
        {
            public readonly DrawingVisual Visual = new();
            public readonly List<CellLine> Lines = new(CellCount);
            public double Height;

            public void Dispose()
            {
                foreach (CellLine line in Lines)
                    line.Text.Dispose();
                Lines.Clear();
            }
        }

        private readonly ContainerVisual _root = new();
        private readonly DrawingVisual _selectionVisual = new(); // 글자 아래에 있어야 선택해도 글자색이 탁해지지 않는다
        private readonly ContainerVisual _rowsHost = new();
        private readonly TextFormatter _formatter = TextFormatter.Create(TextFormattingMode.Ideal);
        private readonly Dictionary<int, RowLayout> _layouts = new();
        private readonly Dictionary<FontWeight, Typeface> _typefaces = new();
        private readonly Dictionary<string, double> _senderWidths = new(StringComparer.Ordinal);

        private IReadOnlyList<ShoutLogLine> _lines = Array.Empty<ShoutLogLine>();
        private string _term = string.Empty;
        private ChatSettings? _settings;
        private double[] _heights = Array.Empty<double>();
        private double[] _tops = { 0 };    // 줄마다의 위쪽 Y. 마지막 칸은 전체 높이
        private int _shownFrom;            // 지금 그려 둔 줄의 범위 [from, to)
        private int _shownTo;
        private double _viewTop;
        private bool _stickToEnd;          // 맨 아래를 보고 있다 — 높이가 다시 재어져도 맨 아래에 붙어 있는다
        private double _senderX;
        private double _bodyX;
        private double _bodyWidth = 1;
        private double _pixelsPerDip = 1.0;

        public ShoutLogDisplay()
        {
            _root.Children.Add(_selectionVisual);
            _root.Children.Add(_rowsHost);
            AddVisualChild(_root);

            ClipToBounds = true;
            Focusable = true;
            FocusVisualStyle = null;
            Cursor = Cursors.IBeam;
            SnapsToDevicePixels = true;
            InitializeSelection();
        }

        public FontFamily FontFamily
        {
            get => (FontFamily)GetValue(FontFamilyProperty);
            set => SetValue(FontFamilyProperty, value);
        }

        public double FontSize
        {
            get => (double)GetValue(FontSizeProperty);
            set => SetValue(FontSizeProperty, value);
        }

        public Brush TimeBrush
        {
            get => (Brush)GetValue(TimeBrushProperty);
            set => SetValue(TimeBrushProperty, value);
        }

        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => _root;

        // 글자가 없는 빈 곳에서도 휠 · 클릭을 받는다
        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
            => new PointHitTestResult(this, hitTestParameters.HitPoint);

        protected override Size MeasureOverride(Size availableSize)
            => new(double.IsInfinity(availableSize.Width) ? 0 : availableSize.Width,
                   double.IsInfinity(availableSize.Height) ? 0 : availableSize.Height);

        protected override Size ArrangeOverride(Size finalSize) => finalSize;

        /// <summary>보여 줄 줄을 통째로 바꾼다. <paramref name="term"/>과 일치하는 부분은 강조한다.</summary>
        internal void SetLines(IReadOnlyList<ShoutLogLine> lines, string term, ChatSettings settings, bool scrollToEnd)
        {
            _lines = lines;
            _term = term;
            _settings = settings;
            ResetLayouts();
            ClearSelection();
            _viewTop = 0;
            _stickToEnd = scrollToEnd;
            ApplyView();
        }

        #region 크기 · 글꼴

        private static void OnAppearanceChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
        {
            var display = (ShoutLogDisplay)d;
            display._typefaces.Clear();
            display._senderWidths.Clear();
            display.Reflow();
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
        {
            base.OnRenderSizeChanged(sizeInfo);
            _pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            if (sizeInfo.WidthChanged)
                Reflow();
            else
                ApplyView();
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            _pixelsPerDip = newDpi.PixelsPerDip;
            _senderWidths.Clear();
            Reflow();
        }

        /// <summary>너비 · 글꼴이 바뀌어 배치를 모두 버리고 다시 한다. 보던 줄은 유지한다.</summary>
        private void Reflow()
        {
            if (_lines.Count == 0)
                return;

            int anchor = FindRow(_viewTop);
            double passed = (_viewTop - _tops[anchor]) / _heights[anchor];
            ResetLayouts();
            _viewTop = _tops[anchor] + passed * _heights[anchor];
            ApplyView();
        }

        private void ResetLayouts()
        {
            _rowsHost.Children.Clear();
            foreach (RowLayout layout in _layouts.Values)
                layout.Dispose();
            _layouts.Clear();
            _shownFrom = _shownTo = 0;

            UpdateColumns();
            _heights = new double[_lines.Count];
            for (int i = 0; i < _heights.Length; i++)
                _heights[i] = EstimateHeight(_lines[i]);
            _tops = new double[_lines.Count + 1];
            UpdateTopsFrom(0);
        }

        /// <summary>칸의 자리와 너비를 글자 크기 · 창 너비 · 보이는 보낸이 이름으로 정한다.</summary>
        private void UpdateColumns()
        {
            double em = FontSize;
            double widest = 0;
            foreach (ShoutLogLine line in _lines)
            {
                if (!_senderWidths.TryGetValue(line.Sender, out double width))
                {
                    var text = new FormattedText(line.Sender, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, GetTypeface(FontWeights.SemiBold), em, Brushes.White, _pixelsPerDip);
                    _senderWidths[line.Sender] = width = text.WidthIncludingTrailingWhitespace;
                }
                widest = Math.Max(widest, width);
            }

            _senderX = em * TimeColumnEm;
            _bodyX = _senderX + Math.Clamp(widest, em * MinSenderColumnEm, em * MaxSenderColumnEm) + em * SenderColumnGapEm;
            _bodyWidth = Math.Max(em * MinBodyColumnEm, ActualWidth - ScrollBarRoom - _bodyX);
        }

        private double TextLineHeight => Math.Max(8, FontFamily.LineSpacing * FontSize);

        /// <summary>아직 배치하지 않은 줄의 높이. 한글은 한 글자 너비, 영문 · 숫자 · 공백은 그 절반쯤으로 친다.</summary>
        private double EstimateHeight(ShoutLogLine line)
        {
            double width = 0;
            foreach (char c in line.Body)
                width += c < 0x1100 ? 0.5 : 0.95;
            double rows = Math.Max(1, Math.Ceiling(width * FontSize / _bodyWidth));
            return rows * TextLineHeight + RowPaddingTop + RowPaddingBottom;
        }

        private void UpdateTopsFrom(int row)
        {
            for (int i = row; i < _heights.Length; i++)
                _tops[i + 1] = _tops[i] + _heights[i];
        }

        #endregion

        #region 보이는 줄 배치

        /// <summary>보이는 줄만 배치해 제자리에 놓는다. 어림한 높이가 틀렸으면 고쳐서 다시 맞춘다.</summary>
        private void ApplyView()
        {
            int from = 0;
            int to = 0;
            if (_lines.Count > 0 && ActualWidth > 0)
            {
                for (int pass = 0; pass < MaxViewPasses; pass++)
                {
                    _viewTop = _stickToEnd ? ScrollableHeight : Math.Clamp(_viewTop, 0, ScrollableHeight);
                    from = FindRow(_viewTop);
                    to = from;
                    bool changed = false;
                    while (to < _lines.Count && (to == from || _tops[to] < _viewTop + ViewportHeight))
                        changed |= EnsureLayout(to++);
                    if (!changed)
                        break;
                }
            }

            ShowRows(from, to);
            UpdateSelectionVisual();
            if (ScrollOwner != null)
            {
                // 스크롤 뷰어는 배치가 한 번 돈 뒤에 범위 · 위치를 읽어 막대에 옮긴다
                InvalidateArrange();
                ScrollOwner.InvalidateScrollInfo();
            }
        }

        /// <summary>줄을 배치해 둔다. 어림한 높이와 달라 뒤 줄의 자리가 바뀌었으면 true.</summary>
        private bool EnsureLayout(int row)
        {
            if (_layouts.ContainsKey(row))
                return false;

            RowLayout layout = FormatRow(_lines[row]);
            _layouts[row] = layout;
            double difference = layout.Height - _heights[row];
            if (Math.Abs(difference) < 0.01)
                return false;

            // 위로 걸친 줄이 커지거나 작아지면 그 아래 보이던 줄이 움직이지 않게 보는 자리도 함께 옮긴다
            if (_tops[row] < _viewTop)
                _viewTop += difference;
            _heights[row] = layout.Height;
            UpdateTopsFrom(row);
            return true;
        }

        private void ShowRows(int from, int to)
        {
            for (int i = _shownFrom; i < _shownTo; i++)
            {
                if (i < from || i >= to)
                    _rowsHost.Children.Remove(_layouts[i].Visual);
            }

            double viewTop = SnapY(_viewTop);
            for (int i = from; i < to; i++)
            {
                DrawingVisual visual = _layouts[i].Visual;
                visual.Offset = new Vector(0, SnapY(_tops[i]) - viewTop);
                if (i < _shownFrom || i >= _shownTo)
                    _rowsHost.Children.Add(visual);
            }
            _shownFrom = from;
            _shownTo = to;

            if (_layouts.Count <= to - from + 2 * KeptOffscreenRows)
                return;
            var far = new List<int>();
            foreach (int row in _layouts.Keys)
            {
                if (row < from - KeptOffscreenRows || row >= to + KeptOffscreenRows)
                    far.Add(row);
            }
            foreach (int row in far)
            {
                _layouts[row].Dispose();
                _layouts.Remove(row);
            }
        }

        /// <summary>y가 걸치는 줄. 내용 밖이면 가장 가까운 줄.</summary>
        private int FindRow(double y)
        {
            int lo = 0;
            int hi = _lines.Count - 1;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (_tops[mid] <= y)
                    lo = mid;
                else
                    hi = mid - 1;
            }
            return lo;
        }

        /// <summary>글자가 반 픽셀에 걸려 번지지 않게 화면 픽셀 경계에 맞춘다.</summary>
        private double SnapY(double y) => Math.Floor(y * _pixelsPerDip + 0.5 + 1e-7) / _pixelsPerDip;

        private RowLayout FormatRow(ShoutLogLine line)
        {
            var layout = new RowLayout();
            double height = TextLineHeight;
            for (int cell = 0; cell < CellCount; cell++)
            {
                (double x, double width) = cell switch
                {
                    TimeCell => (0.0, _senderX),
                    SenderCell => (_senderX, _bodyX - _senderX),
                    _ => (_bodyX, _bodyWidth)
                };
                height = Math.Max(height, FormatCell(layout, cell, CellStart(line, cell), CellSegments(line, cell), x, width));
            }
            layout.Height = RowPaddingTop + height + RowPaddingBottom;

            using DrawingContext dc = layout.Visual.RenderOpen();
            foreach (CellLine text in layout.Lines)
                text.Text.Draw(dc, new Point(text.X, text.Top), InvertAxes.None);
            return layout;
        }

        private List<Segment> CellSegments(ShoutLogLine line, int cell)
        {
            var segments = new List<Segment>(4);
            switch (cell)
            {
                case TimeCell:
                    if (line.Time.Length > 0)
                        segments.Add(new Segment(line.Time, TimeBrush, FontWeights.Normal));
                    break;
                case SenderCell:
                    foreach (var (text, brush, weight) in line.SenderSegments(_settings!))
                        AddHighlighted(segments, text, brush, weight);
                    break;
                default:
                    AddHighlighted(segments, line.Body, line.BodyBrush(_settings!), FontWeights.Normal);
                    break;
            }
            return segments;
        }

        /// <summary>글 조각을 넣는다. 검색어와 일치하는 부분은 강조한다.</summary>
        private void AddHighlighted(List<Segment> segments, string text, Brush brush, FontWeight weight)
        {
            int start = 0;
            while (_term.Length > 0)
            {
                int hit = text.IndexOf(_term, start, StringComparison.OrdinalIgnoreCase);
                if (hit < 0)
                    break;
                if (hit > start)
                    segments.Add(new Segment(text.Substring(start, hit - start), brush, weight));
                segments.Add(new Segment(text.Substring(hit, _term.Length), Brushes.Black, FontWeights.Bold, HighlightBrush));
                start = hit + _term.Length;
            }
            if (start < text.Length)
                segments.Add(new Segment(text.Substring(start), brush, weight));
        }

        /// <summary>한 칸의 글자 배치를 해서 <paramref name="layout"/>에 더한다.</summary>
        /// <returns>칸의 글 높이.</returns>
        private double FormatCell(RowLayout layout, int cell, int start, List<Segment> segments, double x, double width)
        {
            if (segments.Count == 0)
                return 0;

            var source = new CellTextSource(segments, this);
            var paragraph = new TextLayoutParagraphProperties(source.DefaultProperties, wrap: true);
            double height = 0;
            int position = 0;
            TextLineBreak? lineBreak = null;
            do
            {
                TextLine text = _formatter.FormatLine(source, position, width, paragraph, lineBreak);
                layout.Lines.Add(new CellLine(text, cell, x, RowPaddingTop + height, start + position));
                height += text.Height;
                if (text.Length <= 0)
                    break;
                position += text.Length;
                lineBreak = text.GetTextLineBreak();
            }
            while (position < source.Length);
            return height;
        }

        private Typeface GetTypeface(FontWeight weight)
        {
            if (!_typefaces.TryGetValue(weight, out Typeface? typeface))
                _typefaces[weight] = typeface = new Typeface(FontFamily, FontStyles.Normal, weight, FontStretches.Normal);
            return typeface;
        }

        private static Brush CreateFrozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }

        /// <summary>칸 하나의 글과 조각별 색.</summary>
        private sealed class CellTextSource : TextSource
        {
            private readonly string _text;
            private readonly List<(int End, TextRunProperties Properties)> _runs = new();

            public CellTextSource(List<Segment> segments, ShoutLogDisplay owner)
            {
                CultureInfo culture = CultureInfo.CurrentUICulture;
                _text = string.Concat(segments.ConvertAll(segment => segment.Text));
                int end = 0;
                foreach (Segment segment in segments)
                {
                    end += segment.Text.Length;
                    _runs.Add((end, new TextLayoutRunProperties(owner.GetTypeface(segment.Weight), owner.FontSize, segment.Brush, culture, owner._pixelsPerDip, segment.Background)));
                }
                DefaultProperties = _runs[0].Properties;
            }

            public int Length => _text.Length;
            public TextRunProperties DefaultProperties { get; }

            public override TextRun GetTextRun(int textSourceCharacterIndex)
            {
                foreach (var (end, properties) in _runs)
                {
                    if (textSourceCharacterIndex < end)
                        return new TextCharacters(_text, textSourceCharacterIndex, end - textSourceCharacterIndex, properties);
                }
                return new TextEndOfParagraph(1);
            }

            public override TextSpan<CultureSpecificCharacterBufferRange> GetPrecedingText(int textSourceCharacterIndexLimit)
            {
                int limit = Math.Clamp(textSourceCharacterIndexLimit, 0, _text.Length);
                CharacterBufferRange range = limit > 0 ? new CharacterBufferRange(_text, 0, limit) : CharacterBufferRange.Empty;
                return new TextSpan<CultureSpecificCharacterBufferRange>(limit, new CultureSpecificCharacterBufferRange(DefaultProperties.CultureInfo, range));
            }

            public override int GetTextEffectCharacterIndexFromTextSourceCharacterIndex(int textSourceCharacterIndex)
                => textSourceCharacterIndex;
        }

        #endregion

        #region 스크롤 (IScrollInfo)

        public bool CanVerticallyScroll { get; set; } = true;
        public bool CanHorizontallyScroll { get; set; }
        public ScrollViewer? ScrollOwner { get; set; }

        public double ExtentHeight => _tops[^1];
        public double ViewportHeight => ActualHeight;
        public double VerticalOffset => _viewTop;
        private double ScrollableHeight => Math.Max(0, ExtentHeight - ViewportHeight);
        // 가로로는 넘기지 않는다 — 줄바꿈 너비가 곧 보이는 너비다
        public double ExtentWidth => ActualWidth;
        public double ViewportWidth => ActualWidth;
        public double HorizontalOffset => 0;

        private double ScrollLineHeight => TextLineHeight + RowPaddingTop + RowPaddingBottom;
        private double ScrollPageHeight => Math.Max(ScrollLineHeight, ViewportHeight - ScrollLineHeight);

        public void LineUp() => ScrollBy(-ScrollLineHeight);
        public void LineDown() => ScrollBy(ScrollLineHeight);
        public void PageUp() => ScrollBy(-ScrollPageHeight);
        public void PageDown() => ScrollBy(ScrollPageHeight);
        public void MouseWheelUp() => ScrollByWheel(1);
        public void MouseWheelDown() => ScrollByWheel(-1);
        public void LineLeft() { }
        public void LineRight() { }
        public void PageLeft() { }
        public void PageRight() { }
        public void MouseWheelLeft() { }
        public void MouseWheelRight() { }
        public void SetHorizontalOffset(double offset) { }
        public Rect MakeVisible(Visual visual, Rect rectangle) => rectangle;

        /// <summary>스크롤 위치를 정한다 (0 = 맨 위). 범위를 벗어난 값은 끝에 맞춘다.</summary>
        public void SetVerticalOffset(double offset)
        {
            if (double.IsNaN(offset))
                return;
            _stickToEnd = offset >= ScrollableHeight - 0.5;
            _viewTop = Math.Max(0, offset);
            ApplyView();
        }

        /// <summary>지금 자리에서 <paramref name="distance"/>만큼 넘긴다.</summary>
        private void ScrollBy(double distance)
        {
            if (_lines.Count == 0)
                return;

            // 위로 넘길 때는 새로 보일 줄의 높이부터 잰다. 어림한 채로 넘기면 보던 줄이 그 차이만큼 튄다
            double target = _viewTop + distance;
            for (int row = FindRow(_viewTop); distance < 0 && row >= 0 && _tops[row + 1] > target; row--)
            {
                double before = _viewTop;
                EnsureLayout(row);
                target += _viewTop - before;
            }
            SetVerticalOffset(target);
        }

        // 휠 한 칸에 윈도우 휠 설정의 줄 수만큼 움직인다 (음수면 한 화면)
        private void ScrollByWheel(double notches)
        {
            int lines = SystemParameters.WheelScrollLines;
            ScrollBy(-notches * (lines < 0 ? ViewportHeight : lines * ScrollLineHeight));
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            base.OnMouseWheel(e);
            ScrollByWheel((double)e.Delta / Mouse.MouseWheelDeltaForOneLine);
            e.Handled = true;
        }

        #endregion
    }
}
