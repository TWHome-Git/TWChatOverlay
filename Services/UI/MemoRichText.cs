using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;

namespace TWChatOverlay.Services
{
    /// <summary>
    /// 서식 있는 메모.
    /// 편집 창의 RichTextBox 문서를 설정 문자열로 저장 · 복원하고, 글만 보기 창에 같은 서식으로 그린다.
    ///  - 저장 꼴: <see cref="DataFormats.Xaml"/> (WPF 서식 글 조각 — 글자마다 색 · 크기 · 굵기 · 기울임이 남는다).
    ///  - 예전 메모(서식 없는 글)는 창 하나 전체 서식(크기 · 굵게 · 기울임 · 색상)으로 읽고, 글 안의 [색]…[/] 표기는 실제 색 글자로 바꾼다.
    ///  - 글만 보기 창은 문단마다 TextBlock 한 줄(줄 사이 위아래 1px)로 그린다.
    ///  - 글꼴: 이 PC 에 깔린 글꼴을 고른 글자에만 이름으로 저장한다.
    ///    고르지 않은 글자는 이름을 남기지 않아 늘 창의 앱 글꼴을 따른다 (앱 글꼴은 Font 폴더 파일에서 열어 이름만으로는 다시 찾지 못한다).
    ///    저장된 글꼴이 그 PC 에 없으면 읽을 때 지워 앱 글꼴로 보인다.
    ///    앱과 함께 배포하는 글꼴(쿠키런 · 프리텐다드 등)은
    ///    "./#패밀리, Malgun Gothic" 으로 저장되어 이름만으로는 열리지 않으므로, 읽을 때 Font 폴더의 글꼴로 바꿔 넣는다.
    /// </summary>
    public static class MemoRichText
    {
        /// <summary>
        /// 문서를 저장 문자열로. 실패하면 빈 문자열 (그때는 글만 저장된다).
        /// 창 기본 글꼴(<paramref name="defaultFamilySource"/>)과 같은 글꼴 값은 빼고 저장한다 — 맨 바깥 Section 에는 늘 창 글꼴이 적히고,
        /// '기본 글꼴'을 고른 글자에도 그 값이 붙기 때문 (남기면 다음에 앱 글꼴을 바꿔도 메모가 따라가지 않는다).
        /// </summary>
        public static string Save(FlowDocument document, string? defaultFamilySource = null)
        {
            try
            {
                // WPF 저장은 문서 첫 글자 자리의 서식을 맨 바깥 Section 에 올리고 문단에 붙은 같은 값은 뺀다. 읽을 때 맨 바깥 글꼴 값은
                // 창 글꼴로 보고 지우므로, 첫 문단에 문단 단위로 붙은 글꼴이 있으면 사라질 수 있다. 그래서 보이는 서식을 글자 조각마다 직접 적은 사본을 저장한다.
                string xaml = SaveRaw(defaultFamilySource == null ? document : FlattenForSave(document, defaultFamilySource));
                if (!string.IsNullOrEmpty(defaultFamilySource))
                    xaml = xaml.Replace(" FontFamily=\"" + EscapeAttribute(defaultFamilySource) + "\"", string.Empty, StringComparison.Ordinal);
                return xaml;
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Memo rich text save failed.", ex);
                return string.Empty;
            }
        }

        private static string SaveRaw(FlowDocument document)
        {
            var range = new TextRange(document.ContentStart, document.ContentEnd);
            using var stream = new MemoryStream();
            range.Save(stream, DataFormats.Xaml);
            return Encoding.UTF8.GetString(stream.ToArray());
        }

