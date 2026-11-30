using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Runtime.Versioning;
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
        // 배너(F8, design D6): 원인 연결(Show/Clear)은 여기, 표시·버튼 동작은 bannerHost
        private readonly BannerService _banners = new();

        /// <summary>
        /// 시작 업데이트 확인(F7, design D6): UpdateChecker 가 첫 실행 도구 설치 → 도구 24시간 확인 → 앱 새 버전 확인. 자동 업데이트는 하지 않는다.
        /// 결과와 큐 실패 사유를 배너로 잇는다(F8): 도구 미설치(확인 결과 NotInstalled·YtDlpMissing/FfmpegMissing 실패), 앱 새 버전, 저장 폴더 쓰기 불가(시작 검사·FolderNotWritable 실패·추가 거부)
        /// </summary>
        private void StartUpdateCheck()
        {
            UpdateChecker checker = _services.Updates;
            bannerHost.Initialize(_services, _banners);
            bannerHost.FolderChangeRequested += OnBannerFolderChanged;
            // [업데이트]는 자기 확인을 이미 받았고 Application.Shutdown 은 닫기 취소를 무시하므로 종료 확인을 건너뛴다(F8)
            bannerHost.ShuttingDownForUpdate += () => _skipExitConfirm = true;
            checker.ToolsChecked += () => ShowMissingTools(new[] { ("yt-dlp", checker.YtDlp), ("ffmpeg", checker.Ffmpeg) }
                .Where(t => t.Item2?.Current is { Version: null, Failed: false }).Select(t => t.Item1));
            checker.AppUpdateFound += result => _banners.Show(BannerKind.AppUpdate, result);
            _services.Queue.ItemFinished += ShowFailureBanner;
            // 다음 실행에도 원인이 남아 있으면 다시 뜬다(F8): 시작 시 저장 폴더 검사(원인은 FolderProbe 경고 로그)
            string folder = optionsEditor.GetOptions().SavePath;
            if (!FolderProbe.CanWrite(folder, "startup"))
                _banners.Show(BannerKind.FolderNotWritable, folder);
            // 종단(시작 흐름 경계): 예상 못 한 예외는 앱을 멈추지 않고 스택과 함께 로그로만
            _ = checker.RunAsync().ContinueWith(t => Trace.TraceError($"update_run_failed error={t.Exception}"), TaskContinuationOptions.OnlyOnFaulted);
        }

        /// <summary>F2→F8: 도구 없음 실패 → 도구 배너에 그 도구 추가, 저장 폴더 쓰기 불가 실패 → 그 항목의 폴더로 폴더 배너</summary>
        private void ShowFailureBanner(QueueItem item, DownloadResult result)
        {
            string? tool = result.Reason switch
            {
                DownloadFailureReason.YtDlpMissing => "yt-dlp",
                DownloadFailureReason.FfmpegMissing => "ffmpeg",
                _ => null,
            };
            if (tool != null)
                ShowMissingTools((_banners.Current(BannerKind.ToolMissing)?.Args ?? Array.Empty<object>()).Cast<string>().Append(tool));
            else if (result.Reason == DownloadFailureReason.FolderNotWritable)
                _banners.Show(BannerKind.FolderNotWritable, item.Options.SavePath);
        }

        /// <summary>없는 도구 목록(이름순, 같은 원인 비교가 순서에 흔들리지 않게)으로 도구 배너. 비었으면 Clear</summary>
        private void ShowMissingTools(IEnumerable<string> tools)
        {
            object[] names = tools.Distinct().Order(StringComparer.Ordinal).Cast<object>().ToArray();
            if (names.Length == 0)
                _banners.Clear(BannerKind.ToolMissing);
            else
                _banners.Show(BannerKind.ToolMissing, names);
        }

        /// <summary>
        /// [폴더 바꾸기](F8): 설정 기본 저장 폴더를 새 폴더로 바꿔 저장(실패면 이번 실행만, F6 과 같은 문구)하고 Options 의 저장 폴더에 바로 반영한다. 큐의 대기·실패·건너뜀 항목 중 문제 폴더를 쓰던 항목도 새 폴더로.
        /// 설정 객체는 설정 창과 공유하는 _currentSettings
        /// </summary>
        private void OnBannerFolderChanged(string oldFolder, string newFolder)
        {
            _currentSettings.SavePath = newFolder;
            try
            {
                _settingsService.SaveSettings(_currentSettings);
            }
            catch (Exception ex)
            {
                // 복구(작업 단위 경계, GeneralTab 과 같은 방식): 값은 이번 실행에만 적용(F6)
                Trace.TraceWarning($"settings_save_failed source=banner error={ex}");
                txtStatusBar.Text = Loc.T("Settings_SaveFailed");
            }
            _defaults.SavePath = newFolder;
            DownloadOptions options = optionsEditor.GetOptions();
            options.SavePath = newFolder;
            optionsEditor.Load(options);
            int moved = _services.Queue.ChangeSavePath(oldFolder, newFolder);
            Trace.TraceInformation($"banner_folder_applied queue_items={moved}");
        }
    }
}
