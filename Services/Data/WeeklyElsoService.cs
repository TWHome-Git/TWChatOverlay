using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;

namespace TWChatOverlay.Services
{
    /// <summary>기간 동안의 엘소 획득 합계. 스크롤은 사용하기 전이라 따로 센다.</summary>
    public sealed class ElsoTotals
    {
        /// <summary>스크롤이 아닌 ELSO 획득(포인트로 바로 들어온 것).</summary>
        public long DirectPoints { get; set; }

        /// <summary>획득한 엘소 스크롤 — 스크롤 한 장의 포인트 → 장 수.</summary>
        public SortedDictionary<long, long> Scrolls { get; } = new();

        /// <summary>몇 장인지 로그에 적히지 않은 스크롤 획득 줄 수. 장 수를 알 수 없어 합계에 넣지 않는다.</summary>
        public long UncountedScrollLines { get; set; }

        public long ScrollCount => Scrolls.Values.Sum();
        public long ScrollPoints => Scrolls.Sum(x => x.Key * x.Value);

        /// <summary>획득 + 스크롤. 시드의 "억"처럼 크게 보이는 합계라 만 단위로 줄인다.</summary>
        public string FormatTotal()
        {
            long total = DirectPoints + ScrollPoints;
            return total >= 10_000 ? $"{total / 10_000:N0}만" : $"{total:N0}";
        }

        public void Add(ElsoTotals other)
        {
            DirectPoints += other.DirectPoints;
            UncountedScrollLines += other.UncountedScrollLines;
            foreach (var (points, count) in other.Scrolls)
                AddScroll(points, count);
        }

        public void AddScroll(long points, long count)
            => Scrolls[points] = Scrolls.GetValueOrDefault(points) + count;

        /// <summary>스크롤 값에 붙이는 설명 — 포인트별 장 수와 빠진 획득.</summary>
        public string DescribeScrolls()
        {
            string text = "획득한 엘소 스크롤을 포인트로 바꾼 값입니다. 사용했는지와 상관없이 얻은 때에 셉니다.";
            if (ScrollCount > 0)
                text += $"\n모두 {ScrollCount:N0}개";
            foreach (var (points, count) in Scrolls.Reverse())
                text += $"\n  {points:N0} 포인트 × {count:N0}개 = {points * count:N0}";
            if (UncountedScrollLines > 0)
                text += $"\n게임 로그에 개수가 적히지 않은 획득 {UncountedScrollLines:N0}번은 빠져 있습니다.";
            return text;
        }
    }

    /// <summary>
    /// 주간 엘소 획득량 집계. 스크롤이 아닌 획득과 스크롤 획득을 나눠 센다.
    /// 원본 채팅 로그를 날짜별로 읽어 <c>Logs\Elso\ElsoDaily.tsv</c>에 하루 한 줄로 보관한다 — 원본이 지워져도 지난 주가 남는다.
    /// 오늘은 보관하지 않고 읽은 위치를 메모리에 들고 이어 읽는다. 실시간 줄을 따로 세지 않으므로 꺼져 있던 동안도 빠지지 않는다.
    /// </summary>
    public sealed class WeeklyElsoService
    {
        // 분류 규칙 번호 — 규칙이 바뀌면 올려서 원본이 남아 있는 날짜를 다시 읽게 한다
        private const int ScanVersion = 1;

        // 시작 패스에서 미리 읽어 두는 범위. 그보다 오래된 날짜는 통계 창에서 그 주를 볼 때 읽는다.
        private const int CatchUpDays = 14;

        private sealed record DayRecord(int Version, long Length, ElsoTotals Totals);

        private static string DataPath => Path.Combine(LogStoragePaths.ElsoDirectory, "ElsoDaily.tsv");

        private readonly object _lock = new();
        private SortedDictionary<DateTime, DayRecord>? _days;

        // 오늘 파일을 어디까지 읽었는지 (날짜 · 경로가 바뀌면 처음부터)
        private readonly object _todayLock = new();
        private string? _todayPath;
        private long _todayPosition;
        private DayCollector _todayCollector = new();

        // ───────────────────────── 로그 줄 분류 ─────────────────────────

