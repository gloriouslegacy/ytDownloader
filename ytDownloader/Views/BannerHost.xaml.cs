using System.Diagnostics;
using System.Reflection;
using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Controls;
using ytDownloader.Localization;
using ytDownloader.Services;
using ytDownloader.Services.Tools;

namespace ytDownloader.Views
{
    /// <summary>
    /// 메인 창 위쪽 배너(F8, design D6): BannerService 의 보이는 배너를 그리고 버튼 동작을 한다. 원인 연결(언제 Show/Clear 할지)은 부모(MainWindow.Updates)가 한다.
    /// 동작 실패는 배너를 남기고 그 배너 안에 문구를 띄운다. UI 스레드 전용
    /// </summary>
    public partial class BannerHost : UserControl
    {
        private AppServices? _services;
        private BannerService? _banners;
        private YtDlpTool? _ytDlp;
        private FfmpegTool? _ffmpeg;

        /// <summary>[폴더 바꾸기]로 쓸 수 있는 새 폴더를 골랐음(문제 폴더, 새 폴더). 설정 저장·Options·큐 반영은 부모가 한다. 이벤트 뒤 폴더 배너는 Clear 된다</summary>
        internal event Action<string, string>? FolderChangeRequested;

        /// <summary>[업데이트] 성공으로 앱을 끝내기 직전(Application.Shutdown 앞). 부모가 종료 확인을 건너뛰게 한다(확인은 [업데이트]가 이미 받음)</summary>
        internal event Action? ShuttingDownForUpdate;

        public BannerHost()
        {
            InitializeComponent();
        }

        /// <summary>서비스 연결(메인 창 생성 시 1회)</summary>
        internal void Initialize(AppServices services, BannerService banners)
        {
            _services = services;
            _banners = banners;
            var paths = new ToolPaths();
            _ytDlp = new YtDlpTool(paths);
            _ffmpeg = new FfmpegTool(paths);
            banners.Items.CollectionChanged += (_, _) => Render();
            Render();
        }

        private void Render()
        {
            Banner? tool = Shown(BannerKind.ToolMissing), app = Shown(BannerKind.AppUpdate), folder = Shown(BannerKind.FolderNotWritable);
            Show(bnTool, txtToolError, tool != null);
            Show(bnApp, txtAppError, app != null);
            Show(bnFolder, txtFolderError, folder != null);
            if (tool != null)
                txtTool.Text = Loc.T("Banner_ToolMissing", string.Join(", ", tool.Args));
            if (app?.Args[0] is UpdateCheckResult update)
                txtApp.Text = Loc.T("Banner_AppUpdate", update.LatestVersion, CurrentVersion());
            if (folder != null)
                txtFolder.Text = Loc.T("Banner_FolderNotWritable", folder.Args[0]);
        }

        private Banner? Shown(BannerKind kind) => _banners!.Items.FirstOrDefault(b => b.Kind == kind);

        /// <summary>숨기면 그 배너의 실패 문구도 지운다(다시 뜰 때 새로 시작)</summary>
        private static void Show(Border banner, TextBlock error, bool visible)
        {
            banner.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
            if (!visible)
                SetError(error, null);
        }

        private static void SetError(TextBlock error, string? text)
        {
            error.Text = text ?? string.Empty;
            error.Visibility = text == null ? Visibility.Collapsed : Visibility.Visible;
        }

        /// <summary>이 앱 버전(AppUpdateService 와 같은 출처: InformationalVersion 의 '+' 앞)</summary>
        private static string CurrentVersion()
        {
            string version = Assembly.GetExecutingAssembly().GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? string.Empty;
            int plus = version.IndexOf('+');
            return plus < 0 ? version : version[..plus];
        }

        private void Close_Click(object sender, RoutedEventArgs e) =>
            _banners?.Dismiss(Enum.Parse<BannerKind>((string)((Button)sender).Tag));

        /// <summary>
        /// [설치](F8): 배너의 없는 도구를 큐를 보류한 채 설치(도구 탭과 같은 방식, 실패 시 기존 파일 유지). 모두 성공 → 배너 Clear,
        /// 실패한 도구가 있으면 그 도구로 배너 유지 + "도구를 설치하지 못했습니다"(원인은 도구가 Trace). 다른 설치가 보류 중이면 하지 않는다
        /// </summary>
        private async void Install_Click(object sender, RoutedEventArgs e)
        {
            if (_services == null || _banners?.Current(BannerKind.ToolMissing) is not Banner banner)
                return;
            if (_services.Queue.IsHeld)
            {
                SetError(txtToolError, Loc.T("Tools_Working"));
                return;
            }
            var clock = Stopwatch.StartNew();
            Trace.TraceInformation($"banner_install start tools={string.Join(",", banner.Args)}");
            try
            {
                SetError(txtToolError, null);
                btnInstall.IsEnabled = false;
                var failed = new List<object>();
                _services.Queue.Hold();
                try
                {
                    foreach (object tool in banner.Args)
                    {
                        bool ok = await Task.Run(() => tool is "yt-dlp" ? _ytDlp!.InstallOrUpdateAsync() : _ffmpeg!.InstallOrUpdateAsync());
                        if (!ok)
                            failed.Add(tool);
                    }
                }
                finally
                {
                    btnInstall.IsEnabled = true;
                    _services.Queue.Release();
                }
                Trace.TraceInformation($"banner_install end failed={string.Join(",", failed)} ms={clock.ElapsedMilliseconds}");
                if (failed.Count == 0)
                {
                    _banners.Clear(BannerKind.ToolMissing);
                    return;
                }
                _banners.Show(BannerKind.ToolMissing, failed.ToArray());
                SetError(txtToolError, Loc.T("Tools_InstallFailed"));
            }
            catch (Exception ex)
            {
                // 종단(UI 경계, async void): 예상 못 한 예외로 앱이 꺼지지 않게. 사용자에게는 짧은 문구만, 스택은 Trace
                Trace.TraceError($"banner_install_failed ms={clock.ElapsedMilliseconds} error={ex}");
                SetError(txtToolError, Loc.T("Tools_InstallFailed"));
            }
        }

