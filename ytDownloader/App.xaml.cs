using System.Configuration;
using System.Data;
using System.Diagnostics;
using System.IO;
using System.Windows;
using ytDownloader.Services;

namespace ytDownloader
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            // 설정 로드 및 테마/언어 적용
            var settingsService = new SettingsService();
            var settings = settingsService.LoadSettings();

            // 저장된 테마 적용 (실패 시 App.xaml 기본 다크 테마 유지)
            try
            {
                ApplyTheme(settings.Theme);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"theme_apply_failed theme={settings.Theme} error={ex}");
            }

            // 저장된 언어 적용 (실패 시 언어 사전이 빠졌으면 한국어 로드 시도)
            try
            {
                ApplyLanguage(settings.Language);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"language_apply_failed language={settings.Language} error={ex}");
                if (FindDictionary("Korean.xaml", "English.xaml") == null)
                {
                    try
                    {
                        ApplyLanguage("ko");
                    }
                    catch (Exception fallbackEx)
                    {
                        Trace.TraceWarning($"language_fallback_failed language=ko error={fallbackEx}");
                    }
                }
            }

            SetWorkingDirectoryToExe();

            // 예약 모드(작업 스케줄러가 `--scheduled <taskName>` 으로 실행, design D7): 창 없이 ScheduledRun 만 돌고 끝나면 앱을 종료한다
            if (e.Args.Length > 0 && e.Args[0] == "--scheduled")
            {
                _ = ScheduledRun.RunAsync(e.Args.Length > 1 ? e.Args[1] : null);
                return;
            }

            new MainWindow().Show();
        }

        /// <summary>
        /// 작업 디렉터리를 실행 파일 폴더로(작업 스케줄러 실행 시 System32 에서 시작한다). 실패하면 원래 디렉터리로 계속한다
        /// </summary>
        private static void SetWorkingDirectoryToExe()
        {
            try
            {
                string? exeDir = Path.GetDirectoryName(Environment.ProcessPath);
                if (!string.IsNullOrWhiteSpace(exeDir))
                    Directory.SetCurrentDirectory(exeDir);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Trace.TraceWarning($"working_directory_set_failed error={ex}");
            }
        }

        /// <summary>
        /// 테마 리소스 사전 교체. 실패는 호출자가 처리한다(MainWindow 도 이것을 호출)
        /// </summary>
        internal void ApplyTheme(string theme)
        {
            var existingTheme = FindDictionary("LightTheme.xaml", "DarkTheme.xaml");
            if (existingTheme != null)
            {
                Resources.MergedDictionaries.Remove(existingTheme);
            }

            string themeFile = theme == "Light" ? "Themes/LightTheme.xaml" : "Themes/DarkTheme.xaml";

            // 테마는 맨 앞에 삽입하여 우선순위 보장
            Resources.MergedDictionaries.Insert(0, new ResourceDictionary { Source = new Uri(themeFile, UriKind.Relative) });
        }

        /// <summary>
        /// 언어 리소스 사전 교체. 실패는 호출자가 처리한다(MainWindow 도 이것을 호출)
        /// </summary>
        internal void ApplyLanguage(string language)
        {
            var existingLanguage = FindDictionary("Korean.xaml", "English.xaml");
            if (existingLanguage != null)
            {
                Resources.MergedDictionaries.Remove(existingLanguage);
            }

            string languageFile = language == "en" ? "Resources/English.xaml" : "Resources/Korean.xaml";
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(languageFile, UriKind.Relative) });
        }

        private ResourceDictionary? FindDictionary(string fileA, string fileB) =>
            Resources.MergedDictionaries.FirstOrDefault(d =>
                d.Source != null && (d.Source.OriginalString.Contains(fileA) || d.Source.OriginalString.Contains(fileB)));
    }
}