        /// <summary>
        /// 하루치 줄을 순서대로 받아 센다. 규칙은 원본 로그 371일(2025-12-12 ~ 2026-12-16)의 엘소 줄 전부를 뽑아
        /// 스크롤 사용 줄("엘소 스크롤 (N 포인트)을(를) M개를 사용하여")의 장 수와 맞춰 정했다.
        /// </summary>
        public sealed class DayCollector
        {
            private const RegexOptions Options = RegexOptions.Compiled | RegexOptions.CultureInvariant;

            // "[엘소 1포인트]을(를) [3]개 획득하였습니다." — 사냥 중 떨어지는 포인트. 스크롤이 아니라 바로 들어온다
            private static readonly Regex DropRegex = new(
                @"\[엘소 (?<p>[\d,]+)포인트\]을\(를\) \[(?<n>[\d,]+)\]개 획득", Options);

            // "… 보상으로 3만 1500 Elso를 획득했습니다." · "… 성공하여 10000 ELSO를 획득했습니다." · "[315]ELSO를 습득했습니다."
            // · "루미나의 회랑 ELSO 획득량 증가 효과로 [5] ELSO 포인트를 추가로 획득했습니다."
            private static readonly Regex DirectRegex = new(
                @"(?:(?<man>[\d,]+)\s*만)?\s*\[?(?<n>[\d,]*)\]?\s*ELSO(?: 포인트)?를 (?:추가로 )?(?:획득|습득)",
                Options | RegexOptions.IgnoreCase);

            private static readonly Regex ScrollRegex = new(
                @"\[엘소 스크롤 \((?<p>[\d,]+) 포인트\)\](?:을\(를\)| 아이템을)? ?(?:\[?(?<n>[\d,]+)\]?개)?", Options);

            private static readonly Regex DualBoostRegex = new(
                @"듀얼 부스트의 효과로 보상이 추가로 드랍되었습니다\. \(엘소 스크롤 ?(?:\((?<p>[\d,]+) 포인트)?", Options);
            // 위 문구가 "(엘소 스크롤"에서 잘리고 남은 다음 줄 "(50 포인트))" — 조각이 길어 줄바꿈 병합이 붙이지 않는다
            private static readonly Regex DualBoostTailRegex = new(@"\] \((?<p>[\d,]+) 포인트\)\)", Options);

            public ElsoTotals Totals { get; } = new();

            // 문구가 잘린 듀얼 부스트 줄의 시각 — 바로 다음 줄에서 포인트를 읽는다
            private string? _dualBoostWrappedTime;
            // 장 수 없이 "[엘소 스크롤 (50 포인트)] 아이템을 획득하였습니다."만 찍힌 줄 — 바로 다음 줄을 봐야 안다
            private long _uncountedPending = -1;
            // 마지막 "콘텐츠 클리어 기본 보상" 스크롤 (같은 초의 듀얼 부스트가 같은 장 수를 한 번 더 준다)
            private (string Time, long Points, long Count) _lastBaseReward = (string.Empty, 0, 0);

