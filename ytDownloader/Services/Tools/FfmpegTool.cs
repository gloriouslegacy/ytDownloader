using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text.RegularExpressions;

namespace ytDownloader.Services.Tools
{
    /// <summary>
    /// ffmpeg(BtbN master 빌드, shared) 버전 확인과 설치·업데이트(체크섬 확인 뒤 zip 의 bin 실행 파일·DLL 을 tools\ 로, design D6).
    /// 현재 = `ffmpeg -version` 첫 줄, 최신 = GitHub releases/latest 의 빌드 날짜. 확인은 설치하지 않는다. 스레드 무관
    /// </summary>
    public class FfmpegTool
    {
        private const string LatestApiUrl = "https://api.github.com/repos/BtbN/FFmpeg-Builds/releases/latest";
        private const string ReleaseUrl = "https://github.com/BtbN/FFmpeg-Builds/releases/download/latest/";
        private const string ZipName = "ffmpeg-master-latest-win64-gpl-shared.zip";
        // 메인이 2026-11-30 실제 릴리스로 확인: `<sha256>  ffmpeg-master-latest-win64-gpl-shared.zip`
        private const string SumsName = "checksums.sha256";
        private const long MaxBytes = 300L << 20;

        private readonly string _toolsPath;
        private readonly string _ffmpegPath;

        public FfmpegTool(ToolPaths paths)
        {
            _toolsPath = paths.ToolsPath;
            _ffmpegPath = paths.FfmpegPath;
        }

        /// <summary>설치된 버전 문자열(예: N-118385-g0225fe857d-20250127). 파일이 없으면 NotInstalled, 실행·해석 실패면 CheckFailed</summary>
        public async Task<ToolVersionResult> GetCurrentVersionAsync()
        {
            if (!File.Exists(_ffmpegPath))
                return ToolVersionResult.NotInstalled;
            var clock = Stopwatch.StartNew();
            try
            {
                string? version = ParseCurrentVersion(await ToolIo.RunForOutputAsync(_ffmpegPath, "-version"));
                if (version == null)
                {
                    Trace.TraceWarning($"tool_version tool=ffmpeg status=unparsed ms={clock.ElapsedMilliseconds}");
                    return ToolVersionResult.CheckFailed;
                }
                Trace.TraceInformation($"tool_version tool=ffmpeg status=ok version={version} ms={clock.ElapsedMilliseconds}");
                return new ToolVersionResult(version, false);
            }
            catch (Exception ex) when (ex is Win32Exception or IOException or TimeoutException)
            {
                // I/O 경계(번역): 실행 실패(공유 DLL 누락 등) → "확인 실패"
                Trace.TraceWarning($"tool_version tool=ffmpeg status=failed ms={clock.ElapsedMilliseconds} error={ex}");
                return ToolVersionResult.CheckFailed;
            }
        }

