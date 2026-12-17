using System;
using System.Windows;
using TWChatOverlay.Views;

namespace TWChatOverlay.Services
{
    /// <summary>
    /// 앱 모양의 알림 창을 띄운다. 단추 · 결과 값은 윈도우 MessageBox와 같은 형식을 쓴다.
    /// 확인 · 확인/취소가 아닌 단추 구성이나 창을 띄우지 못한 경우에는 윈도우 MessageBox로 보여 준다.
    /// </summary>
    public static class DialogService
    {
        public static MessageBoxResult Show(string message, string caption, MessageBoxButton button, MessageBoxImage icon)
            => Show(null, message, caption, button, icon);

        /// <summary><paramref name="owner"/>가 보이는 창이면 그 가운데, 아니면 화면 가운데에 띄운다.</summary>
        public static MessageBoxResult Show(Window? owner, string message, string caption, MessageBoxButton button, MessageBoxImage icon)
        {
            if (button is MessageBoxButton.OK or MessageBoxButton.OKCancel)
            {
                try
                {
                    return MessageDialogWindow.Show(owner, message, caption, button == MessageBoxButton.OKCancel, icon);
                }
                catch (Exception ex)
                {
                    AppLogger.Warn("Message dialog failed; falling back to the system message box.", ex);
                }
            }

            return MessageBox.Show(message, caption, button, icon);
        }
    }
}