            /// <param name="html">줄바꿈 병합이 끝난 원본 한 줄. 엘소와 무관한 줄도 모두 넣는다(다음 줄 판정).</param>
            public void Feed(string html)
            {
                if (_dualBoostWrappedTime is string wrappedTime)
                {
                    _dualBoostWrappedTime = null;
                    Match tail = DualBoostTailRegex.Match(RawChatLogReader.NormalizeText(html));
                    if (tail.Success)
                    {
                        AddDualBoost(wrappedTime, tail);
                        return;
                    }
                }

                bool relevant = html.Contains("ff64ff", StringComparison.OrdinalIgnoreCase) &&
                                (html.Contains("엘소", StringComparison.Ordinal) || html.Contains("elso", StringComparison.OrdinalIgnoreCase));
                if (!relevant)
                {
                    SettlePending(false);
                    return;
                }

                string text = RawChatLogReader.NormalizeText(html);
                int bodyStart = text.IndexOf(']') + 1;
                string time = text[..bodyStart];
                string body = text[bodyStart..].TrimStart();

                bool isDoubleReward = body.StartsWith("더블 리워드 추가 보상으로", StringComparison.Ordinal);
                SettlePending(isDoubleReward && body.Contains("엘소 스크롤", StringComparison.Ordinal));

                // 가지고 있던 스크롤 · 꾸러미 · 교환권을 쓴 줄 (스크롤은 얻을 때 이미 셌다)
                if (body.Contains("사용하여", StringComparison.Ordinal))
                    return;

                // 앞 줄의 풀이라 세면 두 번 센다: "앞서 획득한 엘소 스크롤 … [1+1] 이벤트를 통해",
                // "획득한 Elso 포인트 중에서 [1,500] Elso 포인트는 루미나의 회랑 …"(앞 줄 3만 1500에 이미 들어 있다)
                if (body.StartsWith("앞서 획득한", StringComparison.Ordinal) || body.StartsWith("획득한", StringComparison.Ordinal))
                    return;

                Match dual = DualBoostRegex.Match(body);
                if (dual.Success)
                {
                    if (dual.Groups["p"].Success)
                        AddDualBoost(time, dual);
                    else
                        _dualBoostWrappedTime = time;
                    return;
                }

                Match scroll = ScrollRegex.Match(body);
                if (scroll.Success)
                {
                    // 등급 · 구역 클리어 보상 안내: 바로 앞의 "[엘소 스크롤 …]을(를) [7]개" 줄과 같은 획득이다
                    if (body.Contains("등급 보상으로", StringComparison.Ordinal) || body.Contains("구역 클리어 보상으로", StringComparison.Ordinal))
                        return;

                    long points = Parse(scroll.Groups["p"].Value);
                    if (!scroll.Groups["n"].Success)
                    {
                        _uncountedPending = points;
                        return;
                    }

                    long count = Parse(scroll.Groups["n"].Value);
                    Totals.AddScroll(points, count);
                    if (body.StartsWith("콘텐츠 클리어 기본 보상으로", StringComparison.Ordinal))
                        _lastBaseReward = (time, points, count);
                    return;
                }

                Match drop = DropRegex.Match(body);
                if (drop.Success)
                {
                    Totals.DirectPoints += Parse(drop.Groups["p"].Value) * Parse(drop.Groups["n"].Value);
                    return;
                }

                Match direct = DirectRegex.Match(body);
                if (direct.Success)
                    Totals.DirectPoints += Parse(direct.Groups["man"].Value) * 10_000 + Parse(direct.Groups["n"].Value);
            }

            /// <summary>
            /// 클리어 기본 보상(아페티리아 · 어비스 심연의 50 포인트)은 듀얼 부스트 몫이 장 수 없이 이 줄로만 찍히고, 같은 초의 기본 보상과 같은 장 수가 들어온다.
            /// 심연의 1 · 10 포인트는 얻은 장 수가 "[엘소 스크롤 …]을(를) [14]개" 줄로 따로 찍혀 여기서는 세지 않는다.
            /// </summary>
            private void AddDualBoost(string time, Match match)
            {
                if (_lastBaseReward.Time == time && _lastBaseReward.Points == Parse(match.Groups["p"].Value))
                    Totals.AddScroll(_lastBaseReward.Points, _lastBaseReward.Count);
            }

            /// <summary>
            /// 장 수가 없는 줄 바로 다음이 "더블 리워드 추가 보상으로 … [22]개 추가 획득"이면 그 22가 둘을 합친 장 수다
            /// (사용 줄과 맞춰 확인). 아니면 몇 장인지 알 수 없다.
            /// </summary>
            private void SettlePending(bool followedByDoubleReward)
            {
                if (_uncountedPending < 0)
                    return;
                if (!followedByDoubleReward)
                    Totals.UncountedScrollLines++;
                _uncountedPending = -1;
            }

            /// <summary>더 올 줄이 없을 때(지난 날짜 파일의 끝).</summary>
            public void Complete() => SettlePending(false);

            private static long Parse(string digits)
                => long.TryParse(digits.Replace(",", string.Empty), NumberStyles.None, CultureInfo.InvariantCulture, out long value) ? value : 0;
        }

        // ───────────────────────── 조회 ─────────────────────────