        /// <summary>
        /// [업데이트](F8): 대기·진행·일시 중지 항목이 있으면 확인(취소면 계속 받음) → 큐 전체 중지 → 기존 설치형·포터블 업데이트(AppUpdateService) → 성공이면 앱 종료.
        /// 실패 → 배너 유지 + "업데이트 실행 실패"(원인은 AppUpdateService 로그), 이 동작이 멈춘 큐는 다시 재개(이미 일시정지였으면 그대로). 확인 모달은 종료 확인과 같은 방식
        /// </summary>
        private async void Update_Click(object sender, RoutedEventArgs e)
        {
            if (_services == null || _banners?.Current(BannerKind.AppUpdate)?.Args[0] is not UpdateCheckResult update)
                return;
            if (_services.Queue.HasUnfinished
                && MessageBox.Show(Loc.T("Banner_UpdateConfirm"), Loc.T("Exit_ConfirmTitle"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            {
                Trace.TraceInformation("banner_update canceled");
                return;
            }
            bool wasPaused = _services.Queue.IsPaused;
            Trace.TraceInformation($"banner_update start unfinished={_services.Queue.HasUnfinished} was_paused={wasPaused}");
            bool ok = false;
            try
            {
                _services.Queue.StopAll();
                SetError(txtAppError, null);
                btnUpdate.IsEnabled = false;
                try
                {
                    ok = await _services.AppUpdates.RunUpdateAsync(update);
                }
                finally
                {
                    btnUpdate.IsEnabled = true;
                }
                Trace.TraceInformation($"banner_update end ok={ok}");
                if (ok)
                {
                    ShuttingDownForUpdate?.Invoke();
                    Application.Current.Shutdown();
                    return;
                }
                SetError(txtAppError, Loc.T("Message_UpdateFailed"));
            }
            catch (Exception ex)
            {
                // 종단(UI 경계, async void): 예상 못 한 예외로 앱이 꺼지지 않게. 사용자에게는 짧은 문구만, 스택은 Trace
                Trace.TraceError($"banner_update_failed version={update.LatestVersion} error={ex}");
                SetError(txtAppError, Loc.T("Message_UpdateFailed"));
            }
            // 업데이트 실패(메인 결정): 이 동작이 멈춘 큐만 이어서 받는다
            if (!ok && !wasPaused)
                _services.Queue.Resume();
        }

        /// <summary>[새 기능 보기](F8): 릴리스 페이지. https 이고 호스트가 github.com(또는 그 하위)일 때만 브라우저로 연다(API 응답은 비신뢰)</summary>
        private void WhatsNew_Click(object sender, RoutedEventArgs e)
        {
            string url = (_banners?.Current(BannerKind.AppUpdate)?.Args[0] as UpdateCheckResult)?.ReleasePageUrl ?? string.Empty;
            if (!IsGitHubHttps(url, out Uri? uri))
            {
                Trace.TraceWarning("banner_whats_new_rejected reason=not_github_https");
                SetError(txtAppError, Loc.T("Message_OpenUrlFailed", url));
                return;
            }
            try
            {
                using Process? process = Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true });
            }
            catch (Exception ex)
            {
                // 종단(UI 경계, 다른 배너 버튼과 같은 방식): 브라우저를 못 띄워도(Win32Exception 등) 앱은 계속. 사용자에게는 짧은 문구, 스택은 Trace
                Trace.TraceError($"banner_whats_new_failed error={ex}");
                SetError(txtAppError, Loc.T("Message_OpenUrlFailed", url));
            }
        }

        /// <summary>절대 URL, scheme https, 호스트가 github.com 또는 *.github.com(대소문자 무시)</summary>
        internal static bool IsGitHubHttps(string url, [System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out Uri? uri) =>
            Uri.TryCreate(url, UriKind.Absolute, out uri) && uri.Scheme == Uri.UriSchemeHttps
            && (uri.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase) || uri.Host.EndsWith(".github.com", StringComparison.OrdinalIgnoreCase));

        /// <summary>[폴더 바꾸기](F8): 폴더 선택 → 쓸 수 있으면 FolderChangeRequested 후 폴더 배너 Clear, 아니면 배너 유지 + "이 폴더에 쓸 수 없습니다."</summary>
        [SupportedOSPlatform("windows")]
        private void ChangeFolder_Click(object sender, RoutedEventArgs e)
        {
            if (_banners?.Current(BannerKind.FolderNotWritable)?.Args[0] is not string oldFolder)
                return;
            try
            {
                using var dialog = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = oldFolder };
                if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                    return;
                if (!FolderProbe.CanWrite(dialog.SelectedPath, $"banner_{Guid.NewGuid().ToString("N")[..8]}"))
                {
                    SetError(txtFolderError, Loc.T("Settings_FolderNotWritable"));
                    return;
                }
                Trace.TraceInformation("banner_folder_changed");
                FolderChangeRequested?.Invoke(oldFolder, dialog.SelectedPath);
                _banners.Clear(BannerKind.FolderNotWritable);
            }
            catch (Exception ex)
            {
                // 종단(UI 경계): 예상 못 한 예외로 앱이 꺼지지 않게. 사용자에게는 짧은 문구만, 스택은 Trace
                Trace.TraceError($"banner_folder_change_failed error={ex}");
                SetError(txtFolderError, Loc.T("Settings_FolderNotWritable"));
            }
        }
    }
}
