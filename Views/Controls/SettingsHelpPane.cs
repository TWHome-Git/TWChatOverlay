using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using TWChatOverlay.Services;

namespace TWChatOverlay.Views
{
    /// <summary>설정 화면의 행 · 카드에 붙이는 도움말 키 (<see cref="HelpTopics"/>)와 고른 행 표시.</summary>
    public static class SettingsHelp
    {
        public static readonly DependencyProperty TopicProperty = DependencyProperty.RegisterAttached(
            "Topic", typeof(string), typeof(SettingsHelp), new PropertyMetadata(null));

        public static string? GetTopic(DependencyObject element) => (string?)element.GetValue(TopicProperty);
        public static void SetTopic(DependencyObject element, string? value) => element.SetValue(TopicProperty, value);

        /// <summary>도움말 칸이 지금 설명하고 있는 행이면 true. 행 스타일이 바탕색을 바꾼다.</summary>
        public static readonly DependencyProperty IsCurrentProperty = DependencyProperty.RegisterAttached(
            "IsCurrent", typeof(bool), typeof(SettingsHelp), new PropertyMetadata(false));

        public static bool GetIsCurrent(DependencyObject element) => (bool)element.GetValue(IsCurrentProperty);
        public static void SetIsCurrent(DependencyObject element, bool value) => element.SetValue(IsCurrentProperty, value);
    }

    /// <summary>
    /// 설정 화면 위쪽의 '미리보기 도움말' 칸: 왼쪽에 예시 그림, 오른쪽에 설명.
    /// 항목이 바뀌어도 아래 화면이 밀리지 않게 높이를 고정한다. 마법사에서는 낮은 상자로 놓는다.
    /// </summary>
    public sealed class SettingsHelpPane : Border
    {
        /// <summary>도움말 그림의 원래 폭.</summary>
        public const double ImageWidth = 195;
        private const double PaneHeight = 168;
        private const double CompactHeight = 132;
        private const double VerticalPadding = 12;
        private const double CaptionHeight = 18;
        /// <summary>칸보다 긴 그림은 이 배율까지만 줄인다. 더 줄여야 하면 원래 크기로 두고 스크롤한다.</summary>
        private const double MinImageScale = 0.7;

        private readonly StackPanel _images = new() { Orientation = Orientation.Horizontal };
        private readonly TextBlock _header;
        private readonly TextBlock _title;
        private readonly TextBlock _body;
        private bool _compact;
        private string? _key;

        public SettingsHelpPane()
        {
            SetResourceReference(BackgroundProperty, "OverlayTileBackgroundBrush");
            CornerRadius = new CornerRadius(12);
            _header = new TextBlock { Text = "미리보기 도움말", FontSize = 11, FontWeight = FontWeights.Bold, Margin = new Thickness(0, 0, 0, 8) };
            _header.SetResourceReference(TextBlock.ForegroundProperty, "OverlayAccentTextBrush");
            _title = new TextBlock { FontSize = 13, FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap };
            _title.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            _body = new TextBlock { FontSize = 12, TextWrapping = TextWrapping.Wrap, LineHeight = 18, Margin = new Thickness(0, 6, 0, 0) };
            _body.SetResourceReference(TextBlock.ForegroundProperty, "OverlayLabelTextBrush");

            var texts = new StackPanel { Margin = new Thickness(0, 0, 8, 0) };
            texts.Children.Add(_header);
            texts.Children.Add(_title);
            texts.Children.Add(_body);

            var row = new DockPanel();
            ScrollViewer images = MakeScroll(_images);
            images.Margin = new Thickness(0, 0, 4, 0);
            DockPanel.SetDock(images, Dock.Left);
            row.Children.Add(images);
            row.Children.Add(MakeScroll(texts));
            Child = row;
            ApplySize();
        }

        /// <summary>마법사에서 쓰는 낮은 상자 모양으로 바꾸거나 되돌린다.</summary>
        public void SetCompact(bool compact)
        {
            if (_compact == compact)
                return;
            _compact = compact;
            ApplySize();
            if (_key != null)
                ShowFrames(HelpTopics.Get(_key).Frames);
        }

