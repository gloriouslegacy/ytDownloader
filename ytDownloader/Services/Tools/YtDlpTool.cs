using Newtonsoft.Json;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Net.Http;

namespace ytDownloader.Services.Tools
{
    /// <summary>
    /// yt-dlp 버전 확인(현재 = `yt-dlp --version`, 최신 = GitHub releases/latest 태그)과 설치·업데이트(design D6).
    /// 확인은 설치하지 않는다. 스레드 무관(UI 스레드 아님 가능)
    /// </summary>
    public class YtDlpTool
    {
        private const string LatestApiUrl = "https://api.github.com/repos/yt-dlp/yt-dlp/releases/latest";
        private const string DownloadUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/yt-dlp.exe";
        private const string SumsUrl = "https://github.com/yt-dlp/yt-dlp/releases/latest/download/SHA2-256SUMS";
        private const long MaxBytes = 100L << 20;

        private readonly string _ytdlpPath;

        public YtDlpTool(ToolPaths paths)
        {
            _ytdlpPath = paths.YtDlpPath;
        }

        /// <summary>설치된 버전(예: 2025.01.15). 파일이 없으면 NotInstalled, 실행·해석 실패면 CheckFailed</summary>
        public async Task<ToolVersionResult> GetCurrentVersionAsync()
        {
            if (!File.Exists(_ytdlpPath))
                return ToolVersionResult.NotInstalled;
            var clock = Stopwatch.StartNew();
            try
            {
                string version = (await ToolIo.RunForOutputAsync(_ytdlpPath, "--version")).Split('\n')[0].Trim();
                if (version.Length == 0)
                {
                    Trace.TraceWarning($"tool_version tool=yt-dlp status=unparsed ms={clock.ElapsedMilliseconds}");
                    return ToolVersionResult.CheckFailed;
                }
                Trace.TraceInformation($"tool_version tool=yt-dlp status=ok version={version} ms={clock.ElapsedMilliseconds}");
                return new ToolVersionResult(version, false);
            }
            catch (Exception ex) when (ex is Win32Exception or IOException or TimeoutException)
            {
                // I/O 경계(번역): 실행 실패 → "확인 실패"
                Trace.TraceWarning($"tool_version tool=yt-dlp status=failed ms={clock.ElapsedMilliseconds} error={ex}");
                return ToolVersionResult.CheckFailed;
            }
        }

        /// <summary>최신 릴리스 태그(예: 2025.02.01). 네트워크·응답 해석 실패면 CheckFailed(F7 "확인 실패", 재시도 없음)</summary>
        public async Task<ToolVersionResult> GetLatestVersionAsync()
        {
            var clock = Stopwatch.StartNew();
            try
            {
                string? tag = ((string?)(await ToolIo.GetLatestReleaseAsync(LatestApiUrl))["tag_name"])?.Trim();
                if (string.IsNullOrEmpty(tag))
                {
                    Trace.TraceWarning($"update_check target=yt-dlp status=unparsed ms={clock.ElapsedMilliseconds}");
                    return ToolVersionResult.CheckFailed;
                }
                Trace.TraceInformation($"update_check target=yt-dlp status=ok latest={tag} ms={clock.ElapsedMilliseconds}");
                return new ToolVersionResult(tag, false);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                // I/O 경계(번역): 네트워크·타임아웃·응답 형식 → "확인 실패", 마지막 확인 시각은 호출자가 갱신하지 않는다
                Trace.TraceWarning($"update_check target=yt-dlp status=failed ms={clock.ElapsedMilliseconds} error={ex}");
                return ToolVersionResult.CheckFailed;
            }
        }

        /// <summary>
        /// 날짜형 버전 비교(2025.01.15 &lt; 2025.02.01, nightly 2025.01.15.232345 &gt; 2025.01.15). 어느 한쪽이라도 해석 못 하면 false(업데이트 있음으로 보지 않음)
        /// </summary>
        public static bool IsNewer(string current, string latest) =>
            Version.TryParse(current, out Version? cur) && Version.TryParse(latest, out Version? last) && last > cur;

        /// <summary>
        /// 최신 yt-dlp.exe 를 tools\ 의 임시 파일에 받아 SHA2-256SUMS 와 맞춘 뒤 교체한다. 실패(네트워크·타임아웃·크기 상한·체크섬 없음·불일치·
        /// 교체 — 실행 중인 파일이면 교체 거부)면 false, 기존 파일 유지(F7)
        /// </summary>
        public async Task<bool> InstallOrUpdateAsync()
        {
            var clock = Stopwatch.StartNew();
            string temp = _ytdlpPath + ".download";
            string stage = "download";
            try
            {
                await ToolIo.DownloadToFileAsync(DownloadUrl, temp, MaxBytes);
                stage = "verify";
                await ToolIo.VerifyChecksumAsync(temp, SumsUrl, "yt-dlp.exe");
                stage = "replace";
                File.Move(temp, _ytdlpPath, overwrite: true);
                Trace.TraceInformation($"tool_install tool=yt-dlp result=ok ms={clock.ElapsedMilliseconds}");
                return true;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or InvalidDataException)
            {
                // I/O 경계(번역): 기존 파일은 손대지 않았거나(받기·검증 실패) 교체가 거부됨 → false, 사용자가 다시 누른다(재시도 없음)
                Trace.TraceError($"tool_install tool=yt-dlp result=failed stage={stage} ms={clock.ElapsedMilliseconds} error={ex}");
                return false;
            }
            finally
            {
                ToolIo.TryDelete(temp);
            }
        }
    }
}