        /// <summary>최신 빌드 날짜(yyyy-MM-dd, 태그 → 릴리스 이름 순으로 찾음). 네트워크·응답 해석 실패면 CheckFailed(재시도 없음)</summary>
        public async Task<ToolVersionResult> GetLatestVersionAsync()
        {
            var clock = Stopwatch.StartNew();
            try
            {
                JObject release = await ToolIo.GetLatestReleaseAsync(LatestApiUrl);
                string? date = ParseLatestDate((string?)release["tag_name"], (string?)release["name"]);
                if (date == null)
                {
                    Trace.TraceWarning($"update_check target=ffmpeg status=unparsed ms={clock.ElapsedMilliseconds}");
                    return ToolVersionResult.CheckFailed;
                }
                Trace.TraceInformation($"update_check target=ffmpeg status=ok latest={date} ms={clock.ElapsedMilliseconds}");
                return new ToolVersionResult(date, false);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
            {
                // I/O 경계(번역): 네트워크·타임아웃·응답 형식 → "확인 실패"
                Trace.TraceWarning($"update_check target=ffmpeg status=failed ms={clock.ElapsedMilliseconds} error={ex}");
                return ToolVersionResult.CheckFailed;
            }
        }

        /// <summary>
        /// 설치된 빌드의 날짜 꼬리(-yyyyMMdd, BtbN 빌드) &lt; 최신 빌드 날짜면 true. 날짜를 못 찾으면 false(기존 코드는 항상 true 라 매 시작 재설치)
        /// </summary>
        public static bool IsNewer(string current, string latest)
        {
            Match cur = Regex.Match(current, @"-(\d{8})$");
            Match last = Regex.Match(latest, @"^(\d{4})-(\d{2})-(\d{2})$");
            return cur.Success && last.Success
                && string.CompareOrdinal(last.Groups[1].Value + last.Groups[2].Value + last.Groups[3].Value, cur.Groups[1].Value) > 0;
        }

        /// <summary>`ffmpeg -version` 출력 첫 줄 "ffmpeg version &lt;버전&gt; Copyright…" 의 버전, 없으면 null</summary>
        private static string? ParseCurrentVersion(string output)
        {
            Match m = Regex.Match(output, @"ffmpeg version ([\w\-\.]+)");
            return m.Success ? m.Groups[1].Value : null;
        }

        /// <summary>태그(autobuild-2025-01-27-12-58) 또는 이름(Latest Auto-Build (2025-01-27 12:58))의 첫 yyyy-MM-dd, 없으면 null</summary>
        private static string? ParseLatestDate(string? tag, string? name)
        {
            foreach (string? text in new[] { tag, name })
            {
                Match m = Regex.Match(text ?? "", @"\d{4}-\d{2}-\d{2}");
                if (m.Success)
                    return m.Value;
            }
            return null;
        }

        /// <summary>
        /// 최신 zip 을 임시 폴더에 받아 체크섬을 맞추고 풀어, bin 의 실행 파일·DLL 로 tools\ 를 교체한다. 실패(네트워크·타임아웃·크기 상한·
        /// 체크섬 없음·불일치·zip 손상·교체)면 false, 이미 바꾼 파일은 되돌려 기존 파일 유지(F7)
        /// </summary>
        public async Task<bool> InstallOrUpdateAsync()
        {
            var clock = Stopwatch.StartNew();
            string work = Path.Combine(Path.GetTempPath(), "ytd_ffmpeg_" + Guid.NewGuid().ToString("N"));
            string stage = "download";
            try
            {
                Directory.CreateDirectory(work);
                string zip = Path.Combine(work, "ffmpeg.zip");
                await ToolIo.DownloadToFileAsync(ReleaseUrl + ZipName, zip, MaxBytes);
                stage = "verify";
                await ToolIo.VerifyChecksumAsync(zip, ReleaseUrl + SumsName, ZipName);
                stage = "extract";
                string extract = Path.Combine(work, "x");
                ZipFile.ExtractToDirectory(zip, extract);
                string bin = Directory.GetDirectories(extract, "bin", SearchOption.AllDirectories).FirstOrDefault()
                    ?? throw new InvalidDataException("bin folder not found in ffmpeg zip");
                stage = "replace";
                ReplaceFiles(Directory.GetFiles(bin).Where(IsToolFile).ToArray());
                Trace.TraceInformation($"tool_install tool=ffmpeg result=ok ms={clock.ElapsedMilliseconds}");
                return true;
            }
            catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or IOException or UnauthorizedAccessException or InvalidDataException)
            {
                // I/O 경계(번역): 기존 파일 유지(교체 단계면 ReplaceFiles 가 되돌림) → false, 사용자가 다시 누른다(재시도 없음)
                Trace.TraceError($"tool_install tool=ffmpeg result=failed stage={stage} ms={clock.ElapsedMilliseconds} error={ex}");
                return false;
            }
            finally
            {
                ToolIo.TryDelete(work);
            }
        }

        /// <summary>tools\ 로 복사할 bin 파일: *.exe·*.dll 만, yt-dlp.exe 는 덮지 않는다</summary>
        private static bool IsToolFile(string path)
        {
            string ext = Path.GetExtension(path);
            return (ext.Equals(".exe", StringComparison.OrdinalIgnoreCase) || ext.Equals(".dll", StringComparison.OrdinalIgnoreCase))
                && !Path.GetFileName(path).Equals("yt-dlp.exe", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// 파일마다 기존 것을 .bak 으로 옮기고 새 것을 복사한다. 도중에 실패하면 이미 바꾼 파일을 되돌리고 예외를 그대로 올린다.
        /// 성공하면 .bak 을 지운다(실행 중이라 못 지우면 남김 — 다음 교체가 덮는다)
        /// </summary>
        private void ReplaceFiles(string[] sources)
        {
            var done = new List<(string Dest, bool HadOld)>();
            bool replaced = false;
            try
            {
                foreach (string source in sources)
                {
                    string dest = Path.Combine(_toolsPath, Path.GetFileName(source));
                    bool hadOld = File.Exists(dest);
                    if (hadOld)
                        File.Move(dest, dest + ".bak", overwrite: true);
                    done.Add((dest, hadOld));
                    File.Copy(source, dest);
                }
                replaced = true;
            }
            finally
            {
                if (!replaced)
                    Rollback(done);
            }
            foreach ((string dest, bool hadOld) in done)
            {
                if (hadOld)
                    ToolIo.TryDelete(dest + ".bak");
            }
        }

        /// <summary>바꾼 파일을 거꾸로 되돌린다. 하나가 실패해도 나머지는 계속하고, 실패가 있으면 루프 뒤 한 번만 ERROR(그 파일의 기존 내용은 .bak 에 남음)</summary>
        private static void Rollback(List<(string Dest, bool HadOld)> done)
        {
            var failed = new List<Exception>();
            for (int i = done.Count - 1; i >= 0; i--)
            {
                (string dest, bool hadOld) = done[i];
                try
                {
                    if (File.Exists(dest))
                        File.Delete(dest);
                    if (hadOld)
                        File.Move(dest + ".bak", dest);
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    // 복구 계속: 이 파일의 기존 내용은 .bak 에 남는다. 로그는 루프 뒤 한 번
                    failed.Add(ex);
                }
            }
            if (failed.Count > 0)
                Trace.TraceError($"tool_install_rollback tool=ffmpeg failed={failed.Count} error={failed[0]}");
        }
    }
}
