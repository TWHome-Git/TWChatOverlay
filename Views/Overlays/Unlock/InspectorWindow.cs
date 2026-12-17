using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views.Unlock
{
    /// <summary>
    /// 선택된 창에 부착되는 편집 UI. 1px 이동 버튼이 창의 각 변 가운데(밖)에 붙고,
    /// 정보 패널(이름/좌표/가로·세로 입력)은 창 상단에 — 창이 화면 위쪽에 붙어 있으면
    /// 하단에 — 표시된다. 투명 영역 클릭은 아래(대상 창)로 통과한다.
    /// </summary>
    internal sealed class InspectorWindow : Window
    {
        private Window? _target;
        private readonly Canvas _canvas;
        private readonly Border _panel;
        private readonly RepeatButton _btnUp;
        private readonly RepeatButton _btnDown;
        private readonly RepeatButton _btnLeft;
        private readonly RepeatButton _btnRight;
        private readonly TextBox _widthBox;
        private readonly TextBox _heightBox;
        private readonly TextBox _xBox;
        private readonly TextBox _yBox;
        private readonly Slider _opacitySlider;
        private readonly TextBlock _opacityText;
        private bool _suppressOpacityEvent;
        private readonly DockPanel _fontRow;
        private readonly Slider _fontSlider;
        private readonly TextBlock _fontText;
        private bool _suppressFontEvent;

        private const double SideZone = 34;   // 좌우 버튼이 차지하는 폭
        private const double VertZone = 180;  // 상하 버튼 + 정보 패널이 차지하는 높이
        private const double PanelWidth = 248;
        private const double ButtonW = 26;
        private const double ButtonH = 24;
        private const double Gap = 6;

        public InspectorWindow()
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            AltTabVisibility.Hide(this);
            ShowActivated = false;
            Topmost = true;
            ResizeMode = ResizeMode.NoResize;

            _widthBox = CreateNumberBox(ApplySizeFromBoxes);
            _heightBox = CreateNumberBox(ApplySizeFromBoxes);
            _xBox = CreateNumberBox(ApplyPositionFromBoxes);
            _yBox = CreateNumberBox(ApplyPositionFromBoxes);

            var fieldPanel = new UniformGrid { Columns = 2, Margin = new Thickness(-3, -3, -3, 0) };
            fieldPanel.Children.Add(CreateField("가로", _widthBox));
            fieldPanel.Children.Add(CreateField("세로", _heightBox));
            fieldPanel.Children.Add(CreateField("X", _xBox));
            fieldPanel.Children.Add(CreateField("Y", _yBox));

            (_opacitySlider, _opacityText) = CreateSlider(10, 100, 100, "100%");
            _opacitySlider.ValueChanged += (_, e) =>
            {
                _opacityText.Text = $"{(int)Math.Round(e.NewValue)}%";
                if (_suppressOpacityEvent) return;
                AppServices.Get<UiLockService>().SetSelectedOpacity(e.NewValue);
            };

            // 글자 크기는 지원하는 창에서만 보인다
            (_fontSlider, _fontText) = CreateSlider(10, 40, 16, "16");
            _fontSlider.ValueChanged += (_, e) =>
            {
                _fontText.Text = $"{(int)Math.Round(e.NewValue)}";
                if (_suppressFontEvent) return;
                AppServices.Get<UiLockService>().SetSelectedFontSize(e.NewValue);
            };
            _fontRow = CreateSliderRow("폰트", _fontSlider, _fontText);

            var root = new StackPanel();
            root.Children.Add(fieldPanel);
            root.Children.Add(OverlayChrome.MakeDivider(new Thickness(0, 7, 0, 2)));
            root.Children.Add(CreateSliderRow("투명도", _opacitySlider, _opacityText));
            root.Children.Add(_fontRow);

            _panel = new Border
            {
                Width = PanelWidth,
                Padding = new Thickness(12, 11, 12, 8),
                CornerRadius = new CornerRadius(OverlayChrome.PanelRadius),
                BorderThickness = new Thickness(1),
                Child = root,
            }.Themed(Border.BackgroundProperty, UnlockWindowStyle.Panel).Themed(Border.BorderBrushProperty, UnlockWindowStyle.Border);

            _btnUp = CreateNudgeButton("\uE70E", 0, -1);
            _btnDown = CreateNudgeButton("\uE70D", 0, 1);
            _btnLeft = CreateNudgeButton("\uE76B", -1, 0);
            _btnRight = CreateNudgeButton("\uE76C", 1, 0);

            _canvas = new Canvas();
            _canvas.Children.Add(_btnUp);
            _canvas.Children.Add(_btnDown);
            _canvas.Children.Add(_btnLeft);
            _canvas.Children.Add(_btnRight);
            _canvas.Children.Add(_panel);
            Content = _canvas;

            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape) AppServices.Get<UiLockService>().Set(false);
            };
        }

        /// <summary>1px 이동 단추 모양: 둥근 어두운 칸, 마우스를 올리면 민트 테두리.</summary>
        private static readonly Lazy<ControlTemplate> NudgeTemplate = new(() =>
        {
            var face = new FrameworkElementFactory(typeof(Border), "Face");
            face.SetValue(Border.CornerRadiusProperty, new CornerRadius(5));
            face.SetValue(Border.BorderThicknessProperty, new Thickness(1));
            face.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            face.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
            var glyph = new FrameworkElementFactory(typeof(ContentPresenter));
            glyph.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            glyph.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            face.AppendChild(glyph);

            var template = new ControlTemplate(typeof(RepeatButton)) { VisualTree = face };
            var hover = new Trigger { Property = IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BorderBrushProperty, new DynamicResourceExtension(UnlockWindowStyle.Accent), "Face"));
            template.Triggers.Add(hover);
            template.Seal();
            return template;
        });

        private static RepeatButton CreateNudgeButton(string glyph, int dx, int dy)
        {
            var button = new RepeatButton
            {
                Content = glyph,
                Width = ButtonW,
                Height = ButtonH,
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 9,
                Cursor = Cursors.Hand,
                Focusable = false,
                Delay = 400,
                Interval = 45,
                Template = NudgeTemplate.Value,
                ToolTip = "1px 이동 (길게 누르면 반복)",
            }.Themed(ForegroundProperty, UnlockWindowStyle.Text)
             .Themed(BackgroundProperty, UnlockWindowStyle.Panel)
             .Themed(BorderBrushProperty, UnlockWindowStyle.Border);
            button.Click += (_, _) => AppServices.Get<UiLockService>().NudgeSelected(dx, dy);
            return button;
        }

        /// <summary>숫자 칸 하나: 이름은 왼쪽, 값은 오른쪽.</summary>
        private static Border CreateField(string label, TextBox box)
        {
            var name = new TextBlock { Text = label, FontSize = 12, VerticalAlignment = VerticalAlignment.Center }
                .Themed(TextBlock.ForegroundProperty, UnlockWindowStyle.SubText);
            var content = new DockPanel();
            DockPanel.SetDock(name, Dock.Left);
            content.Children.Add(name);
            content.Children.Add(box);

            var cell = new Border
            {
                Height = 28,
                Margin = new Thickness(3),
                Padding = new Thickness(8, 0, 4, 0),
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                Child = content,
            }.Themed(Border.BorderBrushProperty, UnlockWindowStyle.Border).Themed(Border.BackgroundProperty, UnlockWindowStyle.Field);
            box.GotKeyboardFocus += (_, _) => cell.Themed(Border.BorderBrushProperty, UnlockWindowStyle.Accent);
            box.LostKeyboardFocus += (_, _) => cell.Themed(Border.BorderBrushProperty, UnlockWindowStyle.Border);
            return cell;
        }

        private static (Slider Slider, TextBlock Value) CreateSlider(double minimum, double maximum, double value, string text)
        {
            var slider = new Slider
            {
                Minimum = minimum,
                Maximum = maximum,
                Value = value,
                TickFrequency = 1,
                IsSnapToTickEnabled = true,
                Focusable = false,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 8, 0),
            };
            slider.SetResourceReference(StyleProperty, "MintSliderStyle");
            var valueText = new TextBlock
            {
                Text = text,
                FontSize = 12,
                FontWeight = FontWeights.SemiBold,
                Width = 36,
                TextAlignment = TextAlignment.Right,
                VerticalAlignment = VerticalAlignment.Center,
            }.Themed(TextBlock.ForegroundProperty, UnlockWindowStyle.Accent);
            return (slider, valueText);
        }

        private static DockPanel CreateSliderRow(string label, Slider slider, TextBlock value)
        {
            var name = new TextBlock { Text = label, FontSize = 12, Width = 38, VerticalAlignment = VerticalAlignment.Center }
                .Themed(TextBlock.ForegroundProperty, UnlockWindowStyle.Label);
            var row = new DockPanel { Height = 24 };
            DockPanel.SetDock(name, Dock.Left);
            DockPanel.SetDock(value, Dock.Right);
            row.Children.Add(name);
            row.Children.Add(value);
            row.Children.Add(slider);
            return row;
        }

        private static TextBox CreateNumberBox(Action commit)
        {
            var box = new TextBox
            {
                FontSize = 12.5,
                TextAlignment = TextAlignment.Right,
                VerticalContentAlignment = VerticalAlignment.Center,
                Background = Brushes.Transparent,
                BorderThickness = new Thickness(0),
            }.Themed(ForegroundProperty, UnlockWindowStyle.Text).Themed(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, UnlockWindowStyle.Accent);
            box.KeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    commit();
                    e.Handled = true;
                }
            };
            box.LostFocus += (_, _) => commit();
            return box;
        }

        public void SetTarget(Window target)
        {
            _target = target;
            // SizeToContent 창은 내용이 크기를 결정하므로 수치 입력을 막는다
            bool canResize = target.SizeToContent == SizeToContent.Manual;
            _widthBox.IsEnabled = canResize;
            _heightBox.IsEnabled = canResize;
            double fieldOpacity = canResize ? 1.0 : 0.45;
            _widthBox.Opacity = fieldOpacity;
            _heightBox.Opacity = fieldOpacity;

            SyncOpacitySlider(target);
            SyncFontSlider();
            RefreshValues();
        }

        private void SyncFontSlider()
        {
            double? size = AppServices.Get<UiLockService>().GetSelectedFontSize();
            _fontRow.Visibility = size.HasValue ? Visibility.Visible : Visibility.Collapsed;
            if (!size.HasValue) return;

            _suppressFontEvent = true;
            try
            {
                _fontSlider.Value = Math.Max(10, Math.Min(40, Math.Round(size.Value)));
                _fontText.Text = $"{(int)Math.Round(size.Value)}";
            }
            finally
            {
                _suppressFontEvent = false;
            }
        }

        private void SyncOpacitySlider(Window target)
        {
            _suppressOpacityEvent = true;
            try
            {
                double percent = Math.Max(10, Math.Min(100, Math.Round(target.Opacity * 100)));
                _opacitySlider.Value = percent;
                _opacityText.Text = $"{(int)percent}%";
            }
            finally
            {
                _suppressOpacityEvent = false;
            }
        }

        public void RefreshValues()
        {
            var target = _target;
            if (target == null) return;

            try
            {
                if (!_xBox.IsKeyboardFocused)
                    _xBox.Text = ((int)Math.Round(target.Left)).ToString();
                if (!_yBox.IsKeyboardFocused)
                    _yBox.Text = ((int)Math.Round(target.Top)).ToString();
                if (!_widthBox.IsKeyboardFocused)
                    _widthBox.Text = ((int)Math.Round(target.ActualWidth)).ToString();
                if (!_heightBox.IsKeyboardFocused)
                    _heightBox.Text = ((int)Math.Round(target.ActualHeight)).ToString();

                RefreshLayout(target);
            }
            catch { }
        }

        /// <summary>대상 창의 위치·크기에 맞춰 이 창을 감싸도록 재배치한다.</summary>
        private void RefreshLayout(Window target)
        {
            double tw = Math.Max(16, target.ActualWidth);
            double th = Math.Max(16, target.ActualHeight);

            // 대상 창이 정보 패널보다 좁으면 인스펙터 창을 좌우로 더 넓혀 패널이 잘리지 않게 한다
            double extra = Math.Max(0, (PanelWidth + 8 - (tw + SideZone * 2)) / 2);
            double originX = SideZone + extra;

            Left = target.Left - originX;
            Top = target.Top - VertZone;
            Width = tw + originX * 2;
            Height = th + VertZone * 2;

            // 상하좌우 버튼: 각 변의 가운데, 창 바깥쪽에 붙인다
            Canvas.SetLeft(_btnLeft, originX - ButtonW - 4);
            Canvas.SetTop(_btnLeft, VertZone + th / 2 - ButtonH / 2);
            Canvas.SetLeft(_btnRight, originX + tw + 4);
            Canvas.SetTop(_btnRight, VertZone + th / 2 - ButtonH / 2);
            Canvas.SetLeft(_btnUp, originX + tw / 2 - ButtonW / 2);
            Canvas.SetTop(_btnUp, VertZone - ButtonH - 4);
            Canvas.SetLeft(_btnDown, originX + tw / 2 - ButtonW / 2);
            Canvas.SetTop(_btnDown, VertZone + th + 4);

            // 정보 패널: 기본은 창 상단(위 버튼 위), 화면 위쪽에 붙어 있으면 하단(아래 버튼 밑)
            double panelHeight = _panel.ActualHeight > 0 ? _panel.ActualHeight : 140;
            bool showBelow = target.Top - (ButtonH + Gap * 2 + panelHeight) < SystemParameters.VirtualScreenTop + 4;

            double panelLeft = originX + tw / 2 - PanelWidth / 2;
            panelLeft = Math.Max(2, Math.Min(Width - PanelWidth - 2, panelLeft));
            Canvas.SetLeft(_panel, panelLeft);
            Canvas.SetTop(_panel, showBelow
                ? VertZone + th + 4 + ButtonH + Gap
                : VertZone - ButtonH - 4 - Gap - panelHeight);
        }

        /// <summary>다른 창이 덮었을 때 밖에서 다시 맨 위로 올린다 (UiLockService.ReassertZOrder).</summary>
        public void BringToFront()
        {
            if (IsVisible)
                RaiseToTop();
        }

        /// <summary>
        /// 다른 오버레이 창들이 Topmost 밴드 최상단으로 끼어들어도
        /// 인스펙터(좌표·크기 패널)는 항상 그 위에 보이도록 재삽입한다.
        /// </summary>
        private void RaiseToTop()
        {
            try
            {
                var handle = new WindowInteropHelper(this).Handle;
                if (handle == IntPtr.Zero)
                    return;

                NativeMethods.SetWindowPos(handle, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
                    NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            }
            catch { }
        }

        private void ApplyPositionFromBoxes()
        {
            var target = _target;
            if (target == null) return;

            double? left = double.TryParse(_xBox.Text, out double x) ? x : null;
            double? top = double.TryParse(_yBox.Text, out double y) ? y : null;
            if (left == null && top == null)
            {
                RefreshValues();
                return;
            }

            AppServices.Get<UiLockService>().MoveSelected(left, top);

            // 화면 밖으로 나가지 않게 보정될 수 있으므로 실제 값으로 되돌려 보여준다
            _xBox.Text = ((int)Math.Round(target.Left)).ToString();
            _yBox.Text = ((int)Math.Round(target.Top)).ToString();
            RefreshValues();
        }

        private void ApplySizeFromBoxes()
        {
            if (_target == null || !_widthBox.IsEnabled) return;

            double? width = double.TryParse(_widthBox.Text, out double w) ? w : null;
            double? height = double.TryParse(_heightBox.Text, out double h) ? h : null;
            if (width == null && height == null)
            {
                RefreshValues();
                return;
            }

            AppServices.Get<UiLockService>().ResizeSelected(width, height);
            RefreshValues();
        }

    }
}
