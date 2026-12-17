using System;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;
using System.Windows.Threading;

namespace TWChatOverlay.Views
{
    // 글 선택 · 복사와 넘기는 키. 줄의 글은 "시각[탭]보낸이[탭]내용" 한 줄로 치고, 글자 위치도 그 안에서 센다.
    public sealed partial class ShoutLogDisplay
    {
        private const string CellSeparator = "\t";
        private const string WordBreakers = "[](){}<>:;,.!?~/\\|\"'";

        private readonly record struct TextPosition(int Row, int Index);

        private static readonly Brush SelectionBrush = CreateSelectionBrush();
        private DispatcherTimer _dragScrollTimer = null!;
        private TextPosition? _selectionAnchor;
        private TextPosition? _selectionActive;
        private bool _isSelecting;

        private bool HasSelection => _selectionAnchor.HasValue && _selectionActive.HasValue && _selectionAnchor != _selectionActive;

        private void InitializeSelection()
        {
            _dragScrollTimer = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(40) };
            _dragScrollTimer.Tick += OnDragScrollTick;
            Unloaded += (_, _) => StopSelecting(); // 돌고 있는 타이머는 닫힌 창을 붙잡는다

            var copy = new MenuItem { Header = "복사", InputGestureText = "Ctrl+C" };
            copy.Click += (_, _) => CopySelection();
            var selectAll = new MenuItem { Header = "전체 선택", InputGestureText = "Ctrl+A" };
            selectAll.Click += (_, _) => SelectAll();
            copy.SetResourceReference(StyleProperty, "OverlayMenuItemStyle");
            selectAll.SetResourceReference(StyleProperty, "OverlayMenuItemStyle");
            var menu = new ContextMenu { Items = { copy, selectAll } };
            menu.SetResourceReference(StyleProperty, "OverlayContextMenuStyle");
            ContextMenu = menu;
            ContextMenuOpening += (_, _) =>
            {
                copy.IsEnabled = HasSelection;
                menu.FontFamily = FontFamily;
            };
        }

        private static Brush CreateSelectionBrush()
        {
            // 앱 강조색(민트)을 반투명으로 — 채팅창과 같다
            Color accent = Services.ThemeBrushes.Accent;
            return CreateFrozen(Color.FromArgb(0x66, accent.R, accent.G, accent.B));
        }

        private static string RowText(ShoutLogLine line) => string.Join(CellSeparator, line.Time, line.Sender, line.Body);

        private static int CellStart(ShoutLogLine line, int cell) => cell switch
        {
            TimeCell => 0,
            SenderCell => line.Time.Length + CellSeparator.Length,
            _ => line.Time.Length + CellSeparator.Length + line.Sender.Length + CellSeparator.Length
        };

        private static int CellLength(ShoutLogLine line, int cell) => cell switch
        {
            TimeCell => line.Time.Length,
            SenderCell => line.Sender.Length,
            _ => line.Body.Length
        };

        private void ClearSelection()
        {
            _selectionAnchor = _selectionActive = null;
            UpdateSelectionVisual();
        }

        internal void SelectAll()
        {
            if (_lines.Count == 0)
                return;
            _selectionAnchor = new TextPosition(0, 0);
            _selectionActive = new TextPosition(_lines.Count - 1, RowText(_lines[^1]).Length);
            UpdateSelectionVisual();
        }

        private bool TryGetOrderedSelection(out TextPosition start, out TextPosition end)
        {
            start = end = default;
            if (!HasSelection)
                return false;

            TextPosition anchor = _selectionAnchor!.Value;
            TextPosition active = _selectionActive!.Value;
            bool anchorFirst = anchor.Row < active.Row || (anchor.Row == active.Row && anchor.Index < active.Index);
            (start, end) = anchorFirst ? (anchor, active) : (active, anchor);
            return true;
        }