        /// <summary>
        /// 저장용 사본: 문단마다 글자 조각(Run)의 보이는 색 · 크기 · 굵기 · 기울임과, 창 글꼴과 다를 때만 글꼴을 직접 적는다.
        /// 묶음(Span) · Section · 목록은 풀어 문단만 남긴다 (메모 편집 창에서 생기는 것은 문단 · 조각 · 줄바꿈뿐이다).
        /// </summary>
        private static FlowDocument FlattenForSave(FlowDocument document, string defaultFamilySource)
        {
            var copy = new FlowDocument
            {
                FontFamily = FindBundled(defaultFamilySource)?.Family ?? new FontFamily(defaultFamilySource),
            };
            foreach (Paragraph paragraph in ParagraphsOf(document.Blocks))
            {
                var target = new Paragraph { FontSize = paragraph.FontSize }; // 빈 줄의 높이
                if (!string.Equals(paragraph.FontFamily.Source, defaultFamilySource, StringComparison.Ordinal) && !HasInlines(paragraph))
                    target.FontFamily = paragraph.FontFamily;
                CopyInlines(paragraph.Inlines, target.Inlines, defaultFamilySource);
                copy.Blocks.Add(target);
            }
            return copy;
        }

        private static bool HasInlines(Paragraph paragraph) => paragraph.Inlines.Count > 0;

        private static IEnumerable<Paragraph> ParagraphsOf(BlockCollection blocks)
        {
            foreach (Block block in blocks)
            {
                if (block is Paragraph p)
                    yield return p;
                else if (block is Section s)
                    foreach (Paragraph child in ParagraphsOf(s.Blocks))
                        yield return child;
                else if (block is List l)
                    foreach (ListItem item in l.ListItems)
                        foreach (Paragraph child in ParagraphsOf(item.Blocks))
                            yield return child;
            }
        }

        private static void CopyInlines(InlineCollection source, InlineCollection target, string defaultFamilySource)
        {
            foreach (Inline inline in source)
            {
                switch (inline)
                {
                    case Run run:
                        var copy = new Run(run.Text)
                        {
                            Foreground = run.Foreground,
                            FontSize = run.FontSize,
                            FontWeight = run.FontWeight,
                            FontStyle = run.FontStyle,
                        };
                        if (!string.Equals(run.FontFamily.Source, defaultFamilySource, StringComparison.Ordinal))
                            copy.FontFamily = run.FontFamily;
                        target.Add(copy);
                        break;
                    case LineBreak:
                        target.Add(new LineBreak());
                        break;
                    case Span span:
                        CopyInlines(span.Inlines, target, defaultFamilySource);
                        break;
                }
            }
        }

        /// <summary>문서의 글만 (줄 끝은 CRLF, 끝에 붙는 빈 줄 하나는 뗀다).</summary>
        public static string PlainText(FlowDocument document)
        {
            string text = new TextRange(document.ContentStart, document.ContentEnd).Text;
            return text.EndsWith("\r\n", StringComparison.Ordinal) ? text.Substring(0, text.Length - 2) : text;
        }

        /// <summary>
        /// 저장 문자열(있으면) 또는 예전 글로 문서를 채운다. 예전 글은 <paramref name="baseFont"/> 서식으로 글자마다 직접 넣는다
        /// (그 뒤로는 문서가 서식을 들고 다니므로 창 기본값이 바뀌어도 글이 바뀌지 않는다).
        /// </summary>
        /// <param name="defaultFamilySource">창 기본 글꼴 이름. 2026-12-13 글꼴 기능 전에 저장한 메모에는 문단마다 그 값이 들어오므로 지운다.</param>
        public static void Load(FlowDocument document, string? richText, string? plainText,
            Brush foreground, double fontSize, FontWeight weight, FontStyle style, string? defaultFamilySource = null)
        {
            document.Blocks.Clear();
            if (!string.IsNullOrEmpty(richText))
            {
                try
                {
                    var range = new TextRange(document.ContentStart, document.ContentEnd);
                    using var stream = new MemoryStream(Encoding.UTF8.GetBytes(richText));
                    range.Load(stream, DataFormats.Xaml);
                    // 맨 바깥 Section 의 글꼴 = 저장할 때 창 글꼴 (예전 판은 이것이 문단마다 들어온다). 지금 창 글꼴과 다를 수 있어 둘 다 지운다
                    string? savedDefault = RootFontFamily(richText);
                    ClearFontFamily(document.Blocks, defaultFamilySource, savedDefault);
                    return;
                }
                catch (Exception ex)
                {
                    AppLogger.Warn("Memo rich text load failed; falling back to plain text.", ex);
                    document.Blocks.Clear();
                }
            }

            string[] lines = (plainText ?? string.Empty).Replace("\r\n", "\n").Split('\n');
            foreach (string line in lines)
            {
                var paragraph = new Paragraph();
                MemoColorMarkup.AddLine(paragraph.Inlines, line);
                foreach (Inline inline in paragraph.Inlines)
                {
                    if (inline.ReadLocalValue(TextElement.ForegroundProperty) == DependencyProperty.UnsetValue)
                        inline.Foreground = foreground;
                    inline.FontSize = fontSize;
                    inline.FontWeight = weight;
                    inline.FontStyle = style;
                }
                paragraph.FontSize = fontSize; // 빈 줄의 높이
                document.Blocks.Add(paragraph);
            }
        }

