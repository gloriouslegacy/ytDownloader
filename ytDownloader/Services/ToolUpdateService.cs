using Newtonsoft.Json.Linq;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ytDownloader.Services.Tools;

namespace ytDownloader.Services
{
    /// <summary>
    /// yt-dlp 및 ffmpeg 업데이트 서비스. 시작 흐름(MainWindow.Updates)이 9b2 에서 UpdateChecker 로 바뀔 때까지만 남는 파사드:
    /// 도구별 확인(현재·최신) → 없거나 새 버전이면 설치를 차례로 부른다
    /// </summary>
    public class ToolUpdateService
    {
        private readonly YtDlpTool _ytDlp;
        private readonly FfmpegTool _ffmpeg;

        /// <summary>
        /// 로그 메시지 출력 이벤트
        /// </summary>
        public event Action<string>? LogMessage;

        public ToolUpdateService()
        {
            var paths = new ToolPaths();
            _ytDlp = new YtDlpTool(paths);
            _ffmpeg = new FfmpegTool(paths);
        }

        /// <summary>
        /// 모든 도구 업데이트 (yt-dlp, ffmpeg 순차 실행)
        /// </summary>
        public async Task UpdateAllToolsAsync()
        {
            await UpdateAsync("yt-dlp", _ytDlp.GetCurrentVersionAsync, _ytDlp.GetLatestVersionAsync, YtDlpTool.IsNewer, _ytDlp.InstallOrUpdateAsync);
            await UpdateAsync("ffmpeg", _ffmpeg.GetCurrentVersionAsync, _ffmpeg.GetLatestVersionAsync, FfmpegTool.IsNewer, _ffmpeg.InstallOrUpdateAsync);
        }

        /// <summary>없으면 설치, 있으면 최신과 비교해 새 버전일 때만 설치. 확인 실패면 설치하지 않는다(원인은 각 도구가 Trace 로 남김)</summary>
        private async Task UpdateAsync(string name, Func<Task<ToolVersionResult>> current, Func<Task<ToolVersionResult>> latest,
            Func<string, string, bool> isNewer, Func<Task<bool>> install)
        {
            // shortcut: 아래 한국어 문구는 이동 전 도구 코드의 문구 그대로, 9b2 에서 파사드와 함께 삭제
            LogMessage?.Invoke($"⏳ {name} 업데이트 확인 중...");
            ToolVersionResult now = await current();
            bool ok = !now.Failed;
            if (ok && now.Version == null)
                ok = await install();
            else if (ok)
            {
                ToolVersionResult newest = await latest();
                ok = !newest.Failed && (!isNewer(now.Version!, newest.Version!) || await install());
            }
            LogMessage?.Invoke(ok ? $"✅ {name} 업데이트 확인 완료" : $"❌ {name} 업데이트 오류");
        }
    }
}

namespace ytDownloader.Services.Tools
{
    /// <summary>
    /// 버전 확인 결과(F7). Failed 면 "확인 실패"(네트워크·실행 오류, 원인은 Trace).
    /// Failed 가 아니고 Version 이 null 이면 설치되어 있지 않음(현재 버전 확인에서만)
    /// </summary>
    public sealed record ToolVersionResult(string? Version, bool Failed)
    {
        public static readonly ToolVersionResult NotInstalled = new(null, false);
        public static readonly ToolVersionResult CheckFailed = new(null, true);
    }

    /// <summary>도구 확인·설치가 함께 쓰는 외부 I/O(design D6 외부 호출 표): GitHub API 10초, 내려받기 5분, 재시도 없음</summary>
    internal static class ToolIo
    {
        private static readonly TimeSpan ApiTimeout = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan DownloadTimeout = TimeSpan.FromMinutes(5);
        // 로컬 --version 실행 상한(design 표에 없음, 가정): yt-dlp.exe 는 압축 풀기 때문에 첫 실행이 수 초 걸린다
        private static readonly TimeSpan ProcessTimeout = TimeSpan.FromSeconds(30);
        private const long ChecksumMaxBytes = 1L << 20;

        /// <summary>GitHub releases/latest JSON. 실패는 HttpRequestException·TaskCanceledException(타임아웃)·JsonException 으로 올린다</summary>
        public static async Task<JObject> GetLatestReleaseAsync(string apiUrl)
        {
            using var http = CreateClient(ApiTimeout);
            return JObject.Parse(await http.GetStringAsync(apiUrl));
        }

        /// <summary>
        /// url 을 path 에 받는다(전체 5분, maxBytes 상한). 실패는 HttpRequestException·OperationCanceledException(타임아웃)·IOException,
        /// 상한 초과·https 아닌 최종 주소는 InvalidDataException 으로 올린다. 덜 받은 path 는 호출자가 지운다
        /// </summary>
        public static async Task DownloadToFileAsync(string url, string path, long maxBytes)
        {
            using var cts = new CancellationTokenSource(DownloadTimeout);
            await using var file = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None);
            await DownloadAsync(url, file, maxBytes, cts.Token);
        }

