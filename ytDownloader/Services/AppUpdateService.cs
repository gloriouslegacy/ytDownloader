using Newtonsoft.Json.Linq;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Reflection;
using ytDownloader.Models;

namespace ytDownloader.Services
{
    /// <summary>
    /// 업데이트 확인 결과 데이터
    /// </summary>
    public class UpdateCheckResult
    {
        public bool UpdateAvailable { get; set; }
        public string LatestVersion { get; set; } = string.Empty;
        public string DownloadUrl { get; set; } = string.Empty;
        public bool IsPrerelease { get; set; }
        public bool IsInstalledVersion { get; set; }
        public string AssetName { get; set; } = string.Empty;
        /// <summary>릴리스 페이지(GitHub html_url, F8 배너 [새 기능 보기])</summary>
        public string ReleasePageUrl { get; set; } = string.Empty;
    }

    /// <summary>
    /// 앱 자체 업데이트 서비스
    /// </summary>
    public class AppUpdateService
    {
        // GitHub API 확인 상한(design D6 외부 호출 표: 10초, 재시도 없음 — 다음 시작에 다시 확인)
        private static readonly TimeSpan CheckTimeout = TimeSpan.FromSeconds(10);

        /// <summary>
        /// 사용자 로그 항목(리소스 키 + 인자, design D8). 진단 내용은 Trace 로만 남긴다
        /// </summary>
        public event Action<LogEntry>? LogEntryWritten;

        private void Log(string key, params object?[] args) => LogEntryWritten?.Invoke(new LogEntry(key, args, null));

