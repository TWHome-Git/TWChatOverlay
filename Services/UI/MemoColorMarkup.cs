using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows.Documents;
using System.Windows.Media;

namespace TWChatOverlay.Services
{
    /// <summary>
    /// 메모 글 안의 색 표기.
    ///
    /// 꼴: <c>[초록]할 일:[/] 주간 던전</c> — <c>[색]</c> 부터 <c>[/]</c> 까지 그 색. 색은 아래 이름 또는 <c>#RRGGBB</c> · <c>#RGB</c>.
    /// 색이 끝나는 곳: <c>[/]</c>, 다음 색 표기, 줄 끝 (닫기를 빼먹어도 다음 줄까지 번지지 않게). 모르는 대괄호(<c>[E]</c> 등)는 글자 그대로 둔다.
    /// 메모가 서식 있는 글 상자(워드처럼, <see cref="MemoRichText"/>)로 바뀌어, 이 표기는 예전 판 메모(서식 없는 글)를 처음 읽을 때
    /// 실제 색 글자로 바꾸는 데만 쓴다. 팔레트는 편집 창 글자색 칸이 쓴다.
    /// </summary>
    public static class MemoColorMarkup
    {
        /// <summary>편집 창 색 단추 순서이기도 하다.</summary>
        public static readonly IReadOnlyList<(string Name, Color Color)> Palette = new (string, Color)[]
        {
            ("초록", Color.FromRgb(0x5B, 0xE3, 0x7D)),
            ("주황", Color.FromRgb(0xFF, 0xA0, 0x40)),
            ("연두", Color.FromRgb(0xB6, 0xF0, 0x5A)),
            ("노랑", Color.FromRgb(0xFF, 0xE4, 0x5C)),
            ("파랑", Color.FromRgb(0x6C, 0xB8, 0xFF)),
            ("하늘", Color.FromRgb(0x7F, 0xE0, 0xFF)),
            ("빨강", Color.FromRgb(0xFF, 0x6B, 0x6B)),
            ("분홍", Color.FromRgb(0xFF, 0x7F, 0xD0)),
            ("보라", Color.FromRgb(0xB8, 0x8C, 0xFF)),
            ("회색", Color.FromRgb(0x9A, 0xA0, 0xA8)),
            ("흰색", Color.FromRgb(0xFF, 0xFF, 0xFF)),
        };

        private static readonly Dictionary<string, Brush> NamedBrushes =
            Palette.ToDictionary(p => p.Name, p => (Brush)Frozen(p.Color), StringComparer.Ordinal);

        private static readonly Regex TagRe = new(
            @"\[(?:(?<c>#[0-9A-Fa-f]{6}|#[0-9A-Fa-f]{3}|" + string.Join("|", Palette.Select(p => Regex.Escape(p.Name))) + @")|(?<end>/))\]",
            RegexOptions.CultureInvariant);

        public static Brush BrushOf(string name) => NamedBrushes.TryGetValue(name, out Brush? b) ? b : Brushes.White;

        /// <summary>글에 색 표기가 하나라도 있는지.</summary>
        public static bool HasMarkup(string? text) => !string.IsNullOrEmpty(text) && TagRe.IsMatch(text);

        /// <summary>
        /// <paramref name="target"/> 을 비우고 글을 색 조각(Run)과 줄바꿈으로 채운다. 표기 밖의 글은 Foreground 를 두지 않아 TextBlock 의 기본 색을 따른다.
        /// </summary>
        public static void Fill(InlineCollection target, string? text)
        {
            target.Clear();
            string[] lines = (text ?? string.Empty).Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (i > 0)
                    target.Add(new LineBreak());
                AddLine(target, lines[i]);
            }
        }

        /// <summary>한 줄을 색 조각으로 더한다 (줄바꿈 없이).</summary>
        public static void AddLine(InlineCollection target, string line)
        {
            Brush? current = null;
            int pos = 0;
            foreach (Match m in TagRe.Matches(line))
            {
                if (m.Index > pos)
                    target.Add(MakeRun(line.Substring(pos, m.Index - pos), current));
                current = m.Groups["end"].Success ? null : ResolveBrush(m.Groups["c"].Value);
                pos = m.Index + m.Length;
            }
            if (pos < line.Length)
                target.Add(MakeRun(line.Substring(pos), current));
        }

        private static Run MakeRun(string text, Brush? brush)
        {
            var run = new Run(text);
            if (brush != null)
                run.Foreground = brush;
            return run;
        }

        private static Brush ResolveBrush(string value)
        {
            if (NamedBrushes.TryGetValue(value, out Brush? named))
                return named;
            string hex = value.TrimStart('#');
            if (hex.Length == 3)
                hex = string.Concat(hex.Select(ch => new string(ch, 2)));
            byte r = Convert.ToByte(hex.Substring(0, 2), 16);
            byte g = Convert.ToByte(hex.Substring(2, 2), 16);
            byte b = Convert.ToByte(hex.Substring(4, 2), 16);
            return Frozen(Color.FromRgb(r, g, b));
        }

        private static SolidColorBrush Frozen(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