        /// <summary>
        /// 창 글꼴과 같은 값, 이 PC 에 없는 글꼴, 앱 글꼴 파일 경로("./#…") 값을 지워 그 글자가 창의 앱 글꼴을 따르게 한다.
        /// 고른 글꼴(이 PC 에 깔린 이름)만 남는다.
        /// </summary>
        private static void ClearFontFamily(BlockCollection blocks, string? defaultFamilySource, string? savedDefault)
        {
            foreach (Block block in blocks)
            {
                ClearFontFamilyIfDefault(block, defaultFamilySource, savedDefault);
                if (block is Paragraph p)
                    ClearFontFamily(p.Inlines, defaultFamilySource, savedDefault);
                else if (block is Section s)
                    ClearFontFamily(s.Blocks, defaultFamilySource, savedDefault);
                else if (block is List l)
                    foreach (ListItem item in l.ListItems)
                        ClearFontFamily(item.Blocks, defaultFamilySource, savedDefault);
            }
        }

        private static void ClearFontFamily(InlineCollection inlines, string? defaultFamilySource, string? savedDefault)
        {
            foreach (Inline inline in inlines)
            {
                ClearFontFamilyIfDefault(inline, defaultFamilySource, savedDefault);
                if (inline is Span span)
                    ClearFontFamily(span.Inlines, defaultFamilySource, savedDefault);
            }
        }

        private static void ClearFontFamilyIfDefault(TextElement element, string? defaultFamilySource, string? savedDefault)
        {
            if (element.ReadLocalValue(TextElement.FontFamilyProperty) is not FontFamily family)
                return;
            string source = family.Source ?? string.Empty;
            if (string.Equals(source, defaultFamilySource, StringComparison.Ordinal)
                || string.Equals(source, savedDefault, StringComparison.Ordinal))
                element.ClearValue(TextElement.FontFamilyProperty);
            else if (FindBundled(source) is MemoFontChoice bundled)
                element.FontFamily = bundled.Family; // Font 폴더 위치가 붙은 글꼴로 바꿔야 실제로 그 글꼴이 나온다
            else if (!IsInstalled(source))
                element.ClearValue(TextElement.FontFamilyProperty);
        }

        /// <summary>저장 문자열 맨 바깥 요소(Section)의 FontFamily 값. 없으면 null.</summary>
        private static string? RootFontFamily(string xaml)
        {
            int start = xaml.IndexOf('<');
            int end = start < 0 ? -1 : xaml.IndexOf('>', start);
            if (end < 0)
                return null;
            var match = System.Text.RegularExpressions.Regex.Match(xaml.Substring(start, end - start), " FontFamily=\"([^\"]*)\"");
            return match.Success ? System.Net.WebUtility.HtmlDecode(match.Groups[1].Value) : null;
        }

        #region 글꼴 목록

        private static readonly Lazy<IReadOnlyList<MemoFontChoice>> InstalledChoices = new(BuildInstalledChoices);
        private static readonly Lazy<IReadOnlyList<MemoFontChoice>> BundledChoices = new(BuildBundledChoices);

