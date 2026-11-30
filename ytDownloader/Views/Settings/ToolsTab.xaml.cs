using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using ytDownloader.Localization;
using ytDownloader.Models;
using ytDownloader.Services;
using ytDownloader.Services.Tools;

namespace ytDownloader.Views.Settings
{
    /// <summary>
    /// 설정 창 도구 탭(F7, design D6): yt-dlp·ffmpeg 의 현재 버전(로컬 실행)·최신 버전(UpdateChecker 결과 → state.json 캐시)·설치 경로·마지막 확인 시각·확인 실패.
    /// [업데이트]/[설치]는 큐를 보류한 채 설치하고, 큐에 대기·진행·일시 중지 항목이 있거나 다른 설치가 보류 중이면 비활성(F7).
    /// 최신 버전 확인(네트워크)은 직접 하지 않는다 — [지금 확인]도 UpdateChecker.CheckToolsNowAsync 에 맡긴다. UI 스레드 전용
    /// </summary>
    public partial class ToolsTab : UserControl
    {
        private AppServices? _services;
        private Action<string> _showError = _ => { };
        private ToolPaths? _paths;
        private YtDlpTool? _ytDlp;
        private FfmpegTool? _ffmpeg;
        private ToolVersionResult? _yNow, _fNow;
        private Button? _working;
        private bool _checking;

        public ToolsTab()
        {
            InitializeComponent();
        }

        /// <summary>서비스 연결(설정 창 생성 시 1회). 표시는 탭이 보일 때(Loaded) 채운다</summary>
        internal void Initialize(AppServices services, Action<string> showError)
        {
            _services = services;
            _showError = showError;
            _paths = new ToolPaths();
            _ytDlp = new YtDlpTool(_paths);
            _ffmpeg = new FfmpegTool(_paths);
            txtYtDlpPath.Text = _paths.YtDlpPath;
            txtFfmpegPath.Text = _paths.FfmpegPath;
        }

        /// <summary>
        /// 탭이 보일 때마다 구독하고(탭 전환·창 닫힘에 Unloaded 로 해제, Loaded 가 거듭 와도 겹치지 않게 먼저 해제) 현재 버전을 다시 읽는다 — 다른 곳(배너)에서 설치했어도 맞게
        /// </summary>
        private async void ToolsTab_Loaded(object sender, RoutedEventArgs e)
        {
            if (_services == null)
                return;
            try
            {
                ToolsTab_Unloaded(sender, e);
                _services.Queue.PropertyChanged += Queue_PropertyChanged;
                _services.Updates.ToolsChecked += Render;
                Render();
                await RefreshAsync();
            }
            catch (Exception ex)
            {
                // 종단(UI 경계, async void): 예상 못 한 예외로 앱이 꺼지지 않게. 사용자에게는 짧은 문구만, 스택은 Trace
                Trace.TraceError($"tools_tab_load_failed error={ex}");
                _showError(Loc.T("Tools_CheckFailed"));
            }
        }

        private void ToolsTab_Unloaded(object sender, RoutedEventArgs e)
        {
            if (_services == null)
                return;
            _services.Queue.PropertyChanged -= Queue_PropertyChanged;
            _services.Updates.ToolsChecked -= Render;
        }

        private void Queue_PropertyChanged(object? sender, PropertyChangedEventArgs e) => UpdateButtons();

        /// <summary>현재 버전을 로컬 실행으로 다시 읽고 다시 그린다(실패는 각 도구가 Trace 로 남기고 "확인 실패"로 표시)</summary>
        private async Task RefreshAsync()
        {
            (_yNow, _fNow) = (await _ytDlp!.GetCurrentVersionAsync(), await _ffmpeg!.GetCurrentVersionAsync());
            Render();
        }

        /// <summary>최신 버전·마지막 확인 시각은 state.json(UpdateChecker 가 저장), 확인·설치 실패는 이번 실행의 UpdateChecker 결과(메모리)</summary>
        private void Render()
        {
            AppState state = _services!.State.Load();
            ToolStatus? y = _services.Updates.YtDlp, f = _services.Updates.Ffmpeg;
            RenderTool(_yNow, y?.LatestVersion ?? state.LastKnownYtDlp, y, YtDlpTool.IsNewer, txtYtDlpCurrent, txtYtDlpLatest, txtYtDlpState, btnYtDlp);
            RenderTool(_fNow, f?.LatestVersion ?? state.LastKnownFfmpeg, f, FfmpegTool.IsNewer, txtFfmpegCurrent, txtFfmpegLatest, txtFfmpegState, btnFfmpeg);
            txtLastChecked.Text = state.LastToolCheckUtc is DateTime last ? last.ToLocalTime().ToString("yyyy-MM-dd HH:mm") : Loc.T("Tools_NeverChecked");
            txtCheckFailed.Visibility = y?.CheckFailed == true || f?.CheckFailed == true ? Visibility.Visible : Visibility.Collapsed;
            UpdateButtons();
        }

        private void RenderTool(ToolVersionResult? now, string? latest, ToolStatus? status, Func<string, string, bool> isNewer,
            TextBlock current, TextBlock latestText, TextBlock state, Button button)
        {
            string? version = now?.Version;
            current.Text = now == null ? string.Empty
                : version ?? Loc.T(now.Failed ? "Tools_CheckFailed" : "Tools_NotInstalled")
                    + (!now.Failed && status?.InstallFailed == true ? " · " + Loc.T("Tools_InstallFailed") : string.Empty);
            latestText.Text = latest ?? Loc.T(status?.CheckFailed == true ? "Tools_CheckFailed" : "Tools_NeverChecked");
            state.Text = version == null || latest == null ? string.Empty
                : isNewer(version, latest) ? Loc.T("Tools_UpdateAvailable", latest) : Loc.T("Tools_UpToDate");
            button.Content = ButtonLabel(now, button);
        }

