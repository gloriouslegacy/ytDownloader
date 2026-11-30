using System.Text.RegularExpressions;
using ytDownloader.Models;

namespace ytDownloader.Services
{
    /// <summary>
    /// DownloadOptions → yt-dlp 인자 토큰 목록 (design D2-b, 순수 함수).
    /// 토큰 1개 = ProcessStartInfo.ArgumentList 한 칸 — 값에 따옴표·공백·"--" 가 있어도 별도 옵션이 되지 않는다.
    /// </summary>
    public static class YtDlpArguments
    {
        private static readonly Regex SafeSubtitleLang = new(@"^[A-Za-z0-9,_.*-]+\z");

        /// <summary>자막 언어가 허용 문자만인지. 아니면 Build 가 자막 옵션을 뺀다(경고 로그는 호출 쪽)</summary>
        public static bool IsSafeSubtitleLang(string? lang) => lang != null && SafeSubtitleLang.IsMatch(lang);

        /// <param name="ffmpegAvailable">false 면 ffmpeg 필요 프리셋은 ArgsWithoutFfmpeg 를 쓴다(null 이 아님은 호출 쪽 사전 검사가 보장, F2)</param>
        public static IReadOnlyList<string> Build(DownloadOptions options, DateTime now, bool ffmpegAvailable)
        {
            string timestamp = now.ToString("yyyyMMdd_HHmmss");
            var args = new List<string>
            {
                // 한글 출력
                "--encoding", "utf-8",
                // 진행·변환·영상 완료를 YtDlpOutputParser 가 읽는 형식으로
                "--newline", "--progress",
                "--progress-template", YtDlpOutputParser.ProgressTemplate,
                "--progress-template", YtDlpOutputParser.PostprocessTemplate,
                "--print", YtDlpOutputParser.DonePrint,
            };

            // 저장 폴더는 -P 로 템플릿과 분리: 경로의 % 가 출력 템플릿으로 해석되지 않는다.
            // 파일 위치 = 폴더 + 템플릿(기존 -o "폴더\템플릿" 과 같음). "home:" 을 붙여 경로 앞부분이 -P 의 TYPES 로 읽히지 않게 한다
            string[] savePath = { "-P", "home:" + options.SavePath };

            // 포맷에 따른 옵션 설정. 표에 없는 값(손상된 설정 파일)은 DownloadService 사전 검사가 실행 전에 막는다(F2)
            FormatPreset? preset = FormatPreset.All.FirstOrDefault(p => p.Id == options.Format);
            if (preset != null)
            {
                args.AddRange(savePath);
                args.AddRange(new[] { "-o", $"%(title)s_{timestamp}_{preset.FileSuffix}.%(ext)s" });
                args.AddRange(!ffmpegAvailable && preset.RequiresFfmpeg ? preset.ArgsWithoutFfmpeg! : preset.Args);
            }

            if (options.SingleVideoOnly)
                args.Add("--no-playlist");

            // 자막 형식은 srt·vtt 만, 그 밖(기존 ass 포함)은 srt(F4)
            if (options.DownloadSubtitle && IsSafeSubtitleLang(options.SubtitleLang))
                args.AddRange(new[] { "--write-sub", "--sub-lang", options.SubtitleLang, "--sub-format",
                    string.Equals(options.SubtitleFormat, "vtt", StringComparison.OrdinalIgnoreCase) ? "vtt" : "srt" });

            if (options.SaveThumbnail)
                args.Add("--write-thumbnail");

            if (options.UseStructuredFolder)
            {
                args.AddRange(savePath);
                args.AddRange(new[] { "-o", $"%(uploader)s/%(playlist)s/%(title)s_{timestamp}_%(ext)s.%(ext)s" });
            }

            // 최대 N: 0 = 전부 → 인자를 넘기지 않는다(S10, design D2-b)
            if (options.IsChannelMode && options.MaxDownloads != 0)
                args.AddRange(new[] { "--max-downloads", options.MaxDownloads.ToString() });

            // "--" 뒤는 옵션으로 읽지 않는다: URL 이 "-" 로 시작해도 옵션이 되지 않는다
            args.AddRange(new[] { "--windows-filenames", "--", options.Url });
            return args;
        }
    }
}