        /// <summary>
        /// path 의 SHA-256 을 sumsUrl 체크섬 파일(1MB 상한, 10초)의 fileName 줄과 비교한다(fail-closed).
        /// 줄이 없거나 다르면 InvalidDataException, 체크섬 파일 받기 실패는 DownloadToFileAsync 와 같은 예외
        /// </summary>
        public static async Task VerifyChecksumAsync(string path, string sumsUrl, string fileName)
        {
            using var cts = new CancellationTokenSource(ApiTimeout);
            using var sums = new MemoryStream();
            await DownloadAsync(sumsUrl, sums, ChecksumMaxBytes, cts.Token);
            string? expected = FindChecksum(Encoding.UTF8.GetString(sums.GetBuffer(), 0, (int)sums.Length), fileName)
                ?? throw new InvalidDataException($"checksum missing file={fileName}");
            await using var file = File.OpenRead(path);
            if (!Convert.ToHexString(await SHA256.HashDataAsync(file)).Equals(expected, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"checksum mismatch file={fileName}");
        }

        /// <summary>sha256sum 형식 줄("&lt;64 hex&gt;  [*]&lt;파일명&gt;")에서 파일명이 정확히 같은 줄의 해시, 없거나 형식이 깨지면 null</summary>
        public static string? FindChecksum(string sums, string fileName)
        {
            foreach (string line in sums.Split('\n'))
            {
                Match m = Regex.Match(line.Trim(), @"^([0-9a-fA-F]{64})\s+\*?(\S.*)$");
                if (m.Success && m.Groups[2].Value == fileName)
                    return m.Groups[1].Value;
            }
            return null;
        }

        private static async Task DownloadAsync(string url, Stream target, long maxBytes, CancellationToken token)
        {
            using var http = CreateClient(Timeout.InfiniteTimeSpan);
            using var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token);
            response.EnsureSuccessStatusCode();
            if (response.RequestMessage?.RequestUri?.Scheme != Uri.UriSchemeHttps)
                throw new InvalidDataException($"download not https name={Path.GetFileName(url)}");
            if (response.Content.Headers.ContentLength > maxBytes)
                throw new InvalidDataException($"download too large name={Path.GetFileName(url)} limit={maxBytes}");
            await using var source = await response.Content.ReadAsStreamAsync(token);
            byte[] buffer = new byte[81920];
            long total = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, token)) > 0)
            {
                total += read;
                if (total > maxBytes)
                    throw new InvalidDataException($"download too large name={Path.GetFileName(url)} limit={maxBytes}");
                await target.WriteAsync(buffer.AsMemory(0, read), token);
            }
        }

        /// <summary>도구를 인자 1개로 실행해 표준 출력을 돌려준다. 30초 안에 안 끝나면 프로세스를 끝내고 TimeoutException</summary>
        public static async Task<string> RunForOutputAsync(string exePath, string argument)
        {
            var psi = new ProcessStartInfo(exePath)
            {
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            };
            psi.ArgumentList.Add(argument);
            using var proc = Process.Start(psi)!;
            using var cts = new CancellationTokenSource(ProcessTimeout);
            try
            {
                string output = await proc.StandardOutput.ReadToEndAsync(cts.Token);
                await proc.WaitForExitAsync(cts.Token);
                return output;
            }
            catch (OperationCanceledException ex)
            {
                // 번역: 시간 초과 → 프로세스 정리 후 TimeoutException(원인 연결)
                try
                {
                    proc.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException kill)
                {
                    // 복구: 시간 초과와 동시에 이미 끝난 프로세스 — 죽일 것이 없다
                    Trace.WriteLine($"tool_process_kill_skipped name={Path.GetFileName(exePath)} reason={kill.Message}");
                }
                throw new TimeoutException($"{Path.GetFileName(exePath)} {argument} did not exit within {ProcessTimeout.TotalSeconds}s", ex);
            }
        }

        /// <summary>임시·백업 파일이나 폴더를 지운다. 실패해도 설치 결과는 그대로(다음 설치 때 덮음) — WARN 로그만</summary>
        public static void TryDelete(string path)
        {
            try
            {
                if (Directory.Exists(path))
                    Directory.Delete(path, recursive: true);
                else if (File.Exists(path))
                    File.Delete(path);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 복구: 남은 임시·백업 파일은 다음 설치가 덮거나 지운다
                Trace.TraceWarning($"tool_cleanup_failed name={Path.GetFileName(path)} error={ex}");
            }
        }

        private static HttpClient CreateClient(TimeSpan timeout)
        {
            var http = new HttpClient { Timeout = timeout };
            http.DefaultRequestHeaders.UserAgent.ParseAdd("ytDownloader/1.0");
            return http;
        }
    }
}
