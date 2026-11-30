using System.Globalization;
using System.Text.RegularExpressions;
using ytDownloader.Models;

namespace ytDownloader.Services
{
    /// <summary>
    /// yt-dlp 출력 줄 → DownloadEvent (design D2-b, 순수 코드). 실행 1회마다 새 인스턴스를 쓴다(재생목록 순번·완료·오류 개수를 쌓음).
    /// 스레드 안전하지 않다: stdout·stderr 를 따로 읽으면 호출하는 쪽이 Parse 호출을 직렬화한다.
    /// 아래 템플릿 출력과, 템플릿이 무시될 때의 기본 출력 둘 다 해석한다. 해석 못 한 줄은 Log(Raw) 로 그대로 흘린다.
    /// 형식은 모두 [추정] — 최종 Windows 실측(design 7장)에서 확인.
    /// </summary>
    public sealed class YtDlpOutputParser
    {
        /// <summary>`--max-downloads` 도달 종료 코드 [추정]</summary>
        public const int MaxDownloadsReachedExitCode = 101;

        private const string ProgMarker = "YTD_PROG ";
        private const string PostMarker = "YTD_POST ";
        private const string DoneMarker = "YTD_DONE ";

        /// <summary>`--progress-template` 값(다운로드). 필드: 퍼센트|속도|남은 시간|재생목록 순번|재생목록 개수</summary>
        public const string ProgressTemplate =
            "download:" + ProgMarker + "%(progress._percent_str)s|%(progress._speed_str)s|%(progress._eta_str)s|%(info.playlist_autonumber)s|%(info.n_entries)s";

        /// <summary>`--progress-template` 값(후처리 = 변환 단계). `--print` 가 함축하는 quiet 에서 [Merger] 등 줄이 사라질 때를 대비 [추정]</summary>
        public const string PostprocessTemplate = "postprocess:" + PostMarker + "%(progress.postprocessor)s|%(progress.status)s";

        /// <summary>`--print` 값(영상 완료). 탭 구분: URL \t 제목 \t 최종 파일 경로</summary>
        public const string DonePrint = "after_move:" + DoneMarker + "%(webpage_url)s\t%(title)s\t%(filepath)s";

