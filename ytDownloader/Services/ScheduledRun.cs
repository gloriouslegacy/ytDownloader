using System.Diagnostics;
using System.IO;
using System.Text;
using System.Windows;
using ytDownloader.Models;

namespace ytDownloader.Services
{
    /// <summary>
    /// 예약 모드 흐름 (design D7, F9): 작업 스케줄러가 `--scheduled &lt;taskName&gt;` 으로 띄운 프로세스에서 창 없이 돈다.
    /// 예약 설정 → DownloadOptions → 이 프로세스의 큐(F2) → 기록(F5, AppServices 연결) → 알림 → 예약 로그 저장 → 종료.
    /// 업데이트 확인(첫 실행 도구 설치 제외)·종료 확인·MessageBox 는 하지 않는다(F7·F8). UI 스레드에서 부른다(AppServices 가 UI 스레드 전용)
    /// </summary>
    internal static class ScheduledRun
    {
        private const string Source = "scheduled";

        /// <summary>예약 1건을 받고 앱을 끝낸다. 로그는 화면 대신 메모리 버퍼에 모아 끝에 예약 로그 파일로 저장한다</summary>
        public static async Task RunAsync(string? taskName)
        {
            var started = Stopwatch.StartNew();
            var buffer = new StringBuilder();
            var log = new AppLog(line => buffer.AppendLine(line));
            string? scheduledFolder = null, defaultFolder = null;
            string traceTask = TraceName(taskName);
            Trace.TraceInformation($"scheduled_start task={traceTask}");
            try
            {
                // 상태 표시줄이 없다 — 기록 저장 실패는 AppServices 가 같은 문구를 로그에도 쓴다
                var services = new AppServices(line => buffer.AppendLine(line), _ => { });
                AppSettings app = services.Settings.LoadSettings();
                defaultFolder = app.SavePath;
                SchedulerSettings? s = string.IsNullOrWhiteSpace(taskName) ? null : services.Settings.LoadSchedulerSettings(taskName);
                if (s == null)
                {
                    Trace.TraceError($"scheduled_settings_missing task={traceTask}");
                    log.Write(Entry("Scheduled_SettingsNotFound", taskName));
                    return;
                }
                scheduledFolder = s.SavePath;
                log.Write(Entry("Scheduled_Started", s.TaskName));

                var drained = new TaskCompletionSource<(int Completed, int Failed)>();
                services.Queue.QueueDrained += (completed, failed) => drained.TrySetResult((completed, failed));
                services.Queue.VideoCompleted += (_, done) => log.Write(LogEntry.Raw(done.FilePath));
                services.Queue.ItemFinished += (item, result) =>
                {
                    log.Write(LogEntry.Raw(SafeUrl(item.Url)));
                    log.Write(ResultEntry(result));
                };

                // 예약 URL 이 있으면 그것만, 비었으면 기존처럼 예약 채널 목록 각각. 빈·잘못된 URL(UrlInput.IsHttpUrl 거부)은 Enqueue 가 넣지 않는다
                IEnumerable<string> urls = string.IsNullOrWhiteSpace(s.ChannelUrl)
                    ? app.ScheduledChannels.Select(c => c.Url ?? string.Empty)
                    : [s.ChannelUrl];
                // 첫 실행 도구 설치만(F7·F9, design D7): 설치 완료 기록이 있으면 바로 돌아오고, 실패해도 큐는 그대로 돌아 도구 없음 사유가 예약 로그에 남는다
                await services.Updates.EnsureToolsInstalledAsync();
                EnqueueResult r = services.Queue.Enqueue(urls, DownloadOptions.FromSchedulerSettings(s, string.Empty, isChannelMode: true), Source);
                if (r.Added == 0)
                {
                    Trace.TraceError($"scheduled_no_valid_url task={traceTask} invalid={r.Invalid}");
                    log.Write(Entry("Scheduled_NoValidUrl"));
                    return;
                }
                if (r.Invalid > 0)
                    log.Write(Entry("Scheduled_InvalidUrlSkipped", r.Invalid));

                var (completedCount, failedCount) = await drained.Task;
                Trace.TraceInformation($"scheduled_drained task={traceTask} completed={completedCount} failed={failedCount}");
                log.Write(Entry("Scheduled_Finished", completedCount, failedCount));
                if (s.EnableNotification)
                {
                    // 알림 경계(복구): 트레이 아이콘 생성·표시 실패는 알림만 건너뛴다(다운로드 결과·예약 로그·종료는 그대로)
                    try
                    {
                        using var notifier = new Notifier();
                        notifier.ShowScheduledFinished(s.TaskName, completedCount, failedCount);
                        await Task.Delay(Notifier.DisplayTime);
                    }
                    catch (Exception ex) when (ex is ArgumentException or System.ComponentModel.Win32Exception or FileNotFoundException or System.Runtime.InteropServices.ExternalException)
                    {
                        Trace.TraceWarning($"scheduled_notify_skipped task={traceTask} error={ex}");
                    }
                }
            }
            catch (Exception ex)
            {
                // 작업 단위(예약 1건) 경계(종단): 스택은 Trace 에만, 예약 로그엔 안내 문구와 예외 종류·메시지
                Trace.TraceError($"scheduled_failed task={traceTask} error={ex}");
                log.Write(Entry("Scheduled_RunFailed", ex.GetType().Name, ex.Message));
            }
            finally
            {
                await SaveLogAsync(LogFolder(scheduledFolder, defaultFolder), buffer.ToString());
                Trace.TraceInformation($"scheduled_end task={traceTask} elapsed_ms={started.ElapsedMilliseconds}");
                Application.Current.Shutdown();
            }
        }

