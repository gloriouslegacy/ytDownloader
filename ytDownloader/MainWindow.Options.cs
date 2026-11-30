using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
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
        /// 설정을 UI에 로드. 이번 옵션(F4)의 시작값 = 설정 파일의 기본값(design D4). 채널 모드여야 최대 N 이 붙는다(F4·F2)
        /// </summary>
        private void LoadSettingsToUI()
        {
            optionsEditor.Load(DownloadOptions.FromAppSettings(_currentSettings, string.Empty, isChannelMode: true));
            ChkEnableNotification.IsChecked = _currentSettings.EnableNotification;

            // 예약 목록 로드
            RefreshScheduledChannelsList();
        }

        /// <summary>Options 접기/펼치기(접힘 기본, design D5)</summary>
        private void btnToggleOptions_Click(object sender, RoutedEventArgs e)
        {
            bool expand = optionsEditor.Visibility != Visibility.Visible;
            optionsEditor.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
            btnToggleOptions.Content = expand ? "▾" : "▸";
        }

        /// <summary>알림 켬/끔은 설정이라 바로 저장한다(다운로드 옵션과 달리, F6 의 일반 탭 항목). 로드 때 같은 값이면 저장하지 않는다</summary>
        private void ChkEnableNotification_Changed(object sender, RoutedEventArgs e)
        {
            bool enabled = ChkEnableNotification.IsChecked == true;
            if (_currentSettings.EnableNotification == enabled) return;
            _currentSettings.EnableNotification = enabled;
            _settingsService.SaveSettings(_currentSettings);
        }

        /// <summary>
        /// 프로그램 재시작 버튼
        /// </summary>
        private void pgRestart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule?.FileName ?? "";
                if (string.IsNullOrWhiteSpace(exePath))
                {
                    MessageBox.Show(Loc.T("Message_ExePathNotFound"), Loc.T("Dialog_Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    UseShellExecute = true
                });

                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                MessageBox.Show(Loc.T("Message_RestartFailed", ex.Message), Loc.T("Dialog_Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
