using System.ComponentModel;
using System.Diagnostics;
using System.IO;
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
        // 설정 창은 하나만(F6). 닫히면 null
        private SettingsWindow? _settingsWindow;

        // ===== 메뉴 이벤트 핸들러 (구성 F10) =====

        /// <summary>
        /// 메뉴: 종료. 창 닫기와 같은 길(Window_Closing 의 종료 확인, F8)
        /// </summary>
        private void MenuExit_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

        /// <summary>메뉴: 설정 열기(Ctrl+,)</summary>
        private void MenuOpenSettings_Click(object sender, RoutedEventArgs e) => OpenSettings();

        /// <summary>메뉴: 정보 → 설정 창의 정보 탭(design 5-1)</summary>
        private void MenuAbout_Click(object sender, RoutedEventArgs e) => OpenSettings().SelectAboutTab();

        private void MenuGitHub_Click(object sender, RoutedEventArgs e) => OpenUrl("https://github.com/gloriouslegacy/ytDownloader");

        private void MenuReportIssue_Click(object sender, RoutedEventArgs e) => OpenUrl("https://github.com/gloriouslegacy/ytDownloader/issues");

        /// <summary>설정 창을 연다. 이미 열려 있으면 앞으로 가져온다. 값 변경은 OnSettingsChanged 로 Options 에 반영(design D4)</summary>
        private SettingsWindow OpenSettings()
        {
            if (_settingsWindow != null)
            {
                if (_settingsWindow.WindowState == WindowState.Minimized)
                    _settingsWindow.WindowState = WindowState.Normal;
                _settingsWindow.Activate();
                return _settingsWindow;
            }
            _settingsWindow = new SettingsWindow(_services, _currentSettings) { Owner = this };
            _settingsWindow.SettingsChanged += OnSettingsChanged;
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
            Trace.TraceInformation("settings_window_open");
            return _settingsWindow;
        }

        /// <summary>고정 주소를 브라우저로 연다. UI 경계: 실패해도 앱은 계속, 상태 표시줄에 짧은 문구 + 로그</summary>
        private void OpenUrl(string url)
        {
            try
            {
                using Process? process = Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
            }
            catch (Win32Exception ex)
            {
                Trace.TraceWarning($"menu_link_failed url={url} error={ex}");
                txtStatusBar.Text = Loc.T("Dialog_Error");
            }
        }

        /// <summary>
        /// 메뉴: 로그 저장(Ctrl+S). 로그 패널의 저장과 같은 방식(파일 대화상자, 실패 → "로그를 저장하지 못했습니다", F10)
        /// </summary>
        private async void MenuSaveLog_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                Filter = Loc.T("Log_SaveFilter"),
                FileName = $"ytDownloader_log_{DateTime.Now:yyyyMMdd_HHmmss}.txt",
            };
            if (dialog.ShowDialog(this) != true) return;

            try
            {
                await File.WriteAllTextAsync(dialog.FileName, queueView.Log.Text);
                txtStatusBar.Text = Loc.T("Log_Saved", dialog.FileName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                txtStatusBar.Text = Loc.T("Log_SaveFailed");
                AppendOutput($"{Loc.T("Log_SaveFailed")} path={dialog.FileName} ({ex.GetType().Name}: {ex.Message})");
            }
        }

        /// <summary>
        /// 키보드 단축키 설정: Ctrl+S 로그 저장, Ctrl+, 설정 창(F10)
        /// </summary>
        private void SetupKeyboardShortcuts()
        {
            InputBindings.Add(new KeyBinding(new RelayCommand(() => MenuSaveLog_Click(this, new RoutedEventArgs())), Key.S, ModifierKeys.Control));
            InputBindings.Add(new KeyBinding(new RelayCommand(() => OpenSettings()), Key.OemComma, ModifierKeys.Control));
        }
    }
}
