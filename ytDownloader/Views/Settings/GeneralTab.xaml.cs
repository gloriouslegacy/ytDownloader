using System.Diagnostics;
using System.IO;
using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using ytDownloader.Localization;
using ytDownloader.Models;
using ytDownloader.Services;

namespace ytDownloader.Views.Settings
{
    /// <summary>
    /// 설정 창 일반 탭(F6): 언어·테마·알림·기본 저장 폴더. 값을 바꾸면 바로 저장하고(design D4) 언어·테마는 App 에 적용한다.
    /// 저장 실패 → 메모리 값만 적용 + "설정을 저장하지 못했습니다"
    /// </summary>
    public partial class GeneralTab : UserControl
    {
        private SettingsService? _settings;
        private AppSettings? _current;
        private Action<string>? _showError;

        public GeneralTab()
        {
            InitializeComponent();
        }

        /// <summary>값 저장(실패해도 메모리 값은 바뀜) 뒤 발생</summary>
        public event EventHandler? Changed;

        /// <summary>현재 설정으로 칸을 채운다. current 는 직접 고쳐 저장한다(쓰는 쪽과 같은 인스턴스)</summary>
        internal void Initialize(SettingsService settings, AppSettings current, Action<string> showError)
        {
            _settings = settings;
            _current = current;
            _showError = showError;

            cmbLanguage.SelectedIndex = current.Language == "en" ? 1 : 0;
            (current.Theme switch { "System" => rbThemeSystem, "Light" => rbThemeLight, _ => rbThemeDark }).IsChecked = true;
            chkNotify.IsChecked = current.EnableNotification;
            txtSavePath.Text = current.SavePath;
        }

        private static App CurrentApp => (App)Application.Current;

        private void cmbLanguage_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_current == null || cmbLanguage.SelectedItem is not ComboBoxItem { Tag: string language } || language == _current.Language)
                return;
            _current.Language = language;
            Commit(() => CurrentApp.ApplyLanguage(language));
        }

        private void rbTheme_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null || sender is not RadioButton { Tag: string theme } || theme == _current.Theme)
                return;
            _current.Theme = theme;
            Commit(() => CurrentApp.ApplyTheme(theme));
        }

        private void chkNotify_Click(object sender, RoutedEventArgs e)
        {
            if (_current == null)
                return;
            _current.EnableNotification = chkNotify.IsChecked == true;
            Commit();
        }

        [SupportedOSPlatform("windows")]
        private void btnBrowse_Click(object sender, RoutedEventArgs e)
        {
            using var dialog = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = _current?.SavePath ?? string.Empty };
            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                SetSavePath(dialog.SelectedPath);
        }

        private void txtSavePath_LostFocus(object sender, RoutedEventArgs e) => SetSavePath(txtSavePath.Text.Trim());

        private void txtSavePath_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
                SetSavePath(txtSavePath.Text.Trim());
        }

        /// <summary>창이 닫힘(Esc·X) → 포커스 잃음 없이 닫혀도 편집 중인 저장 폴더 칸을 한 번 반영</summary>
        internal void CommitPending() => SetSavePath(txtSavePath.Text.Trim());

        /// <summary>장치 경로(\\?\·\\.\·\??\, / 구분자 포함). UNC(\\server\share)는 NAS 용으로 허용(메인 결정)</summary>
        private static bool IsDevicePath(string path)
        {
            string p = path.Replace('/', '\\');
            return p.StartsWith(@"\\?\", StringComparison.Ordinal) || p.StartsWith(@"\\.\", StringComparison.Ordinal)
                || p.StartsWith(@"\??\", StringComparison.Ordinal);
        }

        /// <summary>절대 경로(장치 경로 제외)이고 만들고 쓸 수 있어야 받는다(F6). 아니면 거부 + 이전 값으로 되돌림</summary>
        private void SetSavePath(string path)
        {
            if (_current == null || path == _current.SavePath)
                return;
            if (!Path.IsPathFullyQualified(path) || IsDevicePath(path)
                || !FolderProbe.CanWrite(path, $"settings_{Guid.NewGuid().ToString("N")[..8]}"))
            {
                // 되돌린 뒤 알림: 메시지 창으로 포커스가 옮겨 LostFocus 가 다시 와도 같은 값이라 무시된다
                txtSavePath.Text = _current.SavePath;
                _showError!(Loc.T("Settings_FolderNotWritable"));
                return;
            }
            _current.SavePath = path;
            txtSavePath.Text = path;
            Commit();
        }

        /// <summary>저장 → 적용 → Changed. 저장 실패는 알리고 적용은 계속한다(이번 실행만, F6)</summary>
        private void Commit(Action? apply = null)
        {
            try
            {
                _settings!.SaveSettings(_current!);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning($"settings_save_failed source=general_tab error={ex}");
                _showError!(Loc.T("Settings_SaveFailed"));
            }
            try
            {
                apply?.Invoke();
            }
            catch (Exception ex) when (ex is IOException or XamlParseException or InvalidOperationException)
            {
                // 복구: 테마·언어 사전 로드 실패(리소스 없음·XAML 오류). 저장된 값은 다음 실행에 다시 시도된다
                Trace.TraceWarning($"settings_apply_failed source=general_tab error={ex}");
                _showError!(Loc.T("Dialog_Error"));
            }
            Changed?.Invoke(this, EventArgs.Empty);
        }
    }
}
