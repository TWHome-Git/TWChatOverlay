using System;
using System.Windows;
using System.Windows.Interop;

namespace TWChatOverlay.Services
{
    /// <summary>
    /// 게임 위에 얹는 창을 알트탭 · 작업 보기에서 뺀다. ShowInTaskbar=false 만으로는 빠지지 않는다 —
    /// WPF는 숨은 소유 창을 붙일 뿐이라, 그 창이 한 번이라도 활성화되면 목록에 나온다.
    /// 알트탭에는 메뉴 바만 남긴다. 메뉴 바가 없는 동안의 설정 마법사와
    /// 모든 창을 숨긴 동안의 복원용 창이 그 자리를 대신한다.
    /// <see cref="Views.OverlayWindowBase"/>를 쓰는 창은 거기서 처리하고, 일반 Window만 이것을 부른다.
    /// </summary>
    internal static class AltTabVisibility
    {
        public static void Hide(Window window)
        {
            window.SourceInitialized += (_, _) =>
            {
                IntPtr handle = new WindowInteropHelper(window).Handle;
                int style = NativeMethods.GetWindowLong(handle, NativeMethods.GWL_EXSTYLE);
                NativeMethods.SetWindowLong(handle, NativeMethods.GWL_EXSTYLE, style | NativeMethods.WS_EX_TOOLWINDOW);
            };
        }
    }
}
