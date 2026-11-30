using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;
using ytDownloader.Localization;
using ytDownloader.Models;
using ytDownloader.Services;

namespace ytDownloader
{
    /// <summary>
    /// 설정 창(F6): 일반·다운로드 기본값·도구(9단계)·정보 탭, 버튼은 '닫기' 하나. 값은 바꾸는 즉시 저장하고 SettingsChanged 를 낸다(design D4).
    /// 단일 인스턴스·Owner 는 호출부 책임
    /// </summary>
    public partial class SettingsWindow : Window
    {
        private readonly SettingsService _settings;
        private readonly AppSettings _current;

        // 마지막으로 반영한 기본값. 이것과 같으면 저장·이벤트를 건너뛴다 — 포커스 이동만으로 메인 Options 를 덮지 않게(Q-C).
        // null = Load 중(그동안 오는 편집기 이벤트 무시)
        private DownloadOptions? _appliedDefaults;

        /// <summary>설정 값이 바뀜(저장 실패여도 이번 실행 값으로 냄, F6). 인자는 생성자에 받은 AppSettings 그 객체</summary>
        public event EventHandler<AppSettings>? SettingsChanged;

        public SettingsWindow(SettingsService settings, AppSettings current)
        {
            InitializeComponent();
            _settings = settings;
            _current = current;

            generalTab.Initialize(settings, current, ShowStatus);
            generalTab.Changed += (_, _) => SettingsChanged?.Invoke(this, _current);
            aboutView.Initialize(ShowStatus);

            defaultsEditor.Load(DownloadOptions.FromAppSettings(current, string.Empty));
            _appliedDefaults = defaultsEditor.GetOptions();
        }

        /// <summary>도구 탭(F7)까지 연결하는 생성자: 도구 상태·큐·설치는 AppServices 에서 받는다</summary>
        internal SettingsWindow(AppServices services, AppSettings current) : this(services.Settings, current)
        {
            toolsTab.Initialize(services, ShowStatus);
        }

        /// <summary>정보 탭을 연 채로 보여 줄 때(메뉴 '정보', design 5-1)</summary>
        public void SelectAboutTab() => tabs.SelectedItem = aboutTab;

        private void ShowStatus(string message) => txtStatus.Text = message;

        private void Defaults_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) Defaults_Changed(sender, e);
        }

        /// <summary>기본값 탭 값 변경(체크·콤보 즉시, 텍스트는 포커스 잃음·Enter). 최대 N 이 잘못됐으면 저장하지 않는다(F4)</summary>
        private void Defaults_Changed(object sender, RoutedEventArgs e)
        {
            if (_appliedDefaults is null || !defaultsEditor.IsValid) return;
            DownloadOptions o = defaultsEditor.GetOptions();
            if (SameDefaults(o, _appliedDefaults)) return;
            _appliedDefaults = o;

            _current.Format = o.Format;
            _current.DownloadSubtitle = o.DownloadSubtitle;
            _current.SubtitleLang = o.SubtitleLang;
            _current.SubtitleFormat = o.SubtitleFormat;
            _current.SaveThumbnail = o.SaveThumbnail;
            _current.UseStructuredFolder = o.UseStructuredFolder;
            _current.MaxDownloads = o.MaxDownloads;
            _current.SingleVideoOnly = o.SingleVideoOnly;

            try
            {
                _settings.SaveSettings(_current);
                Trace.TraceInformation("settings_defaults_changed saved=true");
                ShowStatus(string.Empty);
            }
            catch (Exception ex)
            {
                // 복구(작업 단위 경계, GeneralTab 과 같은 방식): 값은 이번 실행에만 적용(F6)
                Trace.TraceWarning($"settings_save_failed source=defaults_tab error={ex}");
                ShowStatus(Loc.T("Settings_SaveFailed"));
            }
            SettingsChanged?.Invoke(this, _current);
        }

        /// <summary>기본값 탭이 편집하는 필드만 비교(저장 폴더·URL 은 이 탭 밖)</summary>
        private static bool SameDefaults(DownloadOptions a, DownloadOptions b) =>
            a.Format == b.Format && a.DownloadSubtitle == b.DownloadSubtitle && a.SubtitleLang == b.SubtitleLang
            && a.SubtitleFormat == b.SubtitleFormat && a.SaveThumbnail == b.SaveThumbnail
            && a.UseStructuredFolder == b.UseStructuredFolder && a.MaxDownloads == b.MaxDownloads
            && a.SingleVideoOnly == b.SingleVideoOnly;

        /// <summary>Esc·X 로 닫히면 텍스트 칸의 포커스 잃음이 오지 않는다 → 편집 중인 값을 한 번 반영(F6 즉시 저장)</summary>
        protected override void OnClosing(CancelEventArgs e)
        {
            generalTab.CommitPending();
            Defaults_Changed(this, new RoutedEventArgs());
            base.OnClosing(e);
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