        private string ButtonLabel(ToolVersionResult? now, Button button)
            => Loc.T(button == _working ? "Tools_Working" : now is { Version: null, Failed: false } ? "Tools_Install" : "Tools_Update");

        /// <summary>F7: 다운로드 중(대기·진행·일시 중지 항목) 또는 다른 설치의 큐 보류 중이면 비활성 + 이유 툴팁, 이 탭의 설치 중엔 둘 다 비활성.
        /// 설치와 [지금 확인]은 서로 배타 — 설치 중엔 [지금 확인], 확인 중엔 설치 버튼이 비활성</summary>
        private void UpdateButtons()
        {
            bool busy = _services!.Queue.HasUnfinished || _services.Queue.IsHeld;
            foreach (Button button in new[] { btnYtDlp, btnFfmpeg })
            {
                button.IsEnabled = !busy && _working == null && !_checking;
                button.ToolTip = busy && _working == null ? Loc.T("Tools_BusyHint") : null;
            }
            btnCheckNow.IsEnabled = _working == null && !_checking;
        }

        /// <summary>[업데이트]/[설치]: 큐 보류 → 설치(스레드 풀, 실패 시 기존 파일 유지) → 보류 해제 → 현재 버전 다시 읽기. 실패 → "도구를 설치하지 못했습니다"(원인은 도구가 Trace)</summary>
        private async void Install_Click(object sender, RoutedEventArgs e)
        {
            if (_services == null || _working != null || _checking || sender is not Button button)
                return;
            bool isYtDlp = button == btnYtDlp;
            string tool = isYtDlp ? "yt-dlp" : "ffmpeg";
            var clock = Stopwatch.StartNew();
            Trace.TraceInformation($"tools_tab_install start tool={tool}");
            try
            {
                _showError(string.Empty);
                _working = button;
                Render();
                bool ok;
                _services.Queue.Hold();
                try
                {
                    ok = await Task.Run(() => isYtDlp ? _ytDlp!.InstallOrUpdateAsync() : _ffmpeg!.InstallOrUpdateAsync());
                }
                finally
                {
                    _working = null;
                    _services.Queue.Release();
                }
                Trace.TraceInformation($"tools_tab_install end tool={tool} ok={ok} ms={clock.ElapsedMilliseconds}");
                if (!ok)
                    _showError(Loc.T("Tools_InstallFailed"));
                await RefreshAsync();
            }
            catch (Exception ex)
            {
                // 종단(UI 경계, async void): 예상 못 한 예외로 앱이 꺼지지 않게. 사용자에게는 짧은 문구만, 스택은 Trace
                Trace.TraceError($"tools_tab_install_failed tool={tool} ms={clock.ElapsedMilliseconds} error={ex}");
                _showError(Loc.T("Tools_InstallFailed"));
            }
            finally
            {
                _working = null;
                button.Content = ButtonLabel(isYtDlp ? _yNow : _fNow, button);
                UpdateButtons();
            }
        }

        /// <summary>[지금 확인](F7): 24시간과 무관하게 최신 버전 확인. 확인 중엔 버튼 비활성·"진행 중…", 끝나면 다시 그린다(실패 표시는 Render 의 CheckFailed)</summary>
        private async void CheckNow_Click(object sender, RoutedEventArgs e)
        {
            if (_services == null || _working != null || _checking)
                return;
            Trace.TraceInformation("tools_tab_check_now start");
            try
            {
                _checking = true;
                _showError(string.Empty);
                btnCheckNow.Content = Loc.T("Tools_Working");
                UpdateButtons();
                await _services.Updates.CheckToolsNowAsync();
                Render();
            }
            catch (Exception ex)
            {
                // 종단(UI 경계, async void): 예상 못 한 예외로 앱이 꺼지지 않게. 사용자에게는 짧은 문구만, 스택은 Trace
                Trace.TraceError($"tools_tab_check_now_failed error={ex}");
                _showError(Loc.T("Tools_CheckFailed"));
            }
            finally
            {
                _checking = false;
                btnCheckNow.SetResourceReference(ContentProperty, "Tools_CheckNow");
                UpdateButtons();
            }
        }

        /// <summary>도구 폴더(고정 경로)를 탐색기로 연다. 셸 실행 없이 Windows 폴더의 explorer.exe + 인자 토큰(HistoryView 와 같은 방식)</summary>
        private void OpenFolder_Click(object sender, RoutedEventArgs e)
        {
            if (_paths == null)
                return;
            var info = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = false };
            info.ArgumentList.Add(_paths.ToolsPath);
            try
            {
                using Process? process = Process.Start(info);
                Trace.TraceInformation("tools_open_folder");
            }
            catch (Win32Exception ex)
            {
                // 복구(UI 경계): 탐색기를 못 띄워도 앱은 계속. 사용자에게는 짧은 문구만, 스택은 Trace
                Trace.TraceWarning($"tools_open_folder_failed error={ex}");
                _showError(Loc.T("Dialog_Error"));
            }
        }
    }
}