        private static readonly Regex Ansi = new(@"\x1B\[[0-9;]*[A-Za-z]", RegexOptions.Compiled);
        private static readonly Regex ItemLine = new(
            @"^\[download\] Downloading (?:item|video) (?<i>\d+) of (?<n>\d+)", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex ProgressLine = new(
            @"^\[download\]\s+(?<pct>\d+(?:\.\d+)?)%(?:.*?\sat\s+(?<speed>Unknown(?: speed| B/s)?|\S+))?(?:.*?\sETA\s+(?<eta>\S+))?",
            RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly Regex PostprocessorLine = new(@"^\[(?<pp>\w+)\]\s", RegexOptions.Compiled | RegexOptions.CultureInvariant);
        private static readonly HashSet<string> ConvertPostprocessors = new(StringComparer.Ordinal)
        {
            "Merger", "ExtractAudio", "VideoConvertor", "VideoRemuxer", "ffmpeg", "EmbedThumbnail", "Metadata",
        };

        private int? _index;
        private int? _count;

        /// <summary>VideoDone 개수</summary>
        public int DoneCount { get; private set; }

        /// <summary>"ERROR:" 줄 개수(재생목록 `--ignore-errors` 에서 실패 영상 수로 씀 [추정])</summary>
        public int ErrorCount { get; private set; }

        /// <summary>마지막 "ERROR:" 줄</summary>
        public string? LastErrorLine { get; private set; }

        /// <summary>출력 한 줄 → 이벤트 0~2개. 빈 줄(공백뿐)만 이벤트 없음</summary>
        public IReadOnlyList<DownloadEvent> Parse(string line)
        {
            string text = Ansi.Replace(line, "").TrimEnd();
            if (text.Length == 0)
                return Array.Empty<DownloadEvent>();

            if (text.StartsWith(DoneMarker, StringComparison.Ordinal))
            {
                // 제목에 탭이 섞여도 URL(첫 탭 앞)·경로(마지막 탭 뒤)는 탭이 없다
                string body = text.Substring(DoneMarker.Length);
                int first = body.IndexOf('\t');
                int last = body.LastIndexOf('\t');
                if (first >= 0 && last > first)
                {
                    DoneCount++;
                    return new DownloadEvent[] { new DownloadEvent.VideoDone(body[..first], body[(first + 1)..last], body[(last + 1)..], null) };
                }
            }
            else if (text.StartsWith(ProgMarker, StringComparison.Ordinal))
            {
                string[] f = text.Substring(ProgMarker.Length).Split('|');
                if (f.Length >= 3)
                {
                    if (f.Length >= 5)
                    {
                        _index = ToInt(f[3]) ?? _index;
                        _count = ToInt(f[4]) ?? _count;
                    }
                    return new DownloadEvent[] { Progress(DownloadStage.Download, ToPercent(f[0]), Known(f[1]), Known(f[2])) };
                }
            }
            else if (text.StartsWith(PostMarker, StringComparison.Ordinal))
            {
                return new DownloadEvent[] { Progress(DownloadStage.Convert, null, null, null) };
            }
            else if (ItemLine.Match(text) is { Success: true } item)
            {
                _index = int.Parse(item.Groups["i"].Value, CultureInfo.InvariantCulture);
                _count = int.Parse(item.Groups["n"].Value, CultureInfo.InvariantCulture);
                return new DownloadEvent[] { Progress(DownloadStage.Download, 0, null, null), Raw(text) };
            }
            else if (ProgressLine.Match(text) is { Success: true } prog)
            {
                return new DownloadEvent[]
                {
                    Progress(DownloadStage.Download, ToPercent(prog.Groups["pct"].Value), Known(prog.Groups["speed"].Value), Known(prog.Groups["eta"].Value)),
                };
            }
            else if (PostprocessorLine.Match(text) is { Success: true } pp && IsConvert(pp.Groups["pp"].Value))
            {
                return new DownloadEvent[] { Progress(DownloadStage.Convert, null, null, null), Raw(text) };
            }
            else if (text.StartsWith("ERROR:", StringComparison.Ordinal))
            {
                ErrorCount++;
                LastErrorLine = text;
            }

            return new DownloadEvent[] { Raw(text) };
        }

        /// <summary>
        /// 종료 판정 (F2·F3, design D2). 취소 → Cancelled. 종료 코드 0·101(최대 N 도달 [추정])을 정상 종료로 본다.
        /// 재생목록: 받은 영상 ≥1 → Completed(종료 코드 무관), 0개·ERROR 줄 0개·정상 종료 → Completed(T2.7 "새 영상 없음" =
        /// Completed 이고 DoneCount 0), 그 밖 → Failed. 단일 영상: 정상 종료 → Completed, 그 밖 → Failed(ProcessError).
        /// 종료 실패(StopFailed)·사전 검사 실패는 실행 쪽이 직접 만든다.
        /// </summary>
        public static DownloadResult Judge(int exitCode, bool cancelled, bool isPlaylist, int doneCount, int errorCount, string? lastErrorLine)
        {
            bool normalExit = exitCode is 0 or MaxDownloadsReachedExitCode;
            DownloadOutcome outcome =
                cancelled ? DownloadOutcome.Cancelled
                : isPlaylist ? (doneCount > 0 || (errorCount == 0 && normalExit) ? DownloadOutcome.Completed : DownloadOutcome.Failed)
                : normalExit ? DownloadOutcome.Completed
                : DownloadOutcome.Failed;
            DownloadFailureReason reason = outcome == DownloadOutcome.Failed ? DownloadFailureReason.ProcessError : DownloadFailureReason.None;
            return new DownloadResult(outcome, reason, exitCode, lastErrorLine, doneCount, isPlaylist ? errorCount : 0);
        }

        private DownloadEvent Progress(DownloadStage stage, double? percent, string? speed, string? eta) =>
            new DownloadEvent.Progress(stage, percent, speed, eta, _index, _count);

        private static DownloadEvent Raw(string text) => new DownloadEvent.Log(LogEntry.Raw(text));

        private static bool IsConvert(string name) =>
            ConvertPostprocessors.Contains(name) || name.StartsWith("Fixup", StringComparison.Ordinal);

        private static double? ToPercent(string s) =>
            double.TryParse(s.Trim().TrimEnd('%'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;

        private static int? ToInt(string s) =>
            int.TryParse(s.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out int v) ? v : null;

        /// <summary>yt-dlp 의 "값 없음" 표기(NA·Unknown…)·빈 값 → null</summary>
        private static string? Known(string s)
        {
            string t = s.Trim();
            return t.Length == 0 || t == "NA" || t.StartsWith("Unknown", StringComparison.Ordinal) ? null : t;
        }
    }
}
