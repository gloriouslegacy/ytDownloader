using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Navigation;
using ytDownloader.Localization;

namespace ytDownloader.Views.Settings
{
    /// <summary>
    /// 설정 창 정보 탭(F6): 버전·링크(GitHub 저장소·릴리스 노트·문제 신고). 부모가 Initialize 로 오류 표시 함수를 넘긴다(design D1)
    /// </summary>
    public partial class AboutView : UserControl
    {
        private static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version?.ToString(3) ?? "?";

        private Action<string> _showError = _ => { };

        public AboutView()
        {
            InitializeComponent();
        }

        internal void Initialize(Action<string> showError) => _showError = showError;

        /// <summary>탭을 열 때마다 다시 채운다 — 설정 창이 열린 채 언어가 바뀌어도 현재 언어로(F6)</summary>
        private void AboutView_Loaded(object sender, RoutedEventArgs e) =>
            txtVersion.Text = Loc.T("Settings_About_Version", Version);

        /// <summary>보안: https 주소만 셸로 연다(XAML 의 고정 주소)</summary>
        private void Link_RequestNavigate(object sender, RequestNavigateEventArgs e)
        {
            e.Handled = true;
            if (e.Uri.Scheme != Uri.UriSchemeHttps)
            {
                Trace.TraceWarning($"about_link_rejected scheme={e.Uri.Scheme}");
                return;
            }
            try
            {
                using Process? process = Process.Start(new ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true });
                Trace.TraceInformation($"about_link_open url={e.Uri.AbsoluteUri}");
            }
            catch (Win32Exception ex)
            {
                // 복구(UI 경계): 브라우저를 못 열어도 앱은 계속. 사용자에게는 짧은 문구만, 스택은 Trace
                Trace.TraceWarning($"about_link_failed url={e.Uri.AbsoluteUri} error={ex}");
                _showError(Loc.T("Dialog_Error"));
            }
        }
    }
}
