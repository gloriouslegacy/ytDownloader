using System.Diagnostics;
using System.IO;
using ytDownloader.Models;
using ytDownloader.Services.Tools;

namespace ytDownloader.Services
{
    /// <summary>
    /// 도구 하나의 확인 결과(F7 도구 탭). 데이터만(문구 없음).
    /// Current: 현재 버전(NotInstalled·CheckFailed 포함). LatestVersion: 마지막으로 알려진 최신(이번 확인 또는 state.json 캐시), 모르면 null.
    /// CheckFailed: 이번 실행의 최신 버전 확인 실패(메모리만). InstallFailed: 이번 실행의 첫 실행 설치 실패. LastCheckUtc: 마지막으로 성공한 확인 시각
    /// </summary>
    public sealed record ToolStatus(ToolVersionResult Current, string? LatestVersion, bool UpdateAvailable, bool CheckFailed, bool InstallFailed, DateTime? LastCheckUtc);

    /// <summary>
    /// 시작 업데이트 흐름(F7, design D6): 첫 실행 도구 설치 → 도구 새 버전 확인(24시간마다) → 앱 새 버전 확인(매 시작). 자동 업데이트는 하지 않는다.
    /// 결과는 속성(YtDlp·Ffmpeg·AppUpdate)과 이벤트로 낸다. UI 스레드에서 부른다(QueueRunner.Hold/Release·이벤트가 UI 스레드)
    /// </summary>
    public sealed class UpdateChecker
    {
        /// <summary>F7: 마지막 확인 뒤 이만큼 이상 지나면(정확히 같아도) 도구 최신 버전을 다시 확인한다</summary>
        public static readonly TimeSpan ToolCheckInterval = TimeSpan.FromHours(24);

        private readonly ToolPaths _paths = new();
        private readonly YtDlpTool _ytDlp;
        private readonly FfmpegTool _ffmpeg;
        private readonly AppUpdateService _app;
        private readonly AppStateStore _state;
        private readonly QueueRunner _queue;
        private readonly Func<DateTime> _utcNow;
        private bool _ytDlpInstallFailed, _ffmpegInstallFailed, _toolsChecking;

        public ToolStatus? YtDlp { get; private set; }
        public ToolStatus? Ffmpeg { get; private set; }

        /// <summary>앱 새 버전(버전·ReleasePageUrl, [업데이트]는 AppUpdateService.RunUpdateAsync 에 그대로 넘긴다). 없거나 확인 실패면 null</summary>
        public UpdateCheckResult? AppUpdate { get; private set; }

        /// <summary>YtDlp·Ffmpeg 가 새로 채워짐</summary>
        public event Action? ToolsChecked;

        /// <summary>앱 새 버전이 있음(F8 배너)</summary>
        public event Action<UpdateCheckResult>? AppUpdateFound;

        public UpdateChecker(AppUpdateService app, AppStateStore state, QueueRunner queue, Func<DateTime> utcNow)
        {
            _ytDlp = new YtDlpTool(_paths);
            _ffmpeg = new FfmpegTool(_paths);
            _app = app;
            _state = state;
            _queue = queue;
            _utcNow = utcNow;
        }

        /// <summary>F7: 마지막 확인이 없거나, ToolCheckInterval 이상 지났거나, 시계가 되돌아가 미래 시각이면 확인한다</summary>
        public static bool IsToolCheckDue(DateTime? lastUtc, DateTime nowUtc) =>
            lastUtc is not DateTime last || nowUtc - last >= ToolCheckInterval || last > nowUtc;

        /// <summary>일반 실행 시작 시 1회(예약 실행은 부르지 않는다, F7)</summary>
        public async Task RunAsync()
        {
            var clock = Stopwatch.StartNew();
            Trace.TraceInformation("update_run start");
            await EnsureToolsInstalledAsync();
            await CheckToolsAsync();
            await CheckAppAsync();
            Trace.TraceInformation($"update_run end ms={clock.ElapsedMilliseconds}");
        }

        /// <summary>
        /// 첫 실행 도구 설치(F7, design D6-1): 설치 완료 기록(ToolsInstalledUtc)이 없을 때만. 도구가 다 있으면(기존 사용자) 기록만 남기고,
        /// 없는 도구만 큐를 보류한 채 설치 → 모두 성공해야 기록. 실패하면 기록하지 않아 다음 시작에 다시 시도한다(원인은 각 도구가 Trace 로 남김).
        /// 예약 실행도 이 단계만 부른다(F7)
        /// </summary>
        public async Task EnsureToolsInstalledAsync()
        {
            if (_state.Load().ToolsInstalledUtc != null)
                return;
            bool needYtDlp = !File.Exists(_paths.YtDlpPath), needFfmpeg = !File.Exists(_paths.FfmpegPath);
            if (needYtDlp || needFfmpeg)
            {
                var clock = Stopwatch.StartNew();
                _queue.Hold();
                try
                {
                    // 설치(ffmpeg 압축 풀기)는 동기 구간이 길어 스레드 풀에서 돌리고, await 뒤 UI 스레드로 돌아와 Release 한다
                    _ytDlpInstallFailed = needYtDlp && !await Task.Run(() => _ytDlp.InstallOrUpdateAsync());
                    _ffmpegInstallFailed = needFfmpeg && !await Task.Run(() => _ffmpeg.InstallOrUpdateAsync());
                }
                finally
                {
                    _queue.Release();
                }
                Trace.TraceInformation($"first_run_install ytdlp={Result(needYtDlp, _ytDlpInstallFailed)} ffmpeg={Result(needFfmpeg, _ffmpegInstallFailed)} ms={clock.ElapsedMilliseconds}");
                if (_ytDlpInstallFailed || _ffmpegInstallFailed)
                    return;
            }
            DateTime now = _utcNow();
            _state.Update(s => s.ToolsInstalledUtc ??= now);
            Trace.TraceInformation($"first_run_recorded installed={needYtDlp || needFfmpeg}");
        }