        /// <summary>선택한 글. 줄 사이는 줄바꿈으로 잇는다.</summary>
        internal string GetSelectedText()
        {
            if (!TryGetOrderedSelection(out TextPosition start, out TextPosition end))
                return string.Empty;

            var sb = new StringBuilder();
            for (int row = start.Row; row <= end.Row; row++)
            {
                string text = RowText(_lines[row]);
                int from = row == start.Row ? start.Index : 0;
                int to = row == end.Row ? end.Index : text.Length;
                if (row > start.Row)
                    sb.Append("\r\n");
                sb.Append(text, from, to - from);
            }
            return sb.ToString();
        }

        private void CopySelection()
        {
            string text = GetSelectedText();
            if (text.Length == 0)
                return;
            try
            {
                Clipboard.SetText(text);
            }
            catch (Exception ex)
            {
                // 다른 프로그램이 클립보드를 잡고 있으면 실패할 수 있다
                Services.AppLogger.Warn("Failed to copy shout log selection to the clipboard.", ex);
            }
        }

        /// <summary>보이는 줄의 선택 표시를 다시 그린다.</summary>
        private void UpdateSelectionVisual()
        {
            using DrawingContext dc = _selectionVisual.RenderOpen();
            if (!TryGetOrderedSelection(out TextPosition start, out TextPosition end))
                return;

            // 한 도형으로 모아 한 번에 칠한다 — 글줄끼리 맞닿은 가장자리에 줄이 비치지 않는다
            var group = new GeometryGroup { FillRule = FillRule.Nonzero };
            double viewTop = SnapY(_viewTop);
            for (int row = Math.Max(start.Row, _shownFrom); row <= end.Row && row < _shownTo; row++)
            {
                int from = row == start.Row ? start.Index : 0;
                int to = row == end.Row ? end.Index : int.MaxValue;
                double top = SnapY(_tops[row]) - viewTop;
                foreach (CellLine line in _layouts[row].Lines)
                {
                    int cellStart = CellStart(_lines[row], line.Cell);
                    int lineFrom = Math.Max(from, line.Start);
                    int lineTo = Math.Min(Math.Min(to, line.Start + line.Text.Length), cellStart + CellLength(_lines[row], line.Cell));
                    if (lineTo <= lineFrom)
                        continue;

                    foreach (TextBounds bounds in line.Text.GetTextBounds(lineFrom - cellStart, lineTo - lineFrom))
                    {
                        Rect rect = bounds.Rectangle;
                        if (rect.IsEmpty || rect.Width <= 0)
                            continue;
                        rect.Offset(line.X, top + line.Top);
                        group.Children.Add(new RectangleGeometry(rect));
                    }
                }
            }

            if (group.Children.Count > 0)
                dc.DrawGeometry(SelectionBrush, null, group);
        }

        /// <summary>화면 좌표의 점에 가장 가까운 글자 위치.</summary>
        private TextPosition? HitTestPosition(Point point)
        {
            if (_shownTo <= _shownFrom)
                return null;

            double y = point.Y + _viewTop;
            if (y >= ExtentHeight)
                return new TextPosition(_lines.Count - 1, RowText(_lines[^1]).Length);

            // 영역 밖을 가리키면 보이는 첫 줄 · 끝 줄로 친다 (배치해 둔 줄만 글자 위치를 찾을 수 있다)
            int row = Math.Clamp(FindRow(y), _shownFrom, _shownTo - 1);
            return new TextPosition(row, HitTestIndex(row, new Point(point.X, y - _tops[row])));
        }

        /// <summary>줄 안의 점(줄 좌표)에 해당하는 글자 위치. 글자의 오른쪽 절반이면 그 글자 뒤.</summary>
        private int HitTestIndex(int row, Point local)
        {
            ShoutLogLine line = _lines[row];
            int cell = local.X < _senderX ? TimeCell : local.X < _bodyX ? SenderCell : BodyCell;
            int cellStart = CellStart(line, cell);
            CellLine? hitLine = null;
            foreach (CellLine candidate in _layouts[row].Lines)
            {
                if (candidate.Cell != cell)
                    continue;
                hitLine = candidate;
                if (local.Y < candidate.Top + candidate.Text.Height)
                    break;
            }
            if (hitLine is not { } target)
                return cellStart;

            CharacterHit hit = target.Text.GetCharacterHitFromDistance(local.X - target.X);
            return cellStart + Math.Clamp(hit.FirstCharacterIndex + hit.TrailingLength, 0, CellLength(line, cell));
        }

