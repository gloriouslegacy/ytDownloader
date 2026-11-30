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
        /// 로그 출력
        /// </summary>
        private void AppendOutput(string message)
        {
            Dispatcher.Invoke(() =>
            {
                txtOutput.AppendText(message + Environment.NewLine);
                txtOutput.ScrollToEnd();
            });
        }

        /// <summary>
        /// 실행 이벤트 → 기존 화면(진행 막대·%·속도·남은 시간, 로그). %가 없는 이벤트(변환 단계)는 막대를 그대로 둔다
        /// </summary>
        private void ShowDownloadEvent(DownloadEvent ev)
        {
            switch (ev)
            {
                case DownloadEvent.Progress { Percent: double percent } progress:
                    progressBar.Value = percent;
                    txtProgress.Text = $"{percent:F0}%";
                    txtSpeed.Text = progress.Speed ?? "-";
                    txtEta.Text = progress.Eta ?? "-";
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
        /// 실행 결과 → 로그·완료 표시·완료 알림
        /// </summary>
        private void ShowDownloadResult(DownloadResult result)
        {
            _appLog.Write(ResultEntry(result));
            if (result.Outcome != DownloadOutcome.Completed)
                return;

            progressBar.Value = 100;
            txtProgress.Text = "100%";
            txtSpeed.Text = "-";
            txtEta.Text = Loc.T("Status_EtaCompleted");
            if (_currentSettings.EnableNotification)
            {
                // 순서대로 실행 중인 다음 URL 을 막지 않도록 대화상자는 비동기로 띄운다
                Dispatcher.InvokeAsync(() => MessageBox.Show(Loc.T("Message_DownloadCompleted"), Loc.T("Dialog_DownloadComplete"), MessageBoxButton.OK, MessageBoxImage.Information));
            }
        }

        /// <summary>
        /// 실행 결과 → 로그 문구 키 대응표(F2·F3). URL·포맷 거부(사전 검사)와 실행 파일 시작 실패는 ProcessError 이고 종료 코드·오류 줄이 없다 →
        /// "시작하지 못했습니다"(거부 사유는 그 앞에 Message_DownloadUrlRejected·Message_UnknownFormat 로그가 이미 나옴)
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
        /// 정지 버튼이 취소하는 토큰. 여러 번 누른 다운로드 버튼이 함께 쓴다.
        /// shortcut: 필드가 본파일 밖(Files 범위), 4단계 QueueRunner 로 바뀔 때 삭제
        /// </summary>
        private CancellationTokenSource? _downloadCts;

        /// <summary>
        /// URL 다운로드 버튼 클릭
        /// </summary>
        private async void btnDownload_Click(object sender, RoutedEventArgs e) => await RunUrlsAsync(txtUrls.Text, isChannelMode: false);

        /// <summary>
        /// 채널 다운로드 버튼 클릭
        /// </summary>
        private async void btnChannelDownload_Click(object sender, RoutedEventArgs e) => await RunUrlsAsync(txtChannelUrl.Text, isChannelMode: true);

        /// <summary>
        /// 입력 URL 을 하나씩 순서대로 실행(design 5-4 3단계 임시, 4단계 QueueRunner 로 대체).
        /// 정지는 진행 중인 실행을 끝내고 남은 URL 도 건너뛴다. 종료 실패(StopFailed)면 남은 URL 을 시작하지 않는다(F3)
        /// </summary>
        private async Task RunUrlsAsync(string text, bool isChannelMode)
        {
            if (_downloadCts is null || _downloadCts.IsCancellationRequested)
                _downloadCts = new CancellationTokenSource();
            CancellationToken ct = _downloadCts.Token;
            var events = new Progress<DownloadEvent>(ShowDownloadEvent);
            string correlationId = "-";

            try
            {
                foreach (string url in text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                {
                    if (ct.IsCancellationRequested)
                        break;
                    correlationId = Guid.NewGuid().ToString("N")[..8];
                    var options = DownloadOptions.FromAppSettings(_currentSettings, url.Trim(), isChannelMode);
                    DownloadResult result = await _downloadService.RunAsync(options, correlationId, events, ct);
                    ShowDownloadResult(result);
                    if (result.Reason == DownloadFailureReason.StopFailed)
                        break;
                }
            }
            catch (Exception ex)
            {
                // async void 버튼 핸들러 경계(종단): 앱을 끝내지 않고 기록·표시만, 실행 상태를 모르니 남은 URL 은 시작하지 않는다.
                // 실행 중에 바꾸는 버튼 상태가 없어 복구할 것은 없다
                Trace.TraceError($"download_run_failed id={correlationId} error={ex}");
                _appLog.Write(Entry("Message_DownloadRunFailed"));
            }
        }

        /// <summary>
        /// 다운로드 정지 버튼
        /// </summary>
        private void btnStopDownload_Click(object sender, RoutedEventArgs e) => _downloadCts?.Cancel();
    }
}