        /// <summary><paramref name="from"/> ~ <paramref name="to"/>(포함)의 합계. 보관분이 없는 지난 날짜는 원본에서 읽어 보관한다.</summary>
        public Task<ElsoTotals> SumAsync(string? chatLogFolder, DateTime from, DateTime to)
            => Task.Run(() => Sum(chatLogFolder, from.Date, to.Date));

        private ElsoTotals Sum(string? chatLogFolder, DateTime from, DateTime to)
        {
            DateTime today = DateTime.Today;
            var total = new ElsoTotals();
            List<RawLogFile> files = RawChatLogReader.EnumerateFiles(chatLogFolder, from, to);

            var stale = files.Where(f => f.Date < today && IsStale(f.Date, GetLength(f.Path))).ToList();
            Parallel.ForEach(stale, new ParallelOptions { MaxDegreeOfParallelism = 4 }, file =>
            {
                try
                {
                    long length = GetLength(file.Path);
                    var collector = new DayCollector();
                    foreach (string html in ReadMergedLines(file.Path, 0, length))
                        collector.Feed(html);
                    collector.Complete();
                    Store(file.Date, length, collector.Totals);
                }
                catch (Exception ex)
                {
                    AppLogger.Warn($"Failed to scan ELSO gains from '{Path.GetFileName(file.Path)}'.", ex);
                }
            });
            if (stale.Count > 0)
                Save();

            lock (_lock)
            {
                foreach (var (date, record) in LoadDays())
                {
                    if (date >= from && date <= to && date < today)
                        total.Add(record.Totals);
                }
            }

            RawLogFile? todayFile = files.FirstOrDefault(f => f.Date == today);
            if (todayFile != null)
                AddToday(todayFile.Path, total);
            return total;
        }

        private void AddToday(string path, ElsoTotals total)
        {
            lock (_todayLock)
            {
                // 게임이 쓰는 중인 줄은 다음에 읽는다
                long end = RawChatLogReader.FindLineBoundary(path, GetLength(path));
                if (_todayPath != path || end < _todayPosition)
                {
                    _todayPath = path;
                    _todayPosition = 0;
                    _todayCollector = new DayCollector();
                }

                if (end > _todayPosition)
                {
                    foreach (string html in ReadMergedLines(path, _todayPosition, end))
                        _todayCollector.Feed(html);
                    _todayPosition = end;
                }

                total.Add(_todayCollector.Totals);
            }
        }

        /// <summary>
        /// <see cref="RawChatLogReader.ReadMergedLines"/>와 같은 규칙으로 <paramref name="start"/>(줄 경계여야 한다) ~ <paramref name="end"/> 바이트 구간만 읽는다.
        /// </summary>
        private static IEnumerable<string> ReadMergedLines(string path, long start, long end)
        {
            var buffer = new List<string>();
            var merger = new LineMerger(buffer.Add);
            using FileStream file = RawChatLogReader.OpenShared(path);
            if (start > 0)
                file.Seek(start, SeekOrigin.Begin);
            using var stream = new LengthLimitedStream(file, Math.Max(0, end - start));
            using var reader = new StreamReader(stream, RawChatLogReader.Cp949, detectEncodingFromByteOrderMarks: true, bufferSize: 1 << 20);
            string? physical;
            while ((physical = reader.ReadLine()) != null)
            {
                foreach (string piece in RawChatLogReader.SplitLine(physical))
                    merger.Push(piece);
                foreach (string line in buffer)
                    yield return line;
                buffer.Clear();
            }
            merger.Flush();
            foreach (string line in buffer)
                yield return line;
        }

        // ───────────────────────── 보관본 ─────────────────────────

        private static long GetLength(string path)
        {
            try { return new FileInfo(path).Length; }
            catch { return 0; }
        }

        private bool IsStale(DateTime date, long length)
        {
            lock (_lock)
                return !(LoadDays().TryGetValue(date, out DayRecord? record) && record.Version >= ScanVersion && record.Length == length);
        }

        private void Store(DateTime date, long length, ElsoTotals totals)
        {
            lock (_lock)
                LoadDays()[date] = new DayRecord(ScanVersion, length, totals);
        }

