using System;
using System.Windows;
using System.Windows.Input;
using TWChatOverlay.Models;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    public partial class ExperienceAlertWindow : OverlayWindowBase
    {
        private ChatSettings _settings;

        public ExperienceAlertWindow(ChatSettings settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            InitializeComponent();
            MessageTextBlock.FontSize = _settings.ExperienceAlertFontSize;
        }

        protected override bool UseToolWindowStyle => true;
        protected override ChatSettings? ResolveSettings() => _settings;
        // 자리는 알림 스택이 정한다. 스택이 준 좌표가 설정(분리 모드의 앵커)에 되쓰이면 다음 배치 때 전체가 밀리므로
        // 잠금 해제 드래그(TryBeginDrag)로 옮긴 자리만 저장한다.
        protected override bool PersistBoundsOnChange => false;
        protected override bool PersistBoundsOnClose => false;

        public void SetSettings(ChatSettings settings)
        {
            _settings = settings ?? throw new ArgumentNullException(nameof(settings));
            MessageTextBlock.FontSize = _settings.ExperienceAlertFontSize;
        }

        public void SetMessage(string message)
        {
            MessageTextBlock.Text = message;
        }

        /// <summary>잠금 해제 인스펙터에서 폰트 크기 변경 시 즉시 반영.</summary>
        public void SetFontSize(double size)
        {
            MessageTextBlock.FontSize = size;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        /// <summary>[수정]: 설정 화면에 가지 않고 저장된 누적 경험치를 바로 고치는 작은 창.</summary>
        private void EditButton_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                decimal currentEok = 0m;
                if (AppServices.Get<ExperienceAlertWindowService>().TryGetStateSnapshot(_settings, out var snapshot))
                    currentEok = snapshot.TotalExp / 100_000_000m;

                var dialog = new ExpEditDialog(currentEok, _settings.EnableExperienceLimitAlert)
                {
                    Owner = this,
                    Left = Left,
                    Top = Top + ActualHeight + 6,
                };
                if (dialog.ShowDialog() != true)
                    return;

                _settings.EnableExperienceLimitAlert = dialog.ResultAlertEnabled;

                long totalExp = dialog.ResultTotalExp;

                // 설정의 '현재 누적 경험치(억)' [적용]과 동일한 반영 경로
                _settings.ExperienceLimitTotalExp = totalExp;
                _settings.ExperienceLimitStateInitialized = true;
                ConfigService.Save(_settings);
                AppServices.Get<ExperienceAlertWindowService>().ApplyStateSnapshot(new ExperienceAlertStateSnapshot { TotalExp = totalExp });
                ExperienceWeeklyRefreshService.MarkCurrentWeekRefreshed(_settings, DateTime.Now);
                AppLogger.Info($"Applied manual total exp from alert-window edit. Eok={dialog.ResultEokValue:0.##}, TotalExp={totalExp:N0}");

                SetMessage($"{dialog.ResultEokValue:0.##}억");
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to edit accumulated exp from alert window.", ex);
            }
        }

        /// <summary>누적 알림 ON/OFF + 누적 경험치(억) 입력 대화 창. Enter = 적용, Esc = 취소.</summary>
        private sealed class ExpEditDialog : Window
        {
            public long ResultTotalExp { get; private set; }
            public decimal ResultEokValue { get; private set; }
            public bool ResultAlertEnabled { get; private set; }

            private readonly System.Windows.Controls.TextBox _input;
            private readonly System.Windows.Controls.CheckBox _alertToggle;

            public ExpEditDialog(decimal currentEok, bool alertEnabled)
            {
                WindowFontService.Apply(this);

                // 설정 > 경험치 추적 > 경험치 누적 알림과 같은 값
                _alertToggle = new System.Windows.Controls.CheckBox { IsChecked = alertEnabled, VerticalAlignment = VerticalAlignment.Center };
                _alertToggle.SetResourceReference(StyleProperty, "ToggleSwitchCheckBoxStyle");

                _input = DialogFrame.MakeInput(currentEok.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                _input.Width = 96;
                _input.TextAlignment = TextAlignment.Right;
                // 숫자와 소수점 하나만 허용 (예: 151.5)
                _input.PreviewTextInput += (_, args) =>
                    args.Handled = !(long.TryParse(args.Text, out long _)
                                     || (args.Text == "." && !_input.Text.Contains('.')));

                var valuePanel = new System.Windows.Controls.StackPanel { Orientation = System.Windows.Controls.Orientation.Horizontal };
                valuePanel.Children.Add(_input);
                valuePanel.Children.Add(MakeLabel("억", new Thickness(6, 0, 0, 0)));

                var body = new System.Windows.Controls.StackPanel { Margin = new Thickness(0, 12, 0, 0) };
                body.Children.Add(MakeRow("누적 알림", _alertToggle, 0));
                body.Children.Add(MakeRow("누적 경험치", valuePanel, 8));

                DialogFrame.Apply(this, DialogFrame.MakeTitle("경험치 누적 알림 설정"), body, 300,
                    DialogFrame.MakeButton("취소", DialogButtonKind.Cancel, () => { DialogResult = false; Close(); }),
                    DialogFrame.MakeButton("적용", DialogButtonKind.Primary, TryAccept));

                Loaded += (_, _) => { _input.Focus(); _input.SelectAll(); };
                PreviewKeyDown += (_, args) =>
                {
                    if (args.Key == Key.Enter) { TryAccept(); args.Handled = true; }
                    else if (args.Key == Key.Escape) { DialogResult = false; Close(); args.Handled = true; }
                };
            }

            private static System.Windows.Controls.TextBlock MakeLabel(string text, Thickness margin)
            {
                var label = new System.Windows.Controls.TextBlock { Text = text, FontSize = 13, VerticalAlignment = VerticalAlignment.Center, Margin = margin };
                label.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "OverlayLabelTextBrush");
                return label;
            }

            private static UIElement MakeRow(string label, UIElement control, double topMargin)
            {
                var row = new System.Windows.Controls.DockPanel { MinHeight = 28, Margin = new Thickness(0, topMargin, 0, 0), LastChildFill = false };
                row.Children.Add(MakeLabel(label, default));
                System.Windows.Controls.DockPanel.SetDock(control, System.Windows.Controls.Dock.Right);
                row.Children.Add(control);
                return row;
            }

            private void TryAccept()
            {
                string normalized = (_input.Text ?? string.Empty).Replace(",", string.Empty).Replace("억", string.Empty).Trim();
                if (normalized.Length == 0)
                    normalized = "0";
                if (!decimal.TryParse(normalized, System.Globalization.NumberStyles.Number,
                        System.Globalization.CultureInfo.InvariantCulture, out decimal eok) || eok < 0)
                {
                    _input.BorderBrush = System.Windows.Media.Brushes.IndianRed;
                    return;
                }

                ResultEokValue = eok;
                ResultTotalExp = (long)(eok * 100_000_000m);
                ResultAlertEnabled = _alertToggle.IsChecked == true;
                DialogResult = true;
                Close();
            }
        }

        private void RootBorder_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (!IsVisible) return;
            TryBeginDrag(e);
        }

        protected override bool PersistBounds(ChatSettings settings)
        {
            if (!IsVisible)
                return false;

            settings.ExperienceLimitAlertWindowLeft = Left;
            settings.ExperienceLimitAlertWindowTop = Top;
            return true;
        }
    }
}
