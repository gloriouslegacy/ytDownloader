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
        // ===== 메뉴 이벤트 핸들러 =====

        /// <summary>
        /// 메뉴: 종료
        /// </summary>
        private void MenuExit_Click(object sender, RoutedEventArgs e)
        {
            Application.Current.Shutdown();
        }

        /// <summary>
        /// 메뉴: GitHub 릴리스
        /// </summary>
        private void MenuGitHub_Click(object sender, RoutedEventArgs e)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://github.com/gloriouslegacy/ytDownloader/releases",
                UseShellExecute = true
            });
        }

        /// <summary>
        /// 메뉴: yt-dlp 릴리스
        /// </summary>
        private void MenuYtDlp_Click(object sender, RoutedEventArgs e)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://github.com/yt-dlp/yt-dlp/releases",
                UseShellExecute = true
            });
        }

        /// <summary>
        /// 메뉴: BtbN 릴리스
        /// </summary>
        private void MenuBtbN_Click(object sender, RoutedEventArgs e)
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = "https://github.com/BtbN/FFmpeg-Builds/releases",
                UseShellExecute = true
            });
        }

        /// <summary>
        /// 메뉴: 정보
        /// </summary>
        private void MenuAbout_Click(object sender, RoutedEventArgs e)
        {
            string version = Assembly.GetExecutingAssembly()
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?
                .InformationalVersion ?? "0.0.0";

            // '+' 뒤 빌드 메타데이터 제거
            int plusIdx = version.IndexOf('+');
            if (plusIdx >= 0)
                version = version.Substring(0, plusIdx);

            MessageBox.Show(
                $"ytDownloader v{version}\n\n" +
                $"© gloriouslegacy\n" +
                $"https://github.com/gloriouslegacy/ytDownloader",
                Loc.T("Dialog_About"),
                MessageBoxButton.OK,
                MessageBoxImage.Information
            );
        }

        /// <summary>
        /// 메뉴: 테마 전환
        /// </summary>
        private void MenuTheme_Click(object sender, RoutedEventArgs e)
        {
            // 현재 테마 토글
            string newTheme = _currentSettings.Theme == "Dark" ? "Light" : "Dark";
            _currentSettings.Theme = newTheme;
            _settingsService.SaveSettings(_currentSettings);

            // 테마 적용
            ApplyTheme(newTheme);

            AppendOutput($"✅ 테마 변경: {newTheme}");
        }

        /// <summary>
        /// 메뉴: 언어 전환
        /// </summary>
        private void MenuLanguage_Click(object sender, RoutedEventArgs e)
        {
            // 현재 언어 토글
            string newLanguage = _currentSettings.Language == "ko" ? "en" : "ko";
            _currentSettings.Language = newLanguage;
            _settingsService.SaveSettings(_currentSettings);

            // 언어 적용
            ApplyLanguage(newLanguage);

            string languageName = newLanguage == "ko" ? "한국어" : "English";
            AppendOutput($"✅ 언어 변경: {languageName}");

            MessageBox.Show(Loc.T("Message_LanguageChanged", languageName), Loc.T("Dialog_LanguageChanged"), MessageBoxButton.OK, MessageBoxImage.Information);
        }

        /// <summary>
        /// 언어 적용 (사전 교체는 App, 실패는 로그창에 표시)
        /// </summary>
        private void ApplyLanguage(string language)
        {
            try
            {
                ((App)Application.Current).ApplyLanguage(language);
            }
            catch (Exception ex)
            {
                AppendOutput($"❌ 언어 적용 오류: {ex.Message}");
            }
        }

        /// <summary>
        /// 메뉴: 로그 저장
        /// </summary>
        private async void MenuSaveLog_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
                string logFileName = $"ytDownloader_log_{timestamp}.txt";
                string logPath = Path.Combine(_currentSettings.SavePath, logFileName);

                await File.WriteAllTextAsync(logPath, txtOutput.Text);

                MessageBox.Show(
                    Loc.T("Message_LogSaved", logPath),
                    Loc.T("Dialog_SaveLog"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Information
                );

                AppendOutput($"✅ 로그 저장: {logPath}");
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    Loc.T("Message_LogSaveFailed", ex.Message),
                    Loc.T("Dialog_Error"),
                    MessageBoxButton.OK,
                    MessageBoxImage.Error
                );
            }
        }

        /// <summary>
        /// 테마 적용 (사전 교체는 App, 창 배경·전경색 갱신과 실패 표시는 여기)
        /// </summary>
        private void ApplyTheme(string theme)
        {
            try
            {
                ((App)Application.Current).ApplyTheme(theme);

                // Window 배경색 적용
                if (Application.Current.Resources["WindowBackgroundBrush"] is System.Windows.Media.SolidColorBrush windowBrush)
                {
                    this.Background = windowBrush;
                }

                // Foreground 색상 적용
                if (Application.Current.Resources["PrimaryTextBrush"] is System.Windows.Media.SolidColorBrush textBrush)
                {
                    this.Foreground = textBrush;
                }
            }
            catch (Exception ex)
            {
                AppendOutput($"❌ 테마 적용 오류: {ex.Message}");
            }
        }

        /// <summary>
        /// 키보드 단축키 설정
        /// </summary>
        private void SetupKeyboardShortcuts()
        {
            // Ctrl+T: 테마 전환
            var themeGesture = new KeyGesture(Key.T, ModifierKeys.Control);
            var themeBinding = new KeyBinding(new RelayCommand(() => MenuTheme_Click(this, new RoutedEventArgs())), themeGesture);
            this.InputBindings.Add(themeBinding);

            // Ctrl+L: 언어 전환
            var languageGesture = new KeyGesture(Key.L, ModifierKeys.Control);
            var languageBinding = new KeyBinding(new RelayCommand(() => MenuLanguage_Click(this, new RoutedEventArgs())), languageGesture);
            this.InputBindings.Add(languageBinding);

            // Ctrl+S: 로그 저장
            var saveLogGesture = new KeyGesture(Key.S, ModifierKeys.Control);
            var saveLogBinding = new KeyBinding(new RelayCommand(() => MenuSaveLog_Click(this, new RoutedEventArgs())), saveLogGesture);
            this.InputBindings.Add(saveLogBinding);

            // F5: URL 다운로드
            var downloadGesture = new KeyGesture(Key.F5);
            var downloadBinding = new KeyBinding(new RelayCommand(() => btnDownload_Click(this, new RoutedEventArgs())), downloadGesture);
            this.InputBindings.Add(downloadBinding);
        }
    }
}
