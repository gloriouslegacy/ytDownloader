using System.Diagnostics;
using ytDownloader.Localization;
using ytDownloader.Models;

namespace ytDownloader.Services
{
    /// <summary>
    /// 합성 루트(design D1·D2·의존 방향 규칙): 서비스를 한곳에서 만들고 서비스 간·로그 연결을 한다.
    /// 화면(MainWindow·Views)은 여기서 서비스를 받아 쓴다. UI 스레드에서 만든다(AppLog·QueueRunner 가 UI 스레드 전용)
    /// shortcut: design 은 App 이 만든다고 정했지만 App.xaml.cs 가 4c 범위 밖이라 MainWindow 생성자가 만든다, 6단계(App 에서 예약 모드 분기) 때 App 으로 옮긴다
    /// </summary>
    internal sealed class AppServices
    {
        public SettingsService Settings { get; } = new();
        public ToolUpdateService ToolUpdates { get; } = new();
        public AppUpdateService AppUpdates { get; } = new();
        public DownloadService Downloader { get; } = new();
        public QueueRunner Queue { get; }
        public HistoryStore History { get; } = new();
        public AppLog Log { get; }

        /// <summary>완료된 영상이 기록에 추가됨(F5, 기록 탭 목록 갱신)</summary>
        public event Action? HistoryChanged;

        private readonly Action<string> _showStatus;

        /// <param name="writeLog">로그 패널에 한 줄 쓰기(F10)</param>
        /// <param name="showStatus">상태 표시줄에 문구 띄우기(F5 기록 저장 실패)</param>
        public AppServices(Action<string> writeLog, Action<string> showStatus)
        {
            _showStatus = showStatus;
            Log = new AppLog(writeLog);
            Queue = new QueueRunner(Downloader);
            Queue.VideoCompleted += AddHistory;
            // 시작 시 1회 읽기(design D3). 읽기 실패는 저장소가 Trace 로 남기고 빈 기록으로 계속한다
            History.Load();
            ReportHistory(saved: true);

            ToolUpdates.LogMessage += writeLog;
            AppUpdates.LogMessage += writeLog;
            // 호환 이벤트(예약 경로 StartDownloadAsync 의 yt-dlp 원문 줄). shortcut: 6단계 ScheduledRun 으로 바뀌면 삭제
            Downloader.LogMessage += writeLog;
            Queue.LogWritten += (_, entry) => Log.Write(entry);
        }

        /// <summary>
        /// 기록 저장소 호출 결과 알림(F5): 방금 다시 읽기에서 깨진 파일을 복구했으면 경고 로그, 저장 실패면 "기록을 저장하지 못했습니다" 상태 표시 + 로그
        /// </summary>
        public void ReportHistory(bool saved)
        {
            if (History.LastLoadRecovered)
                Log.Write(new LogEntry("History_CorruptRecovered", Array.Empty<object?>(), null));
            if (saved)
                return;
            Log.Write(new LogEntry("History_SaveFailed", Array.Empty<object?>(), null));
            _showStatus(Loc.T("History_SaveFailed"));
        }

        /// <summary>F5: 완료된 영상 1개 → 기록 1건(그 항목의 옵션·출처). 파일 경로가 없는 완료 줄은 기록할 수 없어 건너뛴다</summary>
        private void AddHistory(QueueItem item, DownloadEvent.VideoDone done)
        {
            if (string.IsNullOrWhiteSpace(done.FilePath))
            {
                Trace.TraceWarning($"history_skip id={item.Id} reason=no_file_path");
                return;
            }
            ReportHistory(History.Add(HistoryRecord.FromVideo(done, item.Options, item.Source, DateTime.UtcNow)));
            HistoryChanged?.Invoke();
        }
    }
}
