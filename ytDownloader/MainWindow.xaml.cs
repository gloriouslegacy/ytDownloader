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
// 2025-11 .NET 8.0, C# 12.0
// ✅ 자동 업데이트
// ✅ 라이트 / 다크 모드 전환
// ✅ 키보드 단축키 (Ctrl+T, Ctrl+L, Ctrl+S, F5)
// ✅ 드래그 앤 드롭 (URL 입력란)
// ✅ 로그 저장 기능
// ✅ 언어 전환 (한국어/English)
// ❌ 웹뷰 내장
// ✅ 채널 예약 다운로드
// ✅  다운로드 정지
// ✅ 다운로드 후 알림

namespace ytDownloader
{
    public partial class MainWindow : Window
    {
        // 서비스 (AppServices 가 만든 것을 partial 들이 쓰는 이름으로 받아 둔다)
        private readonly AppServices _services;
        private readonly SettingsService _settingsService;
        private readonly ToolUpdateService _toolUpdateService;
        private readonly AppUpdateService _appUpdateService;

        // 큐 끝 트레이 알림(F2). 첫 알림 때 만든다(OnQueueDrained)
        private Notifier? _notifier;

        // 현재 설정
        private AppSettings _currentSettings;

        /// <summary>일반 실행의 메인 창. 예약 실행(--scheduled)은 창 없이 ScheduledRun 이 돈다(App.OnStartup)</summary>
        public MainWindow()
        {
            InitializeComponent();

            // 서비스 초기화 (로그는 대기열 탭의 로그 패널로)
            _services = new AppServices(AppendOutput, text => txtStatusBar.Text = text);
            _settingsService = _services.Settings;
            _toolUpdateService = _services.ToolUpdates;
            _appUpdateService = _services.AppUpdates;

            // 설정 로드 및 UI 초기화
            _currentSettings = _settingsService.LoadSettings();
            // 이번 옵션(F4) = 기존 옵션 컨트롤이 바로 저장하는 현재 설정. 채널 모드여야 최대 N 이 붙는다(F4·F2)
            inputPanel.Initialize(_services.Queue, () => DownloadOptions.FromAppSettings(_currentSettings, string.Empty, isChannelMode: true));
            queueView.Initialize(_services.Queue, text => txtStatusBar.Text = text);
            _services.Queue.QueueDrained += OnQueueDrained;
            historyView.Initialize(_services, () => _currentSettings.SavePath, text => txtStatusBar.Text = text);
            scheduleView.Initialize(_settingsService, _currentSettings, AppendOutput);
            LoadSettingsToUI();
            AttachSettingsEventHandlers();
            // 테마 적용
            ApplyTheme(_currentSettings.Theme);

            // 키보드 단축키 설정
            SetupKeyboardShortcuts();

            // 도구 및 앱 업데이트 시작(예약 실행은 이 창을 만들지 않으므로 하지 않는다, F7)
            _ = UpdateToolsAndAppSequentiallyAsync();
        }

        /// <summary>
        /// 로그 출력 (대기열 탭의 로그 패널, 다른 스레드에서 불러도 된다)
        /// </summary>
        private void AppendOutput(string message) => queueView.Log.Append(message);

        /// <summary>
        /// 큐가 모두 끝남(F2) → 알림 켬이면 트레이 풍선(완료 n · 실패 n).
        /// 알림 경계: 트레이 아이콘을 못 만들면 경고만 남기고 이번 알림을 건너뛴다(다음 알림 때 다시 시도)
        /// </summary>
        private void OnQueueDrained(int completed, int failed)
        {
            if (!_currentSettings.EnableNotification)
                return;
            try
            {
                _notifier ??= new Notifier();
            }
            catch (Exception ex) when (ex is ArgumentException or Win32Exception or FileNotFoundException)
            {
                Trace.TraceWarning($"notify_skip reason=notifier_create_failed error={ex}");
                return;
            }
            _notifier.ShowQueueFinished(completed, failed);
        }

        /// <summary>
        /// 하이퍼링크 클릭 이벤트
        /// </summary>
        private void Hyperlink_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = e.Uri.AbsoluteUri,
                UseShellExecute = true
            });
            e.Handled = true;
        }

        /// <summary>
        /// 창 닫기 이벤트
        /// </summary>
        private void Window_Closing(object sender, CancelEventArgs e)
        {
            // 설정은 실시간으로 저장되므로 추가 작업 불필요
        }

        /// <summary>창이 닫힘 → 트레이 아이콘 정리</summary>
        protected override void OnClosed(EventArgs e)
        {
            _notifier?.Dispose();
            base.OnClosed(e);
        }

        // ===== 예약 다운로드 =====

        /// <summary>
        /// 예약 목록 새로고침
        /// </summary>
        private void RefreshScheduledChannelsList()
        {
            // 수동 예약 UI가 제거되었으므로 이 메서드 불필요
            // 기존 호출 호환성을 위해 빈 메서드로 유지
        }

        /// <summary>
        /// 탭 선택 변경 이벤트
        /// </summary>
        private async void mainTabControl_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            // 예약 탭이 선택되었을 때만 새로고침
            if (mainTabControl.SelectedItem == scheduleTabItem)
            {
                RefreshScheduledChannelsList();
                await scheduleView.UpdateSchedulerStatusAsync();
            }
        }

    }

    /// <summary>
    /// RelayCommand - 키보드 단축키용 간단한 커맨드 클래스
    /// </summary>
    public class RelayCommand : ICommand
    {
        private readonly Action _execute;
        private readonly Func<bool>? _canExecute;

        public RelayCommand(Action execute, Func<bool>? canExecute = null)
        {
            _execute = execute ?? throw new ArgumentNullException(nameof(execute));
            _canExecute = canExecute;
        }

        public event EventHandler? CanExecuteChanged
        {
            add { CommandManager.RequerySuggested += value; }
            remove { CommandManager.RequerySuggested -= value; }
        }

        public bool CanExecute(object? parameter) => _canExecute == null || _canExecute();

        public void Execute(object? parameter) => _execute();
    }
}