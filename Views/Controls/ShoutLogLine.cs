using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using TWChatOverlay.Models;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    /// <summary>
    /// 외치기 로그의 한 줄을 "시:분 · [보낸이][레벨] · 내용" 세 칸으로 나눈 것. 무료 / 유료 / 공지는 내용 색으로 구분하므로 "외치기 :"와 From · Click 은 뺀다.
    /// </summary>
    internal sealed class ShoutLogLine
    {
        private enum ShoutKind { Notice, Free, Paid }

        // 줄 앞의 "[ 6시 15분 49초]" 시각과, 끝의 "[아이디[레벨][캐릭터]]" 조각을 따로 칠하려고 나눈다
        private static readonly Regex LeadingTimeRegex = new(@"^\s*\[\s*(?<hour>\d+)시\s*(?<minute>\d+)분[^\]]*\]\s*", RegexOptions.Compiled);
        private static readonly Regex ShoutPrefixRegex = new(@"^\s*외치기\s*:\s*", RegexOptions.Compiled);
        private static readonly Regex ShoutKindTailRegex = new(@"\s*\b(?:From|Click)\s*$", RegexOptions.Compiled);
        private static readonly Regex TrailingIdBlockRegex = new(@"\[(?<id>[^\[\]]+)(?<deco>(?:\[[^\[\]]*\])*)\]\s*$", RegexOptions.Compiled);
        private static readonly Regex EtaLevelTokenRegex = new(@"^\[(?<level>\d+)\]$", RegexOptions.Compiled);
        private static readonly Regex DecoTokenRegex = new(@"\[[^\[\]]*\]", RegexOptions.Compiled);
        // 무료는 "From [보낸이]", 유료는 "Click [보낸이]"로 끝난다. 에타 표시를 붙이면 대괄호가 겹치므로 안쪽은 느슨하게 본다
        private static readonly Regex FreeShoutTailRegex = new(@"\bFrom\s*\[.*\]\s*$", RegexOptions.Compiled);
        private static readonly Regex PaidShoutTailRegex = new(@"\bClick\s*\[.*\]\s*$", RegexOptions.Compiled);

        private readonly string _raw;
        private readonly string _id;
        private readonly string _deco;
        private readonly ShoutKind _kind;

        private ShoutLogLine(string raw, string time, string id, string deco, string body, ShoutKind kind)
        {
            _raw = raw;
            Time = time;
            _id = id;
            _deco = deco;
            Body = body;
            _kind = kind;
        }

        /// <summary>"06:15". 시각을 못 읽은 줄은 빈 글.</summary>
        public string Time { get; }
        /// <summary>"[아이디][레벨][캐릭터]". 보낸이가 없는 공지는 빈 글.</summary>
        public string Sender => _id + _deco;
        public string Body { get; }

        public static ShoutLogLine Parse(string line)
        {
            string time = string.Empty;
            string rest = line;
            Match clock = LeadingTimeRegex.Match(rest);
            if (clock.Success)
            {
                time = $"{int.Parse(clock.Groups["hour"].Value):00}:{int.Parse(clock.Groups["minute"].Value):00}";
                rest = rest.Substring(clock.Length);
            }

            rest = ShoutPrefixRegex.Replace(rest, string.Empty);
            string id = string.Empty;
            string deco = string.Empty;
            Match tail = TrailingIdBlockRegex.Match(rest);
            if (tail.Success)
            {
                id = $"[{tail.Groups["id"].Value}]";
                deco = tail.Groups["deco"].Value;
                rest = ShoutKindTailRegex.Replace(rest.Substring(0, tail.Index), string.Empty);
            }

            ShoutKind kind = FreeShoutTailRegex.IsMatch(line) ? ShoutKind.Free
                : PaidShoutTailRegex.IsMatch(line) ? ShoutKind.Paid
                : ShoutKind.Notice;
            return new ShoutLogLine(line, time, id, deco, rest, kind);
        }

        /// <summary>검색은 저장된 줄 전체(빼고 보여 주는 "외치기 :" · From · Click 까지)에서 한다.</summary>
        public bool Matches(string term) => _raw.Contains(term, StringComparison.OrdinalIgnoreCase);

        /// <summary>내용 색 — 채팅창 설정 그대로 무료 / 유료 / 공지를 구분한다.</summary>
        public Brush BodyBrush(ChatSettings settings) => ChatBrushResolver.ToBrush(_kind switch
        {
            ShoutKind.Free => settings.FreeShoutColor,
            ShoutKind.Paid => settings.PaidShoutColor,
            _ => settings.NoticeShoutColor
        });

        /// <summary>보낸이 칸의 조각. 아이디 · 에타 레벨은 채팅창과 같은 설정 색으로 칠한다.</summary>
        public IEnumerable<(string Text, Brush Brush, FontWeight Weight)> SenderSegments(ChatSettings settings)
        {
            if (_id.Length == 0)
                yield break;

            yield return (_id, ChatBrushResolver.ToBrush(settings.SenderIdColor), FontWeights.SemiBold);
            foreach (Match deco in DecoTokenRegex.Matches(_deco))
            {
                Match level = EtaLevelTokenRegex.Match(deco.Value);
                if (level.Success && int.TryParse(level.Groups["level"].Value, out int value)) // 채팅창 레벨 알약과 같은 구간 색
                    yield return (deco.Value, ChatBrushResolver.ToBrush(ChatLineComposer.EtaLevelRangeHex(value, settings)), FontWeights.SemiBold);
                else
                    yield return (deco.Value, ChatBrushResolver.ToBrush(settings.EtaCharacterColor), FontWeights.Normal);
            }
        }
    }
}
