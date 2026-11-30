using ytDownloader.Localization;

namespace ytDownloader.Services
{
    /// <summary>
    /// 트레이 풍선 알림 (design D7·Q-G, F2 큐 끝 알림, F9 예약 알림). WinForms NotifyIcon 하나를 쓴다.
    /// 아이콘은 첫 알림 때 트레이에 나타나 Dispose 때 사라진다. Loc 를 쓰므로 UI 스레드에서만 만들고 호출한다.
    /// 알림 켬/끔 판단은 호출부가 한다. WinForms·System.Drawing 형식은 WPF 이름과 겹치지 않게 완전 수식으로 쓴다
    /// (UseWindowsForms 없이 Ookii.Dialogs.Wpf 의 FrameworkReference Microsoft.WindowsDesktop.App 로 참조됨)
    /// </summary>
    internal sealed class Notifier : IDisposable
    {
        /// <summary>
        /// 풍선이 보이는 시간. 예약 실행은 풍선을 띄운 뒤 이만큼 기다리고 종료한다(F9 약 5초)
        /// </summary>
        public static TimeSpan DisplayTime { get; } = TimeSpan.FromSeconds(5);

        private readonly System.Drawing.Icon _appIcon;
        private readonly System.Windows.Forms.NotifyIcon _notifyIcon;

        public Notifier()
        {
            // 실행 파일에 박힌 앱 아이콘(csproj ApplicationIcon)
            _appIcon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath!) ?? (System.Drawing.Icon)System.Drawing.SystemIcons.Application.Clone();
            _notifyIcon = new System.Windows.Forms.NotifyIcon { Icon = _appIcon, Text = Loc.T("Notify_Tooltip") };
        }

        /// <summary>
        /// 큐가 모두 끝났을 때 1회 (F2)
        /// </summary>
        public void ShowQueueFinished(int completed, int failed) =>
            Show(Loc.T("Notify_QueueFinishedTitle"), Loc.T("Notify_QueueFinished", completed, failed));

        /// <summary>
        /// 예약 실행이 끝났을 때 (F9). 호출부는 이후 DisplayTime 만큼 기다린 뒤 종료한다
        /// </summary>
        public void ShowScheduledFinished(string taskName, int completed, int failed) =>
            Show(Loc.T("Notify_ScheduledFinishedTitle"), Loc.T("Notify_ScheduledFinished", taskName, completed, failed));

        private void Show(string title, string text)
        {
            _notifyIcon.Visible = true;
            _notifyIcon.ShowBalloonTip((int)DisplayTime.TotalMilliseconds, title, text, System.Windows.Forms.ToolTipIcon.Info);
        }

        /// <summary>
        /// 트레이에서 아이콘을 지운다
        /// </summary>
        public void Dispose()
        {
            _notifyIcon.Visible = false;
            _notifyIcon.Dispose();
            _appIcon.Dispose();
        }
    }
}
