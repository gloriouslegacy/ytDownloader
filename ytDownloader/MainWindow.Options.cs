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
        // 마지막으로 Options 에 반영한 기본값. 설정 창 변경 때 이것과 비교해 바뀐 칸만 덮는다(F4 "바뀐 칸만")
        private DownloadOptions _defaults = new();

        /// <summary>
        /// 설정을 UI에 로드. 이번 옵션(F4)의 시작값 = 설정 파일의 기본값(design D4). 채널 모드여야 최대 N 이 붙는다(F4·F2)
        /// </summary>
        private void LoadSettingsToUI()
        {
            _defaults = DownloadOptions.FromAppSettings(_currentSettings, string.Empty, isChannelMode: true);
            optionsEditor.Load(_defaults);

            // 예약 목록 로드
            RefreshScheduledChannelsList();
        }

        /// <summary>
        /// 설정 창 값 변경(design D4 Q-C, F6). 이전 기본값과 달라진 다운로드 칸(기본 저장 폴더 포함)만 Options 의 현재 값에 덮고,
        /// 사용자가 바꾼 다른 칸은 둔다. 큐에 든 항목은 그대로. 알림은 _currentSettings 공유, 테마·언어는 App 이 적용
        /// </summary>
        private void OnSettingsChanged(object? sender, AppSettings settings)
        {
            DownloadOptions before = _defaults;
            DownloadOptions after = DownloadOptions.FromAppSettings(settings, string.Empty, isChannelMode: true);
            _defaults = after;

            DownloadOptions o = optionsEditor.GetOptions();
            int changed = 0;
            T Pick<T>(T current, T oldDefault, T newDefault)
            {
                if (EqualityComparer<T>.Default.Equals(oldDefault, newDefault)) return current;
                changed++;
                return newDefault;
            }
            o.SavePath = Pick(o.SavePath, before.SavePath, after.SavePath);
            o.Format = Pick(o.Format, before.Format, after.Format);
            o.DownloadSubtitle = Pick(o.DownloadSubtitle, before.DownloadSubtitle, after.DownloadSubtitle);
            o.SubtitleLang = Pick(o.SubtitleLang, before.SubtitleLang, after.SubtitleLang);
            o.SubtitleFormat = Pick(o.SubtitleFormat, before.SubtitleFormat, after.SubtitleFormat);
            o.SaveThumbnail = Pick(o.SaveThumbnail, before.SaveThumbnail, after.SaveThumbnail);
            o.UseStructuredFolder = Pick(o.UseStructuredFolder, before.UseStructuredFolder, after.UseStructuredFolder);
            o.MaxDownloads = Pick(o.MaxDownloads, before.MaxDownloads, after.MaxDownloads);
            o.SingleVideoOnly = Pick(o.SingleVideoOnly, before.SingleVideoOnly, after.SingleVideoOnly);
            if (changed == 0) return;

            optionsEditor.Load(o);
            Trace.TraceInformation($"options_defaults_applied fields={changed}");
        }

        /// <summary>Options 접기/펼치기(접힘 기본, design D5)</summary>
        private void btnToggleOptions_Click(object sender, RoutedEventArgs e)
        {
            bool expand = optionsEditor.Visibility != Visibility.Visible;
            optionsEditor.Visibility = expand ? Visibility.Visible : Visibility.Collapsed;
            btnToggleOptions.Content = expand ? "▾" : "▸";
        }

        /// <summary>
        /// 프로그램 재시작 버튼. 받지 않은 항목이 있으면 닫기와 같은 종료 확인(F8): 아니요 → 중단, 예 → 큐 전체 중지 후 진행 중인 yt-dlp 가 끝나면 재시작
        /// </summary>
        private async void pgRestart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule?.FileName ?? "";
                if (string.IsNullOrWhiteSpace(exePath))
                {
                    MessageBox.Show(Loc.T("Message_ExePathNotFound"), Loc.T("Dialog_Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                bool stopped = !_skipExitConfirm && _services.Queue.HasUnfinished;
                if (stopped)
                {
                    if (!ConfirmExit())
                        return;
                    await WaitStopForExitAsync(_services.Queue.StopAllAsync());
                }
                Trace.TraceInformation($"app_restart queue_stopped={stopped}");

                Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    UseShellExecute = true
                });

                // 확인은 위에서 받았다 → Shutdown 이 부르는 Window_Closing 에서 다시 묻지 않는다(중지된 항목은 '일시 중지됨'으로 남음)
                _skipExitConfirm = true;
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                MessageBox.Show(Loc.T("Message_RestartFailed", ex.Message), Loc.T("Dialog_Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