        internal void BeginSelection(Point point, bool extend)
        {
            if (HitTestPosition(point) is not { } position)
                return;
            if (!extend || !_selectionAnchor.HasValue)
                _selectionAnchor = position;
            _selectionActive = position;
            UpdateSelectionVisual();
        }

        internal void ExtendSelectionTo(Point point)
        {
            if (HitTestPosition(point) is not { } position)
                return;
            _selectionActive = position;
            UpdateSelectionVisual();
        }

        /// <summary>두 번 누르면 낱말(아이디는 대괄호 없이), 세 번 누르면 그 줄 전체를 선택한다.</summary>
        internal void SelectAt(Point point, bool wholeRow)
        {
            if (HitTestPosition(point) is not { } position)
                return;

            string text = RowText(_lines[position.Row]);
            int from = 0;
            int to = text.Length;
            if (!wholeRow)
            {
                from = to = position.Index;
                while (from > 0 && IsWordChar(text[from - 1]))
                    from--;
                while (to < text.Length && IsWordChar(text[to]))
                    to++;
            }
            _selectionAnchor = new TextPosition(position.Row, from);
            _selectionActive = new TextPosition(position.Row, to);
            UpdateSelectionVisual();
        }

        private static bool IsWordChar(char c) => !char.IsWhiteSpace(c) && !WordBreakers.Contains(c);

        private void StopSelecting()
        {
            _isSelecting = false;
            _dragScrollTimer.Stop();
        }

        private void OnDragScrollTick(object? sender, EventArgs e)
        {
            if (!_isSelecting || Mouse.LeftButton != MouseButtonState.Pressed)
            {
                StopSelecting();
                return;
            }

            AutoScrollSelection(Mouse.GetPosition(this));
        }

        /// <summary>끌어서 선택하는 중 마우스가 위 · 아래로 나가 있으면 그쪽으로 넘기고 선택 끝도 따라 옮긴다. 멀리 끌수록 빨리 넘긴다.</summary>
        internal void AutoScrollSelection(Point point)
        {
            double distance = point.Y < 0 ? point.Y : point.Y > ActualHeight ? point.Y - ActualHeight : 0;
            if (distance == 0)
                return;
            ScrollBy(Math.Sign(distance) * Math.Min(120, 8 + Math.Abs(distance) * 0.5));
            ExtendSelectionTo(point);
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Focus();
            Point point = e.GetPosition(this);
            if (e.ClickCount >= 2)
            {
                SelectAt(point, wholeRow: e.ClickCount >= 3);
                StopSelecting();
            }
            else
            {
                BeginSelection(point, extend: (Keyboard.Modifiers & ModifierKeys.Shift) != 0);
                _isSelecting = true;
                CaptureMouse();
                _dragScrollTimer.Start();
            }
            e.Handled = true;
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (_isSelecting && e.LeftButton == MouseButtonState.Pressed)
                ExtendSelectionTo(e.GetPosition(this));
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            if (!_isSelecting)
                return;
            StopSelecting();
            ReleaseMouseCapture();
            e.Handled = true;
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            StopSelecting();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            bool control = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            switch (e.Key)
            {
                case Key.C or Key.Insert when control: CopySelection(); break;
                case Key.A when control: SelectAll(); break;
                case Key.Up: LineUp(); break;
                case Key.Down: LineDown(); break;
                case Key.PageUp: PageUp(); break;
                case Key.PageDown: PageDown(); break;
                case Key.Home: SetVerticalOffset(0); break;
                case Key.End: SetVerticalOffset(double.PositiveInfinity); break;
                default: return;
            }
            e.Handled = true;
        }
    }
}
