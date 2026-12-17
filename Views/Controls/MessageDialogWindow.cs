using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using TWChatOverlay.Models;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// 앱 모양의 알림 창. 단추 · 키의 뜻은 윈도우 MessageBox와 같다:
    /// 확인만 있으면 Enter · Esc 모두 확인, 확인/취소면 Enter = 확인, Esc = 취소. 부르는 쪽은 <see cref="DialogService"/>를 쓴다.
    /// </summary>
    internal sealed class MessageDialogWindow : Window
    {
        private MessageBoxResult _result;

        private MessageDialogWindow(string message, string caption, bool hasCancel, MessageBoxImage icon)
        {
            Title = caption;
            // 설정을 읽기 전(시작 직후)에는 글꼴 때문에 설정 파일을 열지 않고 기본 글꼴로 둔다
            if (AppServices.TryGet<ChatSettings>() != null)
                FontFamily = WindowFontService.ResolveCurrentFont();

            _result = hasCancel ? MessageBoxResult.Cancel : MessageBoxResult.OK;
            Button ok = DialogFrame.MakeButton("확인", DialogButtonKind.Primary, Accept);
            Button[] buttons = hasCancel
                ? new[] { DialogFrame.MakeButton("취소", DialogButtonKind.Cancel, Close), ok }
                : new[] { ok };
            DialogFrame.Apply(this, MakeHeader(caption, icon), DialogFrame.MakeBody(message), 360, buttons);

            Loaded += (_, _) => PlaySound(icon);
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter)
                    Accept();
                else if (e.Key == Key.Escape)
                    Close();
                else
                    return;
                e.Handled = true;
            };
        }

        public static MessageBoxResult Show(Window? owner, string message, string caption, bool hasCancel, MessageBoxImage icon)
        {
            var dialog = new MessageDialogWindow(message, caption, hasCancel, icon);
            if (owner?.IsVisible == true)
            {
                dialog.Owner = owner;
                dialog.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            // 다른 창이 아직 없을 때(시작 직후) 이 창을 닫는 것이 앱 종료로 이어지지 않게 한다
            Application app = Application.Current;
            ShutdownMode shutdownMode = app.ShutdownMode;
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            try
            {
                dialog.ShowDialog();
            }
            finally
            {
                app.ShutdownMode = shutdownMode;
            }
            return dialog._result;
        }

        private void Accept()
        {
            _result = MessageBoxResult.OK;
            Close();
        }

        /// <summary>제목 앞의 점 색으로 알림(민트) · 주의(노랑) · 오류(빨강)를 나눈다.</summary>
        private static UIElement MakeHeader(string caption, MessageBoxImage icon)
        {
            var dot = new Ellipse { Width = 8, Height = 8, Margin = new Thickness(0, 1, 8, 0), VerticalAlignment = VerticalAlignment.Center };
            dot.SetResourceReference(Shape.FillProperty, icon switch
            {
                MessageBoxImage.Error => "OverlayDangerTextBrush",
                MessageBoxImage.Warning => "OverlayRareAccentBrush",
                _ => "AccentBrush",
            });

            var header = new DockPanel();
            DockPanel.SetDock(dot, Dock.Left);
            header.Children.Add(dot);
            header.Children.Add(DialogFrame.MakeTitle(caption));
            return header;
        }

        private static void PlaySound(MessageBoxImage icon)
        {
            switch (icon)
            {
                case MessageBoxImage.Error: SystemSounds.Hand.Play(); break;
                case MessageBoxImage.Warning: SystemSounds.Exclamation.Play(); break;
                case MessageBoxImage.Information: SystemSounds.Asterisk.Play(); break;
            }
        }
    }
}
