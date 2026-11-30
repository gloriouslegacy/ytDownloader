using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Navigation;
using ytDownloader.Localization;
using ytDownloader.Models;
using ytDownloader.Services;

namespace ytDownloader
{
    public partial class MainWindow
    {
        /// <summary>
        /// 로그 출력 (대기열 탭의 로그 패널, 다른 스레드에서 불러도 된다)
        /// </summary>
        private void AppendOutput(string message) => queueView.Log.Append(message);

        // ── 예약 경로(DownloadService 호환 이벤트) 화면 갱신 ──
        // shortcut: 진행 막대가 없어져 진행은 로그 줄로 남긴다. 6단계(ScheduledRun)에서 이 구역(ShowDownloadEvent~OnDownloadCompleted) 삭제

        /// <summary>진행을 10% 단위로만 로그에 남긴다 — 줄마다 남기면 로그 패널 상한을 넘어 예약 로그 앞부분이 잘린다</summary>
        private int _lastLoggedPercentStep = -1;

        /// <summary>
        /// 실행 이벤트 → 로그(진행 %·속도·남은 시간은 10% 단위). %가 없는 이벤트(변환 단계)는 남기지 않는다
        /// </summary>
        private void ShowDownloadEvent(DownloadEvent ev)
        {
            switch (ev)
            {
                case DownloadEvent.Progress { Percent: double percent } progress when (int)percent / 10 != _lastLoggedPercentStep:
                    _lastLoggedPercentStep = (int)percent / 10;
                    _appLog.Write(LogEntry.Raw($"{percent:F0}% · {Loc.T("Label_Speed")} {progress.Speed ?? "-"} · {Loc.T("Label_ETA")} {progress.Eta ?? "-"}"));
                    break;
                case DownloadEvent.VideoDone done:
                    _appLog.Write(LogEntry.Raw(done.FilePath));
                    break;
                case DownloadEvent.Log log:
                    _appLog.Write(log.Entry);
                    break;
            }
        }

        /// <summary>
        /// 실행 결과 → 로그·완료 알림
        /// </summary>
        private void ShowDownloadResult(DownloadResult result)
        {
            _appLog.Write(ResultEntry(result));
            if (result.Outcome == DownloadOutcome.Completed && _currentSettings.EnableNotification)
            {
                // 순서대로 실행 중인 다음 URL 을 막지 않도록 대화상자는 비동기로 띄운다
                Dispatcher.InvokeAsync(() => MessageBox.Show(Loc.T("Message_DownloadCompleted"), Loc.T("Dialog_DownloadComplete"), MessageBoxButton.OK, MessageBoxImage.Information));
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

        /// <summary>
        /// 호환 이벤트(DownloadService.StartDownloadAsync — 예약 자동 실행 경로) → 같은 화면 갱신
        /// </summary>
        private void OnDownloadProgressChanged(object? sender, DownloadEvent e) => Dispatcher.Invoke(() => ShowDownloadEvent(e));

        private void OnDownloadCompleted(object? sender, DownloadResult e) => Dispatcher.Invoke(() => ShowDownloadResult(e));

        /// <summary>
        /// 큐가 모두 끝남 → 알림 켬이면 기존 완료 대화상자 1회. 큐 실행을 막지 않도록 비동기로 띄운다.
        /// shortcut: F2 트레이 풍선(완료 n · 실패 n)은 6단계 Notifier, 그때 대화상자를 교체
        /// </summary>
        private void OnQueueDrained(int completed, int failed)
        {
            if (_currentSettings.EnableNotification)
                Dispatcher.InvokeAsync(() => MessageBox.Show(Loc.T("Message_DownloadCompleted"), Loc.T("Dialog_DownloadComplete"), MessageBoxButton.OK, MessageBoxImage.Information));
        }
    }
}