        /// <summary>
        /// 업데이트 확인(설치하지 않음, F7). 확인 실패면 null
        /// </summary>
        public async Task<UpdateCheckResult?> CheckForUpdateAsync()
        {
            try
            {
                using var httpClient = new HttpClient { Timeout = CheckTimeout };
                httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("ytDownloader/1.0");

                var response = await httpClient.GetAsync("https://api.github.com/repos/gloriouslegacy/ytDownloader/releases");
                if (!response.IsSuccessStatusCode)
                {
                    Trace.TraceWarning($"app_update_check_failed status={response.StatusCode}");
                    Log("AppUpdate_CheckFailed", response.StatusCode);
                    return null;
                }

                var json = await response.Content.ReadAsStringAsync();
                var releases = JArray.Parse(json);

                if (releases == null || releases.Count == 0)
                {
                    Log("AppUpdate_NoReleases");
                    return null;
                }

                var latest = releases[0];
                string latestTag = latest["tag_name"]?.ToString() ?? "";
                bool isPre = latest["prerelease"]?.ToObject<bool>() ?? false;

                // 현재 실행 중인 버전
                string currentVersionStr = Assembly
                    .GetExecutingAssembly()
                    .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                    .InformationalVersion ?? "0.0.0";

                // '+' 뒤 빌드 메타데이터 제거
                int plusIdx = currentVersionStr.IndexOf('+');
                if (plusIdx >= 0)
                    currentVersionStr = currentVersionStr.Substring(0, plusIdx);

                // GitHub 태그에서 'v' 제거
                string latestTagClean = latestTag.StartsWith("v", StringComparison.OrdinalIgnoreCase)
                    ? latestTag.Substring(1)
                    : latestTag;

                // 문자열을 Version 객체로 변환
                Version? currentV, latestV;
                if (!Version.TryParse(currentVersionStr, out currentV))
                    currentV = new Version(0, 0, 0);

                if (!Version.TryParse(latestTagClean, out latestV))
                    latestV = new Version(0, 0, 0);

                Trace.TraceInformation($"app_update_check current={currentV} latest={latestV}");

                if (currentV < latestV)
                {
                    string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                    string installDir = Path.GetDirectoryName(Process.GetCurrentProcess().MainModule!.FileName) ?? baseDir;
                    bool isInstalledVersion = installDir.Contains(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ytDownloader", "app"));

                    string targetAssetName = isInstalledVersion ? "ytDownloader-setup.exe" : "ytdownloader.zip";

                    var updateAsset = latest["assets"]?
                        .FirstOrDefault(a =>
                        {
                            string assetName = a["name"]?.ToString() ?? "";
                            return string.Equals(assetName, targetAssetName, StringComparison.OrdinalIgnoreCase);
                        });

                    if (updateAsset != null)
                    {
                        string assetUrl = updateAsset["browser_download_url"]?.ToString() ?? "";
                        string assetName = updateAsset["name"]?.ToString() ?? "";

                        Trace.TraceInformation($"app_update_asset installed={isInstalledVersion} asset={assetName} url={assetUrl}");

                        return new UpdateCheckResult
                        {
                            UpdateAvailable = true,
                            LatestVersion = latestTag,
                            DownloadUrl = assetUrl,
                            IsPrerelease = isPre,
                            IsInstalledVersion = isInstalledVersion,
                            AssetName = assetName,
                            ReleasePageUrl = latest["html_url"]?.ToString() ?? ""
                        };
                    }
                    else
                    {
                        var available = (latest["assets"] ?? new JArray()).Select(a => a["name"]?.ToString());
                        Trace.TraceWarning($"app_update_asset_missing target={targetAssetName} available={string.Join(",", available)}");
                        Log("AppUpdate_AssetNotFound", targetAssetName);
                        return null;
                    }
                }
                else
                {
                    Log("AppUpdate_UpToDate");
                    return new UpdateCheckResult { UpdateAvailable = false };
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"app_update_check_failed error={ex}");
                Log("AppUpdate_CheckFailed", ex.Message);
                return null;
            }
        }

        /// <summary>
        /// 업데이트 실행
        /// </summary>
        public async Task<bool> RunUpdateAsync(UpdateCheckResult updateInfo)
        {
            string downloadPath = updateInfo.IsInstalledVersion
                ? Path.Combine(Path.GetTempPath(), "ytDownloader-setup.exe")
                : Path.Combine(Path.GetTempPath(), "ytDownloader_update.zip");

            try
            {
                using var httpClient = new HttpClient();

                Log("AppUpdate_DownloadStarted");
                using (var response = await httpClient.GetAsync(updateInfo.DownloadUrl, HttpCompletionOption.ResponseHeadersRead))
                {
                    response.EnsureSuccessStatusCode();
                    await using var fs = new FileStream(downloadPath, FileMode.Create, FileAccess.Write, FileShare.None);
                    await response.Content.CopyToAsync(fs);
                }
                Trace.TraceInformation($"app_update_downloaded path={downloadPath}");
                Log("AppUpdate_DownloadCompleted");

                if (updateInfo.IsInstalledVersion)
                {
                    // 설치형: setup.exe 실행
                    return await RunSetupInstallerAsync(downloadPath);
                }
                else
                {
                    // 포터블: Updater.exe 사용
                    return await RunPortableUpdateAsync(downloadPath);
                }
            }
            catch (Exception ex)
            {
                Trace.TraceError($"app_update_download_failed error={ex}");
                Log("AppUpdate_DownloadFailed", ex.Message);
                return false;
            }
        }

        /// <summary>
        /// 설치형 업데이트 (setup.exe 실행)
        /// </summary>
        private async Task<bool> RunSetupInstallerAsync(string setupPath)
        {
            try
            {
                Log("AppUpdate_InstallerStarting");

                var psi = new ProcessStartInfo
                {
                    FileName = setupPath,
                    UseShellExecute = true,
                    Arguments = "/VERYSILENT /CLOSEAPPLICATIONS"
                };

                Process.Start(psi);
                Log("AppUpdate_InstallerStarted");

                await Task.Delay(1000);
                return true;
            }
            catch (Exception ex)
            {
                Trace.TraceError($"app_update_installer_failed error={ex}");
                Log("AppUpdate_InstallerFailed", ex.Message);
                return false;
            }
        }

        /// <summary>
        /// 포터블 업데이트 (Updater.exe 사용)
        /// </summary>
        private async Task<bool> RunPortableUpdateAsync(string zipPath)
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string updaterPath = Path.Combine(baseDir, "updater", "Updater.exe");

            if (!File.Exists(updaterPath))
                updaterPath = Path.Combine(baseDir, "Updater.exe");

            string targetExe = Process.GetCurrentProcess().MainModule!.FileName;
            targetExe = Path.GetFullPath(targetExe).Trim('"');
            string installDir = Path.GetDirectoryName(targetExe) ?? baseDir;
            installDir = Path.GetFullPath(installDir).TrimEnd('\\', '/').Trim('"');

            Trace.TraceInformation($"app_update_updater_prepare base_dir='{baseDir}' updater='{updaterPath}' install_dir='{installDir}' target='{targetExe}'");

            if (!File.Exists(updaterPath))
            {
                Trace.TraceError($"app_update_updater_missing tried1='{Path.Combine(baseDir, "updater", "Updater.exe")}' tried2='{Path.Combine(baseDir, "Updater.exe")}'");
                Log("AppUpdate_UpdaterNotFound");
                return false;
            }

            try
            {
                string workingDir = Path.GetDirectoryName(updaterPath) ?? baseDir;
                string arguments = $"\"{zipPath}\" \"{installDir}\" \"{targetExe}\"";

                var psi = new ProcessStartInfo
                {
                    FileName = updaterPath,
                    Arguments = arguments,
                    UseShellExecute = true,
                    Verb = "runas",
                    WindowStyle = ProcessWindowStyle.Normal,
                    WorkingDirectory = workingDir
                };

                Trace.TraceInformation($"app_update_updater_start file='{psi.FileName}' args={psi.Arguments}");
                var process = Process.Start(psi);
                if (process == null)
                {
                    Trace.TraceError("app_update_updater_start_failed reason=process_null");
                    Log("AppUpdate_UpdaterStartFailed");
                    return false;
                }

                Log("AppUpdate_UpdaterStarted");
                await Task.Delay(1000);
                return true;
            }
            catch (Exception ex)
            {
                Trace.TraceError($"app_update_updater_failed error={ex}");
                Log("AppUpdate_UpdaterFailed", ex.Message);
                return false;
            }
        }
    }
}