        /// <summary>앱과 함께 배포하는 글꼴 (Font 폴더에 파일이 있는 것만, FontService 순서).</summary>
        public static IReadOnlyList<MemoFontChoice> AppFonts => BundledChoices.Value;

        /// <summary>글꼴 칸 목록: 앱 글꼴 → 이 PC 의 글꼴.</summary>
        public static IEnumerable<MemoFontChoice> ChoosableFonts => AppFonts.Concat(InstalledFonts);

        /// <summary>저장된 글꼴 값(Source) → 앱 글꼴 항목. 없으면 null.</summary>
        public static MemoFontChoice? FindBundled(string? source)
            => string.IsNullOrEmpty(source) ? null : AppFonts.FirstOrDefault(c => string.Equals(c.Source, source, StringComparison.Ordinal));

        /// <summary>글꼴 값(Source) → 글꼴 칸 항목 (앱 글꼴 · 이 PC 글꼴). 없으면 null.</summary>
        public static MemoFontChoice? FindChoice(string? source)
            => FindBundled(source) ?? (IsInstalled(source) ? FindInstalled(source) : null);

        private static IReadOnlyList<MemoFontChoice> BuildBundledChoices()
        {
            try
            {
                return FontService.GetBundledFonts()
                    .Select(f => new MemoFontChoice(f.Display + " (앱)", f.Family, f.Family.Source, new[] { f.Display, f.FamilyName }))
                    .ToList();
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Memo app font list failed.", ex);
                return Array.Empty<MemoFontChoice>();
            }
        }
        private static readonly Lazy<HashSet<string>> InstalledNames = new(BuildInstalledNames);

        /// <summary>이 PC 에 깔린 글꼴 — 한글 이름이 있는 글꼴이 위(한글 이름으로, 가나다순), 그다음 나머지(이름순). 세로쓰기용 "@…" 는 뺀다.</summary>
        public static IReadOnlyList<MemoFontChoice> InstalledFonts => InstalledChoices.Value;

        /// <summary>이 PC 에 그 이름(영문 · 한글 이름 모두)의 글꼴이 있는지. "A, B" 꼴이면 첫 이름으로 본다.</summary>
        public static bool IsInstalled(string? source)
        {
            if (string.IsNullOrWhiteSpace(source))
                return false;
            string first = source.Split(',')[0].Trim();
            return first.Length > 0 && !first.Contains('#') && InstalledNames.Value.Contains(first);
        }

        /// <summary>글꼴 이름 → 목록의 항목 (영문 · 한글 이름 모두로 찾는다). 없으면 null.</summary>
        public static MemoFontChoice? FindInstalled(string? name)
        {
            if (string.IsNullOrWhiteSpace(name))
                return null;
            string key = name.Split(',')[0].Trim();
            return InstalledFonts.FirstOrDefault(c => c.Matches(key));
        }

