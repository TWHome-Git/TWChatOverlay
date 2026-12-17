using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Input;
using TWChatOverlay.Services;
using TWChatOverlay.Models;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// 메모 편집 창. 서식 있는 글 상자(RichTextBox)라 고른 글자에 글꼴 · 크기 · 굵게 · 기울임 · 글자색을 준다.
    /// 저장 · 복원 · 글만 보기 그리기는 <see cref="MemoRichText"/>.
    /// </summary>
    public partial class MemoOverlayWindow : OverlayWindowBase
    {
        private static readonly double[] FontSizes = { 10, 11, 12, 13, 14, 15, 16, 18, 20, 22, 24, 28, 32, 36, 40, 48 };
        private const double MinFontSize = 6;
        private const double MaxFontSize = 96;

        private MemoTextOnlyWindow? _textOnly;
        private bool _isOverlayMode;
        private ChatSettings? _settings;
        private bool _isStateReady;
        private bool _isApplyingLoadedState;
        private bool _refreshingToolbar;
        // 글꼴 칸 맨 위 '기본 글꼴' (창의 앱 글꼴). 앱 글꼴은 창이 뜬 뒤 정해지므로 Loaded 에서 만든다
        private MemoFontChoice? _defaultFontChoice;
        private readonly bool _restoreSavedMode;
        // 글 전용 창은 편집 창의 글 상자 자리에 뜬다. 그 차이(편집 창 기준)를 기억해 두고 위치는 늘 편집 창 기준으로 저장한다.
        private Vector _textOnlyOffset;
        public event EventHandler? EditorModeChanged;

        /// <param name="restoreSavedMode">true면 앱 시작 복원 — 마지막으로 쓰던 모드(글만 보기/편집)로 띄운다. 메뉴로 열면 편집 모드.</param>
        public MemoOverlayWindow(ChatSettings? sharedSettings = null, bool restoreSavedMode = false)
        {
            InitializeComponent();
            _settings = sharedSettings;
            _restoreSavedMode = restoreSavedMode;
            Loaded += MemoOverlayWindow_Loaded;
            Closing += MemoOverlayWindow_Closing;
            MemoTextBox.TextChanged += MemoTextBox_TextChanged;
            MemoTextBox.SelectionChanged += MemoTextBox_SelectionChanged;
            DataObject.AddPastingHandler(MemoTextBox, MemoTextBox_Pasting);
            Application.Current.Exit += Current_Exit;
            Closed += MemoOverlayWindow_Closed;
            foreach (double size in FontSizes)
                FontSizeCombo.Items.Add(size.ToString(CultureInfo.InvariantCulture));
            BuildColorButtons();
        }

        // 메모 창은 잠금 모드와 무관하게 항상 이동 가능. 위치는 베이스 경로(PersistBounds)로, 글·서식은 PersistState로 저장한다.
        protected override bool KeepBelowSettingsHost => false;
        protected override bool DragRequiresUnlock => false;
        protected override ChatSettings? ResolveSettings() => _settings ??= ResolveSharedSettings();

        /// <summary>
        /// 편집 창 자리를 저장한다. 글만 보기 중에도 숨은 편집 창이 글 전용 창을 따라 움직이므로 같은 값이다.
        /// (예전에는 모드에 따라 글 전용 창 자리를 저장해, 다음에 편집 창이 그 자리에 뜨며 제목줄 높이만큼씩 밀렸다.)
        /// </summary>
        protected override bool PersistBounds(ChatSettings settings)
        {
            if (!_isStateReady || _isApplyingLoadedState)
                return false;

            settings.MemoOverlayWindowLeft = Left;
            settings.MemoOverlayWindowTop = Top;
            return true;
        }

        protected override (double? Left, double? Top, double? Width, double? Height)? StoredBounds(ChatSettings settings)
            => (settings.MemoOverlayWindowLeft, settings.MemoOverlayWindowTop, null, null);

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
            => TryBeginDrag(e);

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            try { _textOnly?.Close(); } catch { }
            Close();
        }

        /// <summary>
        /// 설정에 저장된 위치로 옮긴다 (복원 경로). 글만 보기 모드면 글 전용 창도 편집 창 기준 같은 차이만큼 옮긴다.
        /// </summary>
        public override void ApplyStoredBounds(ChatSettings? settings = null)
        {
            settings ??= ResolveSettings();
            if (settings == null)
                return;

            base.ApplyStoredBounds(settings);

            if (_isOverlayMode && _textOnly?.IsVisible == true)
            {
                _textOnly.Left = Left + _textOnlyOffset.X;
                _textOnly.Top = Top + _textOnlyOffset.Y;
            }
        }

        private void MemoOverlayWindow_Loaded(object sender, RoutedEventArgs e)
        {
            _isApplyingLoadedState = true;
            _settings ??= ResolveSharedSettings();
            ApplyStoredBounds(_settings);
            BuildFontChoices();
            LoadDocument(_settings);
            OpacitySlider.Value = _settings.MemoOverlayBackgroundOpacity;
            _isOverlayMode = false;
            ShowEditorMode();
            RefreshToolbar();

            _isApplyingLoadedState = false;
            _isStateReady = true;
            _settings.MemoOverlayIsOpen = true;
            EditorModeChanged?.Invoke(this, EventArgs.Empty);

            // 시작 복원: 글만 보기로 끝냈으면 글 상자 배치가 끝난 뒤 글 전용 창으로 바꾼다
            if (_restoreSavedMode && _settings.MemoOverlayTextOnlyMode)
            {
                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (IsLoaded && !_isOverlayMode)
                        OverlayMode_Click(this, new RoutedEventArgs());
                }), System.Windows.Threading.DispatcherPriority.Loaded);
            }
        }

        /// <summary>
        /// 설정의 메모를 편집 창에 넣는다. 서식 있는 메모가 없으면(예전 판 메모) 예전 창 전체 서식(크기 · 굵게 · 기울임 · 색상)을 글자마다 넣고
        /// 글 안의 [색]…[/] 표기는 실제 색으로 바꾼다. 새로 칠 글자의 기본 서식도 그 값이다.
        /// </summary>
        private void LoadDocument(ChatSettings settings)
        {
            double fontSize = settings.MemoOverlayFontSize <= 0 ? 20.0 : settings.MemoOverlayFontSize;
            Brush foreground = ColorOfKey(settings.MemoOverlayColorKey);
            FontWeight weight = settings.MemoOverlayBold ? FontWeights.Bold : FontWeights.Normal;
            FontStyle style = settings.MemoOverlayItalic ? FontStyles.Italic : FontStyles.Normal;

            MemoTextBox.FontSize = fontSize;
            MemoTextBox.Foreground = foreground;
            MemoTextBox.FontWeight = weight;
            MemoTextBox.FontStyle = style;
            MemoRichText.Load(MemoTextBox.Document, settings.MemoOverlayRichText, settings.MemoOverlayText, foreground, fontSize, weight, style, DefaultFamilySource);
            MemoTextBox.CaretPosition = MemoTextBox.Document.ContentEnd;
        }

        private void MemoOverlayWindow_Closing(object? sender, System.ComponentModel.CancelEventArgs e)
        {
            // 사용자가 닫은 것만 '꺼짐'으로 남긴다. 앱 종료로 닫히면 열린 상태 그대로 두어 다음 실행 때 다시 뜬다.
            if (_isStateReady && _settings != null && !AppServices.Get<ChatWindowHub>().IsShuttingDown)
                _settings.MemoOverlayIsOpen = false;
            PersistState(immediate: true);
        }
        private void MemoOverlayWindow_Closed(object? sender, EventArgs e)
        {
            try { Application.Current.Exit -= Current_Exit; } catch { }
            try { MemoTextBox.TextChanged -= MemoTextBox_TextChanged; } catch { }
            try { MemoTextBox.SelectionChanged -= MemoTextBox_SelectionChanged; } catch { }
            try { DataObject.RemovePastingHandler(MemoTextBox, MemoTextBox_Pasting); } catch { }
            try { Loaded -= MemoOverlayWindow_Loaded; } catch { }
            try { Closing -= MemoOverlayWindow_Closing; } catch { }
            try { Closed -= MemoOverlayWindow_Closed; } catch { }
        }
        private void Current_Exit(object? sender, ExitEventArgs e) => PersistState(immediate: true);

        private void MemoTextBox_TextChanged(object sender, TextChangedEventArgs e) => PersistState();

        private void MemoTextBox_SelectionChanged(object sender, RoutedEventArgs e) => RefreshToolbar();

        /// <summary>
        /// 붙여넣기는 글만 받는다 — 웹 · 워드에서 가져온 그림 · 표 · 글꼴이 메모 설정에 그대로 쌓이지 않게. 붙인 글은 그 자리의 서식을 따른다.
        /// </summary>
        private void MemoTextBox_Pasting(object sender, DataObjectPastingEventArgs e)
        {
            string? text = e.SourceDataObject.GetDataPresent(DataFormats.UnicodeText, true)
                ? e.SourceDataObject.GetData(DataFormats.UnicodeText, true) as string
                : null;
            e.CancelCommand();
            if (string.IsNullOrEmpty(text))
                return;

            TextSelection selection = MemoTextBox.Selection;
            selection.Text = text.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
            MemoTextBox.CaretPosition = selection.End;
        }

        private void OpacitySlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
        {
            _textOnly?.SetBackgroundOpacity(e.NewValue);
            PersistState();
        }

        private void OverlayMode_Click(object sender, RoutedEventArgs e)
        {
            if (_isApplyingLoadedState)
                return;

            if (_isOverlayMode)
            {
                _textOnly?.Hide();
                Show();
                Activate();
                _isOverlayMode = false;
                BtnOverlayMode.Content = "오버레이 모드";
                PersistState();
                EditorModeChanged?.Invoke(this, EventArgs.Empty);
            }
            else
            {
                ShowTextOnly();
                _isOverlayMode = true;
                BtnOverlayMode.Content = "편집 모드";
                PersistState();
                EditorModeChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        private void ShowTextOnly()
        {
            if (_textOnly == null || !_textOnly.IsLoaded)
            {
                _textOnly = new MemoTextOnlyWindow();
                _textOnly.LocationChanged += (_, _) =>
                {
                    // 숨은 편집 창이 같은 차이를 두고 따라가면 베이스의 LocationChanged 저장 경로가 편집 창 자리를 저장한다
                    if (_isOverlayMode && _textOnly?.IsVisible == true)
                    {
                        Left = _textOnly.Left - _textOnlyOffset.X;
                        Top = _textOnly.Top - _textOnlyOffset.Y;
                    }
                };
                _textOnly.Closed += (_, _) =>
                {
                    if (_isOverlayMode)
                        PersistState();

                    _textOnly = null;
                };
            }

            if (MemoTextBox == null)
                return;

            _textOnly.SetDocument(MemoTextBox.Document);
            _textOnly.SetBackgroundOpacity(OpacitySlider?.Value ?? 0);

            Point devicePoint = MemoTextBox.PointToScreen(new Point(0, 0));
            Matrix toDip = Matrix.Identity;
            if (PresentationSource.FromVisual(this)?.CompositionTarget is CompositionTarget target)
                toDip = target.TransformFromDevice;
            Point dipPoint = toDip.Transform(devicePoint);
            _textOnlyOffset = new Vector(dipPoint.X - Left, dipPoint.Y - Top);

            _textOnly.Left = dipPoint.X;
            _textOnly.Top = dipPoint.Y;
            _textOnly.Width = MemoTextBox.ActualWidth;
            _textOnly.Height = MemoTextBox.ActualHeight;
            _textOnly.Topmost = false;
            _textOnly.Topmost = true;
            _textOnly.Show();
            Hide();
        }

        public void ShowEditorMode()
        {
            _textOnly?.Hide();
            Show();
            Activate();
            _isOverlayMode = false;
            if (BtnOverlayMode != null)
                BtnOverlayMode.Content = "오버레이 모드";
            EditorModeChanged?.Invoke(this, EventArgs.Empty);
        }

        public bool IsEditorModeVisible => IsVisible && !_isOverlayMode;
        public bool IsOverlayMode => _isOverlayMode;

        public void ToggleModeFromMenu()
        {
            if (_isApplyingLoadedState)
                return;
            OverlayMode_Click(this, new RoutedEventArgs());
        }

        /// <summary>
        /// 메모 상태를 설정에 반영한다. 글자 입력·드래그처럼 잦은 변경은 지연 저장으로 모으고,
        /// 창 닫기·앱 종료처럼 마지막 기회인 경로만 <paramref name="immediate"/>로 즉시 저장한다.
        /// 서식 있는 글(RichText)과 같은 내용의 글(Text)을 함께 남긴다. 예전 창 전체 서식 값(크기 · 굵게 · 기울임 · 색상)은 예전 메모를 읽을 때만 쓰므로 건드리지 않는다.
        /// </summary>
        private void PersistState(bool immediate = false)
        {
            if (!_isStateReady || _isApplyingLoadedState)
                return;

            _settings ??= ResolveSharedSettings();
            if (_settings == null || MemoTextBox == null)
                return;

            PersistBounds(_settings); // 위치는 베이스 경로와 같은 규칙으로 (즉시 저장 때 최신 자리가 함께 가도록)
            _settings.MemoOverlayText = MemoRichText.PlainText(MemoTextBox.Document);
            string rich = MemoRichText.Save(MemoTextBox.Document, DefaultFamilySource);
            if (rich.Length > 0)
                _settings.MemoOverlayRichText = rich;
            _settings.MemoOverlayTextOnlyMode = _isOverlayMode;
            _settings.MemoOverlayBackgroundOpacity = OpacitySlider?.Value ?? 0;
            if (immediate)
                ConfigService.Save(_settings);
            else
                ConfigService.SaveDeferred(_settings);
        }

        private static ChatSettings ResolveSharedSettings() => AppServices.Get<ChatSettings>();

        #region 서식 도구줄 (워드처럼: 고른 글자, 고른 것이 없으면 이제 칠 글자)

        /// <summary>글자색 줄: 색마다 작은 칸. 누르면 고른 글자의 색을 바꾼다.</summary>
        private void BuildColorButtons()
        {
            foreach (var (name, color) in MemoColorMarkup.Palette)
            {
                var swatch = new Border
                {
                    Width = 18,
                    Height = 18,
                    Margin = new Thickness(0, 0, 5, 0),
                    CornerRadius = new CornerRadius(4),
                    BorderThickness = new Thickness(1),
                    BorderBrush = Brushes.Transparent,
                    Background = MemoColorMarkup.BrushOf(name),
                    Cursor = Cursors.Hand,
                    ToolTip = name + $" (#{color.R:X2}{color.G:X2}{color.B:X2})",
                };
                Brush brush = MemoColorMarkup.BrushOf(name);
                // Border 는 포커스를 가져가지 않아 글 상자의 고른 범위가 그대로 남는다
                swatch.MouseLeftButtonUp += (_, e) => { ApplyToSelection(TextElement.ForegroundProperty, brush); e.Handled = true; };
                ColorTagPanel.Children.Add(swatch);
            }
        }

        /// <summary>창의 앱 글꼴 이름 — 이 값의 글꼴은 저장하지 않는다 (<see cref="MemoRichText.Save"/>).</summary>
        private string? DefaultFamilySource => MemoTextBox?.FontFamily?.Source;

        /// <summary>글꼴 칸: '기본 글꼴' + 앱 글꼴 + 이 PC 에 깔린 글꼴 (한글 이름 글꼴이 위). 칸에 적으면 이름 앞부분으로 찾아 준다.</summary>
        private void BuildFontChoices()
        {
            _defaultFontChoice = new MemoFontChoice("기본 글꼴", MemoTextBox.FontFamily, null);
            var items = new List<MemoFontChoice> { _defaultFontChoice };
            items.AddRange(MemoRichText.ChoosableFonts); // 앱 글꼴(쿠키런 · 프리텐다드 …) → 이 PC 글꼴
            FontFamilyCombo.ItemsSource = items;
        }

        private void FontFamilyCombo_DropDownClosed(object? sender, EventArgs e)
        {
            if (!_refreshingToolbar && FontFamilyCombo.SelectedItem is MemoFontChoice choice)
                ApplyFontFamily(choice);
        }

        private void FontFamilyCombo_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
                return;
            ApplyFontFamilyText(FontFamilyCombo.Text);
            e.Handled = true;
        }

        private void FontFamilyCombo_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            if (!_refreshingToolbar && e.NewFocus == MemoTextBox)
                ApplyFontFamilyText(FontFamilyCombo.Text);
        }

        /// <summary>칸에 적은 이름 → 글꼴: 같은 이름(영문 · 한글) → 그 이름으로 시작 → 그 이름을 포함 순. 못 찾으면 칸을 되돌린다.</summary>
        private void ApplyFontFamilyText(string? text)
        {
            text = text?.Trim();
            if (string.IsNullOrEmpty(text) || FontFamilyCombo.ItemsSource is not IEnumerable<MemoFontChoice> items)
            {
                RefreshToolbar();
                return;
            }
            MemoFontChoice? choice = items.FirstOrDefault(c => c.Matches(text))
                ?? items.FirstOrDefault(c => c.Display.StartsWith(text, StringComparison.OrdinalIgnoreCase) || c.Names.Any(n => n.StartsWith(text, StringComparison.OrdinalIgnoreCase)))
                ?? items.FirstOrDefault(c => c.Display.Contains(text, StringComparison.OrdinalIgnoreCase) || c.Names.Any(n => n.Contains(text, StringComparison.OrdinalIgnoreCase)));
            if (choice == null)
            {
                RefreshToolbar();
                return;
            }
            ApplyFontFamily(choice);
        }

        private void ApplyFontFamily(MemoFontChoice choice)
        {
            if (FontChoiceOf(MemoTextBox.Selection.GetPropertyValue(TextElement.FontFamilyProperty)) == choice)
            {
                RefreshToolbar();
                return;
            }
            // '기본 글꼴'은 창 글꼴 값을 넣는다 — 저장할 때 빠져 다시 창 글꼴을 따른다
            // 앱 글꼴은 Font 폴더 위치가 붙은 글꼴 그대로 넣어야 그 글꼴이 나온다 (이름만으로는 못 연다)
            ApplyToSelection(TextElement.FontFamilyProperty, choice.Source == null ? MemoTextBox.FontFamily : choice.Family);
        }

        /// <summary>고른 글자의 글꼴 값 → 글꼴 칸 항목. 창 글꼴 · 목록에 없는 글꼴은 '기본 글꼴', 섞여 있으면 null.</summary>
        private MemoFontChoice? FontChoiceOf(object value)
        {
            if (value is not FontFamily family)
                return null;
            if (string.Equals(family.Source, DefaultFamilySource, StringComparison.Ordinal))
                return _defaultFontChoice;
            return MemoRichText.FindChoice(family.Source) ?? _defaultFontChoice;
        }

        private void ApplyToSelection(DependencyProperty property, object value)
        {
            MemoTextBox.Selection.ApplyPropertyValue(property, value);
            MemoTextBox.Focus();
            RefreshToolbar();
            PersistState();
        }

        private void BtnBold_Click(object sender, RoutedEventArgs e)
        {
            EditingCommands.ToggleBold.Execute(null, MemoTextBox);
            MemoTextBox.Focus();
            RefreshToolbar();
            PersistState();
        }

        private void BtnItalic_Click(object sender, RoutedEventArgs e)
        {
            EditingCommands.ToggleItalic.Execute(null, MemoTextBox);
            MemoTextBox.Focus();
            RefreshToolbar();
            PersistState();
        }

        private void FontSizeCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_refreshingToolbar || FontSizeCombo.SelectedItem is not string text)
                return;
            ApplyFontSize(text);
        }

        private void FontSizeCombo_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
                return;
            ApplyFontSize(FontSizeCombo.Text);
            e.Handled = true;
        }

        private void FontSizeCombo_LostKeyboardFocus(object sender, KeyboardFocusChangedEventArgs e)
        {
            // 칸에 적고 Enter 없이 글 상자로 돌아가도 적용 (고른 글자와 같은 값이면 아무것도 바꾸지 않는다)
            if (!_refreshingToolbar && e.NewFocus == MemoTextBox)
                ApplyFontSize(FontSizeCombo.Text);
        }

        private void ApplyFontSize(string text)
        {
            if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double size))
            {
                RefreshToolbar();
                return;
            }
            size = Math.Clamp(size, MinFontSize, MaxFontSize);
            if (MemoTextBox.Selection.GetPropertyValue(TextElement.FontSizeProperty) is double current && Math.Abs(current - size) < 0.01)
                return;
            ApplyToSelection(TextElement.FontSizeProperty, size);
        }

        /// <summary>고른 글자의 서식을 도구줄에 보인다 (섞여 있으면 크기 칸은 비움).</summary>
        private void RefreshToolbar()
        {
            if (MemoTextBox == null || FontSizeCombo == null || FontFamilyCombo == null)
                return;
            _refreshingToolbar = true;
            try
            {
                TextSelection selection = MemoTextBox.Selection;
                MemoFontChoice? font = FontChoiceOf(selection.GetPropertyValue(TextElement.FontFamilyProperty));
                FontFamilyCombo.SelectedItem = font;
                if (font == null)
                    FontFamilyCombo.Text = string.Empty;
                object size = selection.GetPropertyValue(TextElement.FontSizeProperty);
                FontSizeCombo.SelectedItem = null;
                FontSizeCombo.Text = size is double d ? Math.Round(d, 1).ToString(CultureInfo.InvariantCulture) : string.Empty;
                BtnBold.IsChecked = selection.GetPropertyValue(TextElement.FontWeightProperty) is FontWeight w && w.ToOpenTypeWeight() >= FontWeights.SemiBold.ToOpenTypeWeight();
                BtnItalic.IsChecked = selection.GetPropertyValue(TextElement.FontStyleProperty) is FontStyle s && s != FontStyles.Normal;
                CurrentColorSwatch.Background = selection.GetPropertyValue(TextElement.ForegroundProperty) as Brush ?? Brushes.Transparent;
            }
            finally
            {
                _refreshingToolbar = false;
            }
        }

        /// <summary>예전 판 메모의 창 전체 색상 값 → 붓 (예전 메모를 읽을 때만 쓴다).</summary>
        private static Brush ColorOfKey(string? key) => key switch
        {
            "Yellow" => Brushes.Gold,
            "Cyan" => Brushes.DeepSkyBlue,
            "Pink" => Brushes.HotPink,
            "Lime" => Brushes.LimeGreen,
            _ => Brushes.White
        };

        #endregion
    }
}
