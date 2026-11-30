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
        /// 도구 및 앱 업데이트 순차 실행
        /// </summary>
        private async Task UpdateToolsAndAppSequentiallyAsync()
        {
            await Task.Run(async () =>
            {
                await _toolUpdateService.UpdateAllToolsAsync();
                await CheckForUpdateAsync();
            });
        }

        /// <summary>
        /// 앱 업데이트 확인
        /// </summary>
        private async Task CheckForUpdateAsync()
        {
            var updateInfo = await _appUpdateService.CheckForUpdateAsync();

            if (updateInfo != null && updateInfo.UpdateAvailable)
            {
                await Dispatcher.InvokeAsync(async () =>
                {
                    string preMsg = Loc.T(updateInfo.IsPrerelease ? "Label_PreRelease" : "Label_StableRelease");
                    if (MessageBox.Show(
                        Loc.T("Message_UpdateAvailable", preMsg, updateInfo.LatestVersion),
                        Loc.T("Dialog_UpdateCheck"),
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question) == MessageBoxResult.Yes)
                    {
                        bool success = await _appUpdateService.RunUpdateAsync(updateInfo);
                        if (success)
                        {
                            Application.Current.Shutdown();
                        }
                        else
                        {
                            MessageBox.Show(Loc.T("Message_UpdateFailed"), Loc.T("Dialog_Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                        }
                    }
                });
            }
        }
    }
}