        /// <summary>
        /// 도구 새 버전(F7, design D6-3): 현재 버전은 매번 로컬 실행으로, 최신 버전은 IsToolCheckDue 일 때만 네트워크로(아니면 state.json 캐시).
        /// 둘 다 성공해야 마지막 확인 시각을 갱신한다(하나라도 실패면 다음 시작에 다시 확인). 성공한 도구의 최신 버전은 캐시에 남긴다. 설치는 하지 않는다.
        /// force 면 24시간과 무관하게 네트워크로 확인한다. 확인이 진행 중이면 겹쳐 부른 것은 무시한다(진행 중인 확인이 ToolsChecked 를 낸다)
        /// </summary>
        private async Task CheckToolsAsync(bool force = false)
        {
            if (_toolsChecking)
            {
                Trace.TraceInformation($"tool_check skipped reason=in_progress force={force}");
                return;
            }
            _toolsChecking = true;
            try
            {
                await CheckToolsCoreAsync(force);
            }
            finally
            {
                _toolsChecking = false;
            }
        }

        /// <summary>도구 탭 [지금 확인](F7): 24시간을 무시하고 도구 최신 버전을 확인한다. 끝나면 ToolsChecked</summary>
        public Task CheckToolsNowAsync() => CheckToolsAsync(force: true);

        private async Task CheckToolsCoreAsync(bool force)
        {
            var clock = Stopwatch.StartNew();
            AppState state = _state.Load();
            DateTime now = _utcNow();
            bool due = force || IsToolCheckDue(state.LastToolCheckUtc, now);
            ToolVersionResult yNow = await _ytDlp.GetCurrentVersionAsync(), fNow = await _ffmpeg.GetCurrentVersionAsync();
            string? yLatest = state.LastKnownYtDlp, fLatest = state.LastKnownFfmpeg;
            DateTime? last = state.LastToolCheckUtc;
            bool yFailed = false, fFailed = false;
            if (due)
            {
                ToolVersionResult y = await _ytDlp.GetLatestVersionAsync(), f = await _ffmpeg.GetLatestVersionAsync();
                (yFailed, fFailed) = (y.Failed, f.Failed);
                yLatest = y.Failed ? yLatest : y.Version;
                fLatest = f.Failed ? fLatest : f.Version;
                if (!yFailed && !fFailed)
                    last = now;
                _state.Update(s =>
                {
                    (s.LastKnownYtDlp, s.LastKnownFfmpeg) = (yLatest, fLatest);
                    if (!yFailed && !fFailed)
                        s.LastToolCheckUtc = now;
                });
            }
            YtDlp = new ToolStatus(yNow, yLatest, IsUpdate(yNow, yLatest, YtDlpTool.IsNewer), yFailed, _ytDlpInstallFailed, last);
            Ffmpeg = new ToolStatus(fNow, fLatest, IsUpdate(fNow, fLatest, FfmpegTool.IsNewer), fFailed, _ffmpegInstallFailed, last);
            Trace.TraceInformation($"tool_check due={due} force={force} ytdlp_failed={yFailed} ffmpeg_failed={fFailed} ms={clock.ElapsedMilliseconds}");
            ToolsChecked?.Invoke();
        }

        /// <summary>앱 새 버전(F7, design D6-4): 매 시작 확인, 설치하지 않는다. 확인 실패(null)는 배너 없음(원인은 AppUpdateService 가 로그)</summary>
        private async Task CheckAppAsync()
        {
            var clock = Stopwatch.StartNew();
            UpdateCheckResult? result = await _app.CheckForUpdateAsync();
            string status = result == null ? "failed" : result.UpdateAvailable ? "available" : "latest";
            Trace.TraceInformation($"update_check target=app status={status} ms={clock.ElapsedMilliseconds}");
            if (result is not { UpdateAvailable: true })
                return;
            AppUpdate = result;
            AppUpdateFound?.Invoke(result);
        }

        private static bool IsUpdate(ToolVersionResult current, string? latest, Func<string, string, bool> isNewer) =>
            current.Version != null && latest != null && isNewer(current.Version, latest);

        private static string Result(bool needed, bool failed) => !needed ? "present" : failed ? "failed" : "ok";
    }
}
