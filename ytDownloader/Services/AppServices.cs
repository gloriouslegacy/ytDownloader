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
        public AppLog Log { get; }

        /// <param name="writeLog">로그 패널에 한 줄 쓰기(F10)</param>
        public AppServices(Action<string> writeLog)
        {
            Log = new AppLog(writeLog);
            Queue = new QueueRunner(Downloader);

            ToolUpdates.LogMessage += writeLog;
            AppUpdates.LogMessage += writeLog;
            // 호환 이벤트(예약 경로 StartDownloadAsync 의 yt-dlp 원문 줄). shortcut: 6단계 ScheduledRun 으로 바뀌면 삭제
            Downloader.LogMessage += writeLog;
            Queue.LogWritten += (_, entry) => Log.Write(entry);
        }
    }
}
