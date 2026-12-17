using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views.Unlock
{
    /// <summary>잠금 해제 보조 창(격자·하이라이트·인스펙터·창 목록)이 함께 쓰는 네이티브 스타일·브러시 도우미.</summary>
    internal static class UnlockWindowStyle
    {
        // 투명도 슬라이더가 덮어쓰지 않는 공용 브러시만 쓴다 — 배치 도구는 투명도와 상관없이 또렷해야 한다.
        // 붓이 아니라 리소스 이름이다: Themed(속성, 이름)으로 걸어 배경색 테마를 따라간다
        public const string Panel = "PrimaryBackgroundBrush";
        public const string Field = "InputFieldBackgroundBrush";
        public const string Border = "ControlBorderBrush";
        public const string Text = "TextBrush";
        public const string SubText = "OverlaySubtleTextBrush";
        public const string Accent = "OverlayAccentBorderBrush";
        public const string RowHover = "OverlayTabHoverBrush";
        public const string RowSelected = "OverlayTabSelectedBrush";
        public const string Label = "OverlayLabelTextBrush";

        /// <summary>WS_EX_TRANSPARENT + WS_EX_NOACTIVATE + WS_EX_TOOLWINDOW: 모든 마우스 입력이 아래 창으로 통과한다.</summary>
        public static void ApplyClickThrough(Window window)
        {
            try
            {
                var handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
                int ex = NativeMethods.GetWindowLong(handle, NativeMethods.GWL_EXSTYLE);
                NativeMethods.SetWindowLong(handle, NativeMethods.GWL_EXSTYLE,
                    ex | NativeMethods.WS_EX_TRANSPARENT | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TOOLWINDOW);
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Click-through setup failed.", ex);
            }
        }
    }
}
