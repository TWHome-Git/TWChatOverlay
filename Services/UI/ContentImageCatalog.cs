using System;
using System.Collections.Generic;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace TWChatOverlay.Services
{
    /// <summary>일일 · 주간 컨텐츠 이름에 맞는 그림. 던전은 초상(높이 57), 초상이 없는 컨텐츠는 관련 아이템 아이콘(24 안팎)이다.</summary>
    internal static class ContentImageCatalog
    {
        private static readonly Dictionary<string, string> FileByName = new(StringComparer.Ordinal)
        {
            ["혼란한 대지"] = "ConfusedLand", ["색을 잃은 땅"] = "ColorlessLand", ["채굴장"] = "Excavation", ["발굴지"] = "Excavation",
            ["갈망하는 즐거움"] = "CravingPleasure", ["에타 일일 도전 과제"] = "EtaChallenge", ["에타의 의지 퀘스트"] = "EtaWill",
            ["추종하는 환희(일반)"] = "FollowingJoy", ["추종하는 환희(어려움)"] = "FollowingJoy", ["환희의 잔상"] = "FollowingJoy",
            ["응시하는 슬픔(일반)"] = "GazingSorrow", ["응시하는 슬픔(어려움)"] = "GazingSorrow",
            ["샐리온"] = "Sallion", ["샐레아나"] = "Seleana", ["실라이론"] = "Silairon", ["실반"] = "Silban",
            ["루미너스"] = "Luminous", ["루미너스(EX)"] = "Luminous",
            ["샐리온 코어 마스터 던전"] = "Sallion", ["샐레아나 코어 마스터 던전"] = "Seleana", ["실라이론 코어 마스터 던전"] = "Silairon",
            ["실반 코어 마스터 던전"] = "Silban", ["루미너스 코어 마스터 던전"] = "Luminous",
            ["심층Ⅰ 코어 마스터"] = "Abyss", ["심층Ⅱ 코어 마스터"] = "Abyss", ["심층Ⅲ 코어 마스터"] = "Abyss",
            ["어비스 - 심층Ⅰ"] = "Abyss", ["어비스 - 심층Ⅱ"] = "Abyss", ["어비스 - 심층Ⅲ"] = "Abyss",
            ["어비스 보스전(EX)"] = "Abyss", ["이터널 플로어"] = "Abyss", ["심연의 보물창고"] = "AbyssTreasury", ["차원의 틈"] = "DimensionalGap",
            ["로카고스"] = "Lokagos", ["에토스"] = "Ethos", ["체리아"] = "Cheria", ["마티아"] = "Matia", ["라이코스"] = "Lycos", ["티로로스"] = "Tyroros",
            ["로카고스 코어 마스터"] = "Lokagos", ["에토스 코어 마스터"] = "Ethos", ["체리아 코어 마스터"] = "Cheria",
            ["마티아 코어 마스터"] = "Matia", ["라이코스 코어 마스터"] = "Lycos", ["티로로스 코어 마스터"] = "Tyroros",
            ["이클립스 토벌전"] = "SupplyRetrieval", ["보급품 탈환"] = "SupplyRetrieval", ["훈련소"] = "TrainingCenter", ["별동대"] = "DetachedForce",
            ["아페티리아 EX"] = "Apetiria", ["아페티리아"] = "Apetiria", ["최후의 결전"] = "Tyroros",
            ["어비스 - 심층"] = "Abyss", ["신조의 둥지"] = "Shinjo", ["고대 렐릭의 성소"] = "Shinjo", ["환희 · 슬픔"] = "FollowingJoy",
            ["코어 던전"] = "CoreDungeon", ["렐릭"] = "Shinjo", ["신조의 둥지 어려움"] = "Shinjo", ["청소 아르바이트"] = "Cleaning",
            ["프라바 방어전"] = "PravaDefense", ["베스티지"] = "Vestige", ["오를리 방어전 지옥"] = "OrlyDefense", ["카타콤 지옥"] = "Catacombs",
            ["시오칸 하임 보스 토벌전"] = "SiochanheimBosses", ["시오칸 하임 오딘 전면전"] = "SiochanheimOdin",
            ["필멸의 땅"] = "AbandonRoad", ["카디프"] = "AbandonRoad", ["오를란느"] = "AbandonRoad",
        };

        private static readonly Dictionary<(string File, bool Gray), ImageSource?> Cache = new();

        public static ImageSource? Get(string contentName, bool gray)
        {
            if (!FileByName.TryGetValue(contentName, out string? file)) return null;
            if (Cache.TryGetValue((file, gray), out ImageSource? cached)) return cached;

            ImageSource? image = Load(file, gray);
            Cache[(file, gray)] = image;
            return image;
        }

        private static readonly Dictionary<string, ImageSource?> TrimmedCache = new(StringComparer.Ordinal);

        /// <summary>양옆 빈 자리를 잘라 낸 그림. 글자 바로 옆에 놓을 때 쓴다.</summary>
        public static ImageSource? GetTrimmed(string contentName)
        {
            if (TrimmedCache.TryGetValue(contentName, out ImageSource? cached)) return cached;

            ImageSource? image = Get(contentName, gray: false);
            if (image is BitmapSource bitmap)
                image = TrimSides(bitmap);
            TrimmedCache[contentName] = image;
            return image;
        }

        private static BitmapSource TrimSides(BitmapSource source)
        {
            const int edgeLine = 3;            // 일부 초상은 왼쪽 끝에 옅은 세로줄이 있어 그 안쪽부터 본다
            const double minCoverage = 0.08;   // 이보다 옅은 세로줄은 빈 자리로 본다
            var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            int width = bgra.PixelWidth, height = bgra.PixelHeight, stride = width * 4;
            byte[] pixels = new byte[stride * height];
            bgra.CopyPixels(pixels, stride, 0);

            bool IsEmpty(int x)
            {
                int alpha = 0;
                for (int y = 0; y < height; y++)
                    alpha += pixels[y * stride + x * 4 + 3];
                return alpha < minCoverage * 255 * height;
            }

            int left = edgeLine, right = width - 1;
            while (left < right && IsEmpty(left)) left++;
            while (right > left && IsEmpty(right)) right--;
            if (right - left < width / 4) return source;

            var trimmed = new CroppedBitmap(bgra, new System.Windows.Int32Rect(left, 0, right - left + 1, height));
            trimmed.Freeze();
            return trimmed;
        }

        private static ImageSource? Load(string file, bool gray)
        {
            try
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri($"pack://application:,,,/TWChatOverlay;component/Data/images/Content/{file}.png", UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();
                return gray ? ToGray(bitmap) : bitmap;
            }
            catch (Exception ex)
            {
                AppLogger.Warn($"Content image load failed: {file}", ex);
                return null;
            }
        }

        /// <summary>투명도를 남긴 채 색만 뺀다 (Gray8 변환은 투명도를 잃는다).</summary>
        private static ImageSource ToGray(BitmapSource source)
        {
            var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            int stride = bgra.PixelWidth * 4;
            byte[] pixels = new byte[stride * bgra.PixelHeight];
            bgra.CopyPixels(pixels, stride, 0);
            for (int i = 0; i < pixels.Length; i += 4)
            {
                byte luma = (byte)((pixels[i] * 29 + pixels[i + 1] * 150 + pixels[i + 2] * 77) >> 8);
                pixels[i] = pixels[i + 1] = pixels[i + 2] = luma;
            }

            BitmapSource result = BitmapSource.Create(bgra.PixelWidth, bgra.PixelHeight, 96, 96, PixelFormats.Bgra32, null, pixels, stride);
            result.Freeze();
            return result;
        }
    }
}
