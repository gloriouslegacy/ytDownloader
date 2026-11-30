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
        /// 자동 실행 모드 (스케줄러에서 실행 시)
        /// </summary>
        private async void AutoExecuteScheduledDownloads()
        {
            await Task.Delay(2000); // 초기화 대기

            AppendOutput($"🤖 자동 실행 모드 시작 - 작업 디렉토리: {Directory.GetCurrentDirectory()}");

            // 스케줄러 설정 로드
            SchedulerSettings? schedulerSettings = null;
            if (!string.IsNullOrWhiteSpace(_scheduledTaskName))
            {
                schedulerSettings = _settingsService.LoadSchedulerSettings(_scheduledTaskName);
                if (schedulerSettings != null)
                {
                    AppendOutput($"📋 스케줄러 설정 로드 완료: {_scheduledTaskName}");
                    AppendOutput($"📂 저장 경로: {schedulerSettings.SavePath}");
                    AppendOutput($"🎬 포맷: {schedulerSettings.Format}");
                }
                else
                {
                    AppendOutput($"❌ 스케줄러 설정을 찾을 수 없습니다: {_scheduledTaskName}");
                    AppendOutput($"⚠️ 자동 예약은 스케줄러 설정이 필수입니다. 프로그램을 종료합니다.");
                    await SaveScheduledLog();
                    await Task.Delay(3000);
                    Application.Current.Shutdown();
                    return;
                }
            }
            else
            {
                AppendOutput($"❌ 스케줄러 작업 이름이 전달되지 않았습니다.");
                AppendOutput($"⚠️ 자동 예약 실행을 위한 필수 정보가 없습니다. 프로그램을 종료합니다.");
                await SaveScheduledLog();
                await Task.Delay(3000);
                Application.Current.Shutdown();
                return;
            }

            try
            {
                // schedulerSettings.ChannelUrl이 비어있으면 모든 예약 채널 다운로드
                // schedulerSettings.ChannelUrl이 있으면 해당 채널만 다운로드
                if (!string.IsNullOrWhiteSpace(schedulerSettings.ChannelUrl))
                {
                    // 특정 채널만 다운로드
                    AppendOutput($"📥 지정된 채널 다운로드 시작: {schedulerSettings.ChannelUrl}");
                    var options = DownloadOptions.FromSchedulerSettings(schedulerSettings, schedulerSettings.ChannelUrl, isChannelMode: true);
                    await _downloadService.StartDownloadAsync(options);
                    AppendOutput($"✅ 채널 다운로드 완료: {schedulerSettings.ChannelUrl}");
                }
                else
                {
                    // 모든 예약 채널 다운로드
                    if (_currentSettings.ScheduledChannels.Count == 0)
                    {
                        AppendOutput("⚠️ 예약된 채널이 없습니다. 프로그램을 종료합니다.");
                        await SaveScheduledLog();
                        await Task.Delay(3000);
                        Application.Current.Shutdown();
                        return;
                    }

                    AppendOutput($"🤖 자동 실행 모드: {_currentSettings.ScheduledChannels.Count}개 채널 다운로드 시작...");

                    foreach (var channel in _currentSettings.ScheduledChannels)
                    {
                        AppendOutput($"📥 채널 다운로드 시작: {channel.Name ?? channel.Url}");
                        var options = DownloadOptions.FromSchedulerSettings(schedulerSettings, channel.Url, isChannelMode: true);
                        await _downloadService.StartDownloadAsync(options);
                        AppendOutput($"✅ 채널 다운로드 완료: {channel.Name ?? channel.Url}");
                    }
                }

                AppendOutput("✅ 모든 예약 다운로드 완료. 5초 후 프로그램을 종료합니다.");
            }
            catch (Exception ex)
            {
                AppendOutput($"❌ 예약 다운로드 중 오류 발생: {ex.Message}");
                AppendOutput($"❌ 스택 추적: {ex.StackTrace}");
            }

            await SaveScheduledLog();
            await Task.Delay(5000);
            Application.Current.Shutdown();
        }

        /// <summary>
        /// 스케줄러 모드 로그를 파일로 저장
        /// </summary>
        private async Task SaveScheduledLog()
        {
            try
            {
                string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string logFileName = $"ytDownloader_scheduled_log_{timestamp}.txt";

                // 스케줄러 설정에서 지정한 저장 경로 사용
                string savePath = _currentSettings.SavePath; // 기본값
                if (!string.IsNullOrWhiteSpace(_scheduledTaskName))
                {
                    var schedulerSettings = _settingsService.LoadSchedulerSettings(_scheduledTaskName);
                    if (schedulerSettings != null && !string.IsNullOrWhiteSpace(schedulerSettings.SavePath))
                    {
                        savePath = schedulerSettings.SavePath;
                    }
                }

                string logPath = Path.Combine(savePath, logFileName);

                await Dispatcher.InvokeAsync(async () =>
                {
                    await File.WriteAllTextAsync(logPath, queueView.Log.Text);
                    AppendOutput($"📝 로그 저장: {logPath}");
                });
            }
            catch (Exception ex)
            {
                AppendOutput($"❌ 로그 저장 실패: {ex.Message}");
            }
        }
    }
}