        /// <summary>한 줄 = 날짜 · 규칙 번호 · 읽은 파일 길이 · 바로 얻은 포인트 · 장 수를 모르는 줄 · 스크롤("50:20;10:3").</summary>
        private SortedDictionary<DateTime, DayRecord> LoadDays()
        {
            if (_days != null)
                return _days;

            _days = new SortedDictionary<DateTime, DayRecord>();
            try
            {
                if (File.Exists(DataPath))
                {
                    foreach (string line in File.ReadLines(DataPath))
                    {
                        string[] c = line.Split('\t');
                        if (c.Length < 6 ||
                            !DateTime.TryParseExact(c[0], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime date) ||
                            !int.TryParse(c[1], out int version) || !long.TryParse(c[2], out long length) ||
                            !long.TryParse(c[3], out long direct) || !long.TryParse(c[4], out long uncounted))
                            continue;

                        var totals = new ElsoTotals { DirectPoints = direct, UncountedScrollLines = uncounted };
                        foreach (string pair in c[5].Split(';', StringSplitOptions.RemoveEmptyEntries))
                        {
                            string[] kv = pair.Split(':');
                            if (kv.Length == 2 && long.TryParse(kv[0], out long points) && long.TryParse(kv[1], out long count))
                                totals.AddScroll(points, count);
                        }
                        _days[date] = new DayRecord(version, length, totals);
                    }
                }
            }
            catch (Exception ex)
            {
                AppLogger.Warn("Failed to load the ELSO daily archive.", ex);
            }
            return _days;
        }

        private void Save()
        {
            lock (_lock)
            {
                try
                {
                    Directory.CreateDirectory(LogStoragePaths.ElsoDirectory);
                    var sb = new StringBuilder();
                    foreach (var (date, r) in LoadDays())
                    {
                        sb.Append(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append('\t')
                          .Append(r.Version).Append('\t').Append(r.Length).Append('\t')
                          .Append(r.Totals.DirectPoints).Append('\t').Append(r.Totals.UncountedScrollLines).Append('\t')
                          .AppendJoin(';', r.Totals.Scrolls.Select(x => $"{x.Key}:{x.Value}")).Append('\n');
                    }

                    string temp = DataPath + ".tmp";
                    File.WriteAllText(temp, sb.ToString(), new UTF8Encoding(false));
                    File.Move(temp, DataPath, overwrite: true);
                }
                catch (Exception ex)
                {
                    AppLogger.Warn("Failed to save the ELSO daily archive.", ex);
                }
            }
        }

        // ───────────────────────── 시작 패스 ─────────────────────────

        /// <summary>시작할 때 원본 로그 공용 패스에 올라타 최근 지난 날짜 중 보관분이 없는 날을 읽는 소비자. 오늘은 창이 이어 읽는다.</summary>
        public IRawLogScanConsumer CreateScanConsumer() => new ScanConsumer(this);

        private sealed class ScanConsumer : IRawLogScanConsumer
        {
            private readonly WeeklyElsoService _owner;
            private DateTime _today;
            private long _length;
            private DayCollector? _collector;
            private int _stored;

            public ScanConsumer(WeeklyElsoService owner)
            {
                _owner = owner;
            }

            public void BeginScan(IReadOnlyList<RawLogFile> files) => _today = DateTime.Today;

            public bool BeginFile(RawLogFile file, long fileLength)
            {
                // 보관 길이는 조회 쪽과 같이 파일 전체 길이로 견준다. 끝난 파일은 줄바꿈으로 끝나 둘이 같다
                if (file.Date >= _today || file.Date < _today.AddDays(-CatchUpDays) || !_owner.IsStale(file.Date, GetLength(file.Path)))
                    return false;

                _length = fileLength;
                _collector = new DayCollector();
                return true;
            }

            public void OnLine(RawLogLine line) => _collector?.Feed(line.Html);

            public void EndFile(RawLogFile file, RawLogReadOutcome outcome)
            {
                DayCollector? collector = _collector;
                _collector = null;
                if (collector == null || outcome != RawLogReadOutcome.Completed)
                    return; // 끝까지 못 읽은 날은 다음에 다시 읽는다

                collector.Complete();
                _owner.Store(file.Date, _length, collector.Totals);
                _stored++;
            }

            public void EndScan(bool completed)
            {
                if (_stored > 0)
                    _owner.Save();
                _stored = 0;
            }
        }
    }
}