        private void ApplySize()
        {
            Height = _compact ? CompactHeight : PaneHeight;
            Margin = _compact ? new Thickness(0, 0, 8, 10) : new Thickness(12, 0, 12, 0);
            Padding = new Thickness(14, VerticalPadding, 4, VerticalPadding);
            _header.Visibility = _compact ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>도움말 하나를 보인다. 같은 키면 아무것도 하지 않는다.</summary>
        public void ShowTopic(string key)
        {
            if (_key == key)
                return;
            _key = key;

            var (title, body, frames) = HelpTopics.Get(key);
            _title.Text = title;
            _body.Text = JoinWrappedLines(body);
            ShowFrames(frames);
        }

        private static ScrollViewer MakeScroll(UIElement content)
        {
            var scroll = new ScrollViewer
            {
                Content = content,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Focusable = false,
            };
            scroll.SetResourceReference(StyleProperty, "OverlayScrollViewerStyle");
            return scroll;
        }

        private void ShowFrames(string[]? frames)
        {
            _images.Children.Clear();
            if (frames == null)
                return;

            bool captioned = frames.Length > 1;
            double room = Height - VerticalPadding * 2 - 2 - (captioned ? CaptionHeight : 0);
            foreach (string file in frames)
            {
                BitmapImage? source = LoadImage(file);
                if (source == null)
                    continue;

                double naturalHeight = source.Height * Math.Min(1, ImageWidth / source.Width);
                var image = new Image
                {
                    Source = source,
                    Stretch = Stretch.Uniform,
                    StretchDirection = StretchDirection.DownOnly,
                    HorizontalAlignment = HorizontalAlignment.Left,
                    MaxWidth = ImageWidth,
                    MaxHeight = _compact || room >= naturalHeight * MinImageScale ? room : double.PositiveInfinity,
                };
                RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
                var item = new StackPanel { Margin = new Thickness(0, 0, 12, 0) };
                item.Children.Add(image);
                if (captioned && CaptionOf(file) is { } caption)
                    item.Children.Add(MakeCaption(caption));
                _images.Children.Add(item);
            }
        }

        private static TextBlock MakeCaption(string caption)
        {
            var text = new TextBlock { Text = caption, FontSize = 11, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 3, 0, 0) };
            text.SetResourceReference(TextBlock.ForegroundProperty, caption.EndsWith("켜짐", StringComparison.Ordinal) ? "OverlayAccentTextBrush" : "SettingsHintTextBrush");
            return text;
        }

        /// <summary>그림 파일 이름의 끝부분 → 그림 아래 글. 모르는 이름이면 글을 달지 않는다.</summary>
        private static string? CaptionOf(string file)
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(file);
            foreach (var (suffix, caption) in Captions)
            {
                if (name.EndsWith(suffix, StringComparison.Ordinal))
                    return caption;
            }
            return null;
        }

        private static readonly (string Suffix, string Caption)[] Captions =
        {
            ("_sync_on", "동기화 켜짐"),
            ("_sync_off", "동기화 꺼짐"),
            ("_off", "꺼짐"),
            ("_on", "켜짐"),
            ("_13", "크기 13"),
            ("_17", "크기 17"),
            ("_20", "크기 20"),
            ("_100", "100%"),
            ("_50", "50%"),
        };

        private static readonly Dictionary<string, BitmapImage?> ImageCache = new();

        private static BitmapImage? LoadImage(string file)
        {
            if (ImageCache.TryGetValue(file, out BitmapImage? cached))
                return cached;

            BitmapImage? bitmap = null;
            try
            {
                bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.UriSource = new Uri($"pack://application:,,,/Data/images/Help/{file}", UriKind.Absolute);
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.EndInit();
                bitmap.Freeze();
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Help image not found: {file}", ex);
                bitmap = null;
            }
            ImageCache[file] = bitmap;
            return bitmap;
        }

        /// <summary>본문은 넓은 도움말 창에 맞춰 문장 중간에서도 줄을 바꿔 두었다. 이 칸에서는 문장 단위로만 바꾼다.</summary>
        private static string JoinWrappedLines(string body)
        {
            string[] lines = body.TrimEnd('\n').Split('\n');
            var result = new System.Text.StringBuilder();
            for (int i = 0; i < lines.Length; i++)
            {
                result.Append(lines[i]);
                if (i == lines.Length - 1)
                    break;
                bool sentenceEnd = lines[i].Length == 0 || ".)!:".IndexOf(lines[i][^1]) >= 0;
                bool nextStartsItem = lines[i + 1].Length == 0 || "-·•※(예[".IndexOf(lines[i + 1][0]) >= 0;
                result.Append(sentenceEnd || nextStartsItem ? '\n' : ' ');
            }
            return result.ToString();
        }
    }
}
