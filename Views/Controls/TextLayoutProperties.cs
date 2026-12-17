using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.TextFormatting;

namespace TWChatOverlay.Views
{
    /// <summary>글을 직접 그리는 표시 영역(<see cref="ChatLineDisplay"/> · <see cref="ShoutLogDisplay"/>)이 TextFormatter에 넘기는 글자 속성.</summary>
    internal sealed class TextLayoutRunProperties : TextRunProperties
    {
        private readonly Typeface _typeface;
        private readonly double _fontSize;
        private readonly Brush _foreground;
        private readonly Brush? _background;
        private readonly CultureInfo _culture;

        public TextLayoutRunProperties(Typeface typeface, double fontSize, Brush foreground, CultureInfo culture, double pixelsPerDip, Brush? background = null)
        {
            _typeface = typeface;
            _fontSize = fontSize;
            _foreground = foreground;
            _background = background;
            _culture = culture;
            PixelsPerDip = pixelsPerDip;
        }

        public override Typeface Typeface => _typeface;
        public override double FontRenderingEmSize => _fontSize;
        public override double FontHintingEmSize => _fontSize;
        public override TextDecorationCollection TextDecorations => null!;
        public override Brush ForegroundBrush => _foreground;
        public override Brush BackgroundBrush => _background!;
        public override CultureInfo CultureInfo => _culture;
        public override TextEffectCollection TextEffects => null!;
    }

    /// <summary>왼쪽 맞춤 문단. 줄바꿈 여부만 고른다.</summary>
    internal sealed class TextLayoutParagraphProperties : TextParagraphProperties
    {
        private readonly TextRunProperties _defaultProperties;
        private readonly bool _wrap;

        public TextLayoutParagraphProperties(TextRunProperties defaultProperties, bool wrap)
        {
            _defaultProperties = defaultProperties;
            _wrap = wrap;
        }

        public override FlowDirection FlowDirection => FlowDirection.LeftToRight;
        public override TextAlignment TextAlignment => TextAlignment.Left;
        public override double LineHeight => 0;
        public override bool FirstLineInParagraph => false;
        public override TextRunProperties DefaultTextRunProperties => _defaultProperties;
        public override TextWrapping TextWrapping => _wrap ? TextWrapping.Wrap : TextWrapping.NoWrap;
        public override TextMarkerProperties TextMarkerProperties => null!;
        public override double Indent => 0;
    }
}
