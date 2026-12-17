using System;
using System.Windows;
using System.Windows.Input;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// 되물어보는 대화상자. 문구의 첫 줄이 제목, 나머지 줄이 설명이 된다. 확인이면 true를 돌려준다.
    /// Enter = 확인, Esc = 취소.
    /// </summary>
    public sealed class ConfirmDialogWindow : Window
    {
        private bool _confirmed;

        private ConfirmDialogWindow(string message, string confirmText, string cancelText, bool isDanger)
        {
            FontFamily = WindowFontService.ResolveCurrentFont();
            WindowStartupLocation = WindowStartupLocation.CenterOwner;

            string[] parts = message.Split('\n', 2);
            DialogFrame.Apply(this,
                DialogFrame.MakeTitle(parts[0]),
                parts.Length > 1 ? DialogFrame.MakeBody(parts[1]) : null,
                300,
                DialogFrame.MakeButton(cancelText, DialogButtonKind.Cancel, Close),
                DialogFrame.MakeButton(confirmText, isDanger ? DialogButtonKind.Danger : DialogButtonKind.Primary, Accept));

            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    Close();
                    e.Handled = true;
                }
                else if (e.Key == Key.Enter)
                {
                    Accept();
                    e.Handled = true;
                }
            };
        }

        private void Accept()
        {
            _confirmed = true;
            Close();
        }

        /// <summary>확인 대화상자를 모달로 띄운다. 확인을 누르면 true. 지우는 일이면 <paramref name="isDanger"/>로 확인 단추를 빨갛게 한다.</summary>
        public static bool Confirm(Window? owner, string message, string confirmText = "확인", string cancelText = "취소", bool isDanger = false)
        {
            var dialog = new ConfirmDialogWindow(message, confirmText, cancelText, isDanger);

            if (owner?.IsVisible == true)
            {
                dialog.Owner = owner;
            }
            else
            {
                dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            }

            try
            {
                dialog.ShowDialog();
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Confirm dialog failed; treating as confirmed.", ex);
                return true;
            }

            return dialog._confirmed;
        }
    }
}