        /// <summary>
        /// 예약 로그 폴더: 예약 저장 폴더 → 기본 저장 폴더 중 로컬 드라이브 절대 경로인 첫 것, 없으면 %APPDATA%\ytDownloader\logs.
        /// 상대 경로(작업 디렉터리 기준)와 구분자로 시작하는 UNC·장치 경로(원격 공유로 로그 유출)는 건너뛴다. 다운로드 저장 폴더 검사는 FolderProbe 몫
        /// </summary>
        private static string LogFolder(params string?[] candidates) =>
            candidates.FirstOrDefault(p => !string.IsNullOrWhiteSpace(p) && Path.IsPathFullyQualified(p) && p[0] is not ('\\' or '/'))
            ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ytDownloader", "logs");

        /// <summary>예약 로그용 URL: userinfo·쿼리·조각을 뺀 scheme://host/path(토큰·계정 유출 방지). 큐 항목 URL 은 Enqueue(UrlInput.IsHttpUrl)가 절대 URL 로 보장</summary>
        private static string SafeUrl(string url) =>
            new Uri(url).GetComponents(UriComponents.SchemeAndServer | UriComponents.Path, UriFormat.UriEscaped);

        /// <summary>Trace 용 작업 이름: 명령줄 인자라 제어 문자(개행 → 가짜 로그 줄)를 '_' 로 바꾸고 100자로 자른다</summary>
        private static string TraceName(string? name) =>
            string.Concat((name ?? string.Empty).Take(100).Select(c => char.IsControl(c) ? '_' : c));

        /// <summary>
        /// 예약 로그 저장: LogFolder 가 고른 폴더(없으면 만든다)의 ytDownloader_scheduled_log_yyyyMMdd_HHmmss.txt.
        /// I/O 경계: 실패는 Trace 에만 남긴다(보여 줄 화면이 없다)
        /// </summary>
        private static async Task SaveLogAsync(string folder, string text)
        {
            string path = Path.Combine(folder, $"ytDownloader_scheduled_log_{DateTime.Now:yyyyMMdd_HHmmss}.txt");
            try
            {
                Directory.CreateDirectory(folder);
                await File.WriteAllTextAsync(path, text);
                Trace.TraceInformation($"scheduled_log_saved path={path}");
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Trace.TraceError($"scheduled_log_save_failed path={path} error={ex}");
            }
        }

        /// <summary>
        /// 실행 결과 → 로그 문구 키 대응표(F2·F3). 사전 검사 거부는 사유별 키(InvalidUrl·UnknownFormat).
        /// 실행 파일 시작 실패·큐 실행 결함은 ProcessError 이고 종료 코드·오류 줄이 없다 → "시작하지 못했습니다"
        /// </summary>
        private static LogEntry ResultEntry(DownloadResult result) => result switch
        {
            { Outcome: DownloadOutcome.Completed, FailedVideoCount: > 0 } => Entry("Message_DownloadCompletedWithFailures", result.FailedVideoCount),
            { Outcome: DownloadOutcome.Completed, DoneCount: 0 } => Entry("Message_DownloadNoNewVideos"),
            { Outcome: DownloadOutcome.Completed } => Entry("Message_DownloadDone"),
            { Outcome: DownloadOutcome.Cancelled } => Entry("Message_DownloadCancelled"),
            { Reason: DownloadFailureReason.YtDlpMissing } => Entry("Message_YtDlpMissing"),
            { Reason: DownloadFailureReason.FfmpegMissing } => Entry("Message_FfmpegRequired"),
            { Reason: DownloadFailureReason.FolderNotWritable } => Entry("Message_FolderNotWritable"),
            { Reason: DownloadFailureReason.StopFailed } => Entry("Message_DownloadStopFailed"),
            { Reason: DownloadFailureReason.InvalidUrl } => Entry("Message_DownloadUrlRejected"),
            { Reason: DownloadFailureReason.UnknownFormat } => Entry("Message_UnknownFormat"),
            { LastErrorLine: string line } => Entry("Message_DownloadFailedWithError", line),
            { ExitCode: int code } => Entry("Message_DownloadFailedExitCode", code),
            _ => Entry("Message_DownloadNotStarted"),
        };

        private static LogEntry Entry(string key, params object?[] args) => new(key, args, null);
    }
}