        private static IReadOnlyList<MemoFontChoice> BuildInstalledChoices()
        {
            var korean = CultureInfo.GetCultureInfo("ko-KR");
            var english = CultureInfo.GetCultureInfo("en-US");
            var list = new List<(MemoFontChoice Choice, bool Korean)>();
            try
            {
                foreach (FontFamily family in Fonts.SystemFontFamilies)
                {
                    string source = family.Source;
                    if (string.IsNullOrWhiteSpace(source) || source.StartsWith('@'))
                        continue;
                    string? ko = family.FamilyNames.TryGetValue(System.Windows.Markup.XmlLanguage.GetLanguage(korean.IetfLanguageTag), out string? k) ? k : null;
                    string? en = family.FamilyNames.TryGetValue(System.Windows.Markup.XmlLanguage.GetLanguage(english.IetfLanguageTag), out string? e) ? e : null;
                    string display = ko ?? en ?? source;
                    var names = family.FamilyNames.Values.Append(source).Where(n => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
                    list.Add((new MemoFontChoice(display, family, source, names), ko != null));
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Memo font list failed.", ex);
            }

            var compare = StringComparer.Create(korean, ignoreCase: true);
            return list
                .GroupBy(x => x.Choice.Source, StringComparer.OrdinalIgnoreCase).Select(g => g.First())
                .OrderBy(x => x.Korean ? 0 : 1)
                .ThenBy(x => x.Choice.Display, compare)
                .Select(x => x.Choice)
                .ToList();
        }

        private static HashSet<string> BuildInstalledNames()
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (MemoFontChoice choice in InstalledFonts)
                foreach (string name in choice.Names)
                    set.Add(name);
            return set;
        }

        private static string EscapeAttribute(string value)
            => value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

        #endregion

        /// <summary>
        /// 문서를 <paramref name="target"/> 에 문단마다 TextBlock 으로 그린다. 글자 서식은 편집 창에서 보이던 값(상속값 포함)을 그대로 옮긴다.
        /// </summary>
        public static void Render(FlowDocument document, Panel target)
        {
            target.Children.Clear();
            foreach (Block block in document.Blocks)
                AddBlock(block, target);
        }

        private static void AddBlock(Block block, Panel target)
        {
            switch (block)
            {
                case Paragraph paragraph:
                    var line = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 1) };
                    foreach (Inline inline in paragraph.Inlines)
                        AddInline(inline, line.Inlines);
                    if (line.Inlines.Count == 0)
                    {
                        var empty = new Run(string.Empty) { FontSize = paragraph.FontSize };
                        if (HasChosenFamily(paragraph))
                            empty.FontFamily = paragraph.FontFamily;
                        line.Inlines.Add(empty);
                    }
                    target.Children.Add(line);
                    break;
                case Section section:
                    foreach (Block child in section.Blocks)
                        AddBlock(child, target);
                    break;
                case List list:
                    foreach (ListItem item in list.ListItems)
                        foreach (Block child in item.Blocks)
                            AddBlock(child, target);
                    break;
            }
        }

        private static void AddInline(Inline inline, InlineCollection target)
        {
            switch (inline)
            {
                case Run run:
                    var copy = new Run(run.Text)
                    {
                        Foreground = run.Foreground,
                        FontSize = run.FontSize,
                        FontWeight = run.FontWeight,
                        FontStyle = run.FontStyle,
                    };
                    // 글꼴은 고른 글자만 옮긴다 — 나머지는 이 창의 앱 글꼴을 물려받는다
                    if (HasChosenFamily(run))
                        copy.FontFamily = run.FontFamily;
                    target.Add(copy);
                    break;
                case LineBreak:
                    target.Add(new LineBreak());
                    break;
                case Span span:
                    foreach (Inline child in span.Inlines)
                        AddInline(child, target);
                    break;
            }
        }

        /// <summary>이 글자나 그 위 문단 · 묶음에 글꼴이 따로 정해져 있는지 (없으면 창 글꼴을 물려받는 중).</summary>
        private static bool HasChosenFamily(TextElement element)
        {
            for (DependencyObject? node = element; node is TextElement e; node = e.Parent)
                if (e.ReadLocalValue(TextElement.FontFamilyProperty) != DependencyProperty.UnsetValue)
                    return true;
            return false;
        }
    }

    /// <summary>메모 편집 창 글꼴 칸의 한 줄. <see cref="Source"/> 가 null 이면 '기본 글꼴'(창의 앱 글꼴).</summary>
    public sealed class MemoFontChoice
    {
        public MemoFontChoice(string display, FontFamily family, string? source, IReadOnlyList<string>? names = null)
        {
            Display = display;
            Family = family;
            Source = source;
            Names = names ?? (source == null ? Array.Empty<string>() : new[] { source });
        }

        public string Display { get; }
        public FontFamily Family { get; }
        public string? Source { get; }
        public IReadOnlyList<string> Names { get; }

        public bool Matches(string name)
            => string.Equals(Display, name, StringComparison.OrdinalIgnoreCase)
               || Names.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));

        public override string ToString() => Display;
    }
}
