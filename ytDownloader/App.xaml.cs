using System.Configuration;
using System.Data;
using System.Diagnostics;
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

            // 스케줄러 모드 확인 (헤드리스 모드)
            bool isScheduledMode = e.Args != null && e.Args.Length > 0 && e.Args[0] == "--scheduled";

            // MainWindow 생성 및 표시 (명령줄 인수 전달)
            var mainWindow = new MainWindow(e.Args ?? Array.Empty<string>());

            if (isScheduledMode)
            {
                // 헤드리스 모드: 창을 숨김 상태로 시작
                mainWindow.WindowState = WindowState.Minimized;
                mainWindow.ShowInTaskbar = false;
                mainWindow.Visibility = Visibility.Hidden;
            }

            mainWindow.Show();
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
