using System;

namespace TWChatOverlay.Models
{
    /// <summary>
    /// 메뉴 바 크기(작게 · 보통 · 크게)의 치수 표. 단위는 DIP.
    /// 두께는 '작게' 36, '보통' 44다.
    /// </summary>
    public sealed record MenuBarMetrics(
        string Key,
        double Thickness,
        double NamesWidth,
        double ButtonHeight,
        double GlyphSize,
        double SmallGlyphSize,
        double NameSize,
        double AppIconHeight,
        double AppIconSize)
    {
        public const string Small = "Small";
        public const string Normal = "Normal";
        public const string Large = "Large";

        private static readonly MenuBarMetrics[] All =
        {
            new(Small, 36, 108, 26, 15, 11, 12, 28, 21),
            new(Normal, 44, 130, 34, 18, 13, 14, 36, 28),
            new(Large, 52, 152, 40, 21, 15, 16, 44, 34),
        };

        /// <summary>이름에 맞는 치수. 모르는 이름이면 '보통'.</summary>
        public static MenuBarMetrics Get(string? key)
            => Array.Find(All, m => string.Equals(m.Key, key, StringComparison.OrdinalIgnoreCase)) ?? All[1];

        /// <summary>'작게'를 1로 본 비율.</summary>
        public double Scale => Thickness / All[0].Thickness;

        /// <summary>메뉴 바 길이 가운데 '작게'보다 커진 몫의 비율 (가장 많이 커지는 버튼 높이 기준이라 실제보다 조금 크다).</summary>
        public double GrownShare => 1 - All[0].ButtonHeight / ButtonHeight;

        /// <summary>창 테두리(1) · 버튼 여백(2) · 버튼 테두리(1)를 양쪽에서 뺀, 아이콘이 놓이는 칸의 폭.</summary>
        public double GlyphCellWidth => Thickness - 8;

        /// <summary>가로형에서 버튼 하나의 폭.</summary>
        public double CellWidth => Thickness - 6;
    }
}
