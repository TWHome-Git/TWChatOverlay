using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    internal enum DialogButtonKind
    {
        Cancel,
        Primary,
        Danger,
    }

    /// <summary>
    /// 작은 대화 창(확인 · 알림 · 입력)의 공통 틀: 제목은 왼쪽 위, 단추는 오른쪽 아래에 취소 → 주 단추 순으로 놓는다.
    /// 빈 곳을 잡고 옮길 수 있고, 처음 뜰 때 화면 밖으로 나가는 부분이 없게 들여놓는다. 키(Enter · Esc) 처리는 각 창이 한다.
    /// </summary>
    internal static class DialogFrame
    {
        public static void Apply(Window window, UIElement title, UIElement? body, double width, params Button[] buttons)
        {
            window.WindowStyle = WindowStyle.None;
            window.AllowsTransparency = true;
            window.Background = Brushes.Transparent;
            window.ShowInTaskbar = false;
            window.Topmost = true;
            window.ResizeMode = ResizeMode.NoResize;
            window.Width = width;
            window.SizeToContent = SizeToContent.Height;
            WindowFontService.FollowHinting(window);
            AltTabVisibility.Hide(window);

            var buttonRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 16, 0, 0),
            };
            foreach (Button button in buttons)
                buttonRow.Children.Add(button);

            var root = new StackPanel();
            root.Children.Add(title);
            if (body != null)
                root.Children.Add(body);
            root.Children.Add(buttonRow);

            var panel = new Border
            {
                Padding = new Thickness(16, 14, 16, 14),
                CornerRadius = new CornerRadius(OverlayChrome.PanelRadius),
                BorderThickness = new Thickness(1),
                Child = root,
            };
            panel.SetResourceReference(Border.BackgroundProperty, "PrimaryBackgroundBrush");
            panel.SetResourceReference(Border.BorderBrushProperty, "ControlBorderBrush");
            panel.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                {
                    try { window.DragMove(); } catch { }
                }
            };
            window.Content = panel;
            window.Loaded += (_, _) => KeepOnScreen(window);
        }

        public static TextBlock MakeTitle(string text)
        {
            var title = new TextBlock { Text = text, FontSize = 14, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap };
            title.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            return title;
        }

        public static TextBlock MakeBody(string text)
        {
            var body = new TextBlock
            {
                Text = text,
                FontSize = 12.5,
                LineHeight = 19,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 8, 0, 0),
            };
            body.SetResourceReference(TextBlock.ForegroundProperty, "OverlayLabelTextBrush");
            return body;
        }

        public static Button MakeButton(string text, DialogButtonKind kind, Action onClick)
        {
            var button = new Button
            {
                Content = text,
                Height = 30,
                MinWidth = 64,
                Padding = new Thickness(14, 0, 14, 0),
                Margin = new Thickness(8, 0, 0, 0),
                FontSize = 12,
                Focusable = false,
            };
            button.SetResourceReference(FrameworkElement.StyleProperty, kind switch
            {
                DialogButtonKind.Primary => "PrimaryButtonStyle",
                DialogButtonKind.Danger => "DangerButtonStyle",
                _ => "SecondaryButtonStyle",
            });
            button.Click += (_, _) => onClick();
            return button;
        }

        /// <summary>입력 칸. 폭은 쓰는 쪽에서 정한다.</summary>
        public static TextBox MakeInput(string text)
        {
            var input = new TextBox
            {
                Text = text,
                Height = 32,
                FontSize = 13,
                Padding = new Thickness(8, 0, 8, 0),
                VerticalContentAlignment = VerticalAlignment.Center,
            };
            input.SetResourceReference(Control.BackgroundProperty, "InputFieldBackgroundBrush");
            input.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            input.SetResourceReference(Control.BorderBrushProperty, "InputFieldBorderBrush");
            input.SetResourceReference(System.Windows.Controls.Primitives.TextBoxBase.CaretBrushProperty, "TextBrush");
            return input;
        }

        private static void KeepOnScreen(Window window)
        {
            Rect area = ScreenBoundsHelper.GetVirtualDesktop();
            window.Left = ScreenBoundsHelper.ClampAxis(window.Left, area.Left, area.Width, window.ActualWidth, window.ActualWidth);
            window.Top = ScreenBoundsHelper.ClampAxis(window.Top, area.Top, area.Height, window.ActualHeight, window.ActualHeight);
        }
    }
}
