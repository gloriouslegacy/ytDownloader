using System.Globalization;
using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ytDownloader.Models;

namespace ytDownloader.Views
{
    /// <summary>
    /// 다운로드 옵션 편집(F4): 메인 창 Options(이번 옵션)와 설정 창 기본값 탭이 같이 쓴다(design D9).
    /// 스스로 저장하지 않는다 — Load 로 받고 GetOptions 로 복사본을 내준다. 저장 여부는 쓰는 쪽이 정한다(design D4)
    /// </summary>
    public partial class DownloadOptionsEditor : UserControl
    {
        private const int MaxDownloadsLimit = 9999;

        // Load 로 받은 값의 복사본. 편집 칸이 없는 필드(Url·IsChannelMode)와 칸에 없는 값은 이 값 그대로 내준다
        private DownloadOptions _loaded = new();

        // 빨간 테두리 = WPF 기본 Validation.ErrorTemplate(테마 색 키 없이). MarkInvalid 에 바인딩 식이 필요해 Tag 에 빈 바인딩을 둔다
        private readonly BindingExpressionBase _maxDownloadsBinding;

        public DownloadOptionsEditor()
        {
            InitializeComponent();
            // 포맷 콤보: 프리셋 표(design D10)로 채우고 SelectedValue = VideoFormat 으로 묶는다
            cmbFormat.ItemsSource = FormatPreset.All.Select(p =>
            {
                var item = new ComboBoxItem { Tag = p.Id };
                item.SetResourceReference(ContentProperty, p.ResourceKey);
                return item;
            }).ToList();
            _maxDownloadsBinding = txtMaxDownloads.SetBinding(TagProperty, new Binding());
        }

        /// <summary>최대 N 칸이 0~9999 정수인가(F4). false 면 쓰는 쪽이 추가(Add to Queue)·저장을 막는다</summary>
        public bool IsValid { get; private set; } = true;

        /// <summary>IsValid 가 바뀜</summary>
        public event EventHandler? IsValidChanged;

        /// <summary>저장 폴더 칸 표시(메인 Options = true 기본, 설정 창 기본값 탭 = false: 일반 탭에서 편집, design D4)</summary>
        public bool ShowSavePath
        {
            get => pnlSavePath.Visibility == Visibility.Visible;
            set => lblSavePath.Visibility = pnlSavePath.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }

        /// <summary>칸을 options 로 채운다. 자막 형식 ass 등 srt·vtt 밖 값은 srt 로 읽는다(F4)</summary>
        public void Load(DownloadOptions options)
        {
            _loaded = options.Clone();
            cmbFormat.SelectedValue = options.Format;
            txtSavePath.Text = options.SavePath;
            chkSubtitle.IsChecked = options.DownloadSubtitle;
            cmbSubtitleLang.SelectedItem = options.SubtitleLang;
            cmbSubtitleFormat.SelectedItem = options.SubtitleFormat == "vtt" ? "vtt" : "srt";
            chkThumbnail.IsChecked = options.SaveThumbnail;
            chkStructuredFolders.IsChecked = options.UseStructuredFolder;
            txtMaxDownloads.Text = options.MaxDownloads.ToString(CultureInfo.InvariantCulture);
            chkSingleVideo.IsChecked = options.SingleVideoOnly;
        }

        /// <summary>지금 칸 값의 복사본. 최대 N 이 잘못됐으면(IsValid = false) 그 칸만 Load 값 그대로</summary>
        public DownloadOptions GetOptions()
        {
            DownloadOptions o = _loaded.Clone();
            if (cmbFormat.SelectedValue is VideoFormat format) o.Format = format;
            o.SavePath = txtSavePath.Text;
            o.DownloadSubtitle = chkSubtitle.IsChecked == true;
            o.SubtitleLang = cmbSubtitleLang.SelectedItem as string ?? o.SubtitleLang;
            o.SubtitleFormat = cmbSubtitleFormat.SelectedItem as string ?? o.SubtitleFormat;
            o.SaveThumbnail = chkThumbnail.IsChecked == true;
            o.UseStructuredFolder = chkStructuredFolders.IsChecked == true;
            if (TryParseMaxDownloads(txtMaxDownloads.Text, out int max)) o.MaxDownloads = max;
            o.SingleVideoOnly = chkSingleVideo.IsChecked == true;
            return o;
        }

        /// <summary>숫자만(부호·공백·소수점 없음), 0~9999</summary>
        private static bool TryParseMaxDownloads(string text, out int value) =>
            int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value) && value <= MaxDownloadsLimit;

        private void txtMaxDownloads_TextChanged(object sender, TextChangedEventArgs e)
        {
            bool valid = TryParseMaxDownloads(txtMaxDownloads.Text, out _);
            if (valid == IsValid) return;
            IsValid = valid;
            if (valid)
                Validation.ClearInvalid(_maxDownloadsBinding);
            else
                Validation.MarkInvalid(_maxDownloadsBinding, new ValidationError(new ExceptionValidationRule(), _maxDownloadsBinding));
            IsValidChanged?.Invoke(this, EventArgs.Empty);
        }

        /// <summary>저장 폴더 찾기. 폴더 생성·쓰기 검사는 추가할 때(F4)</summary>
        [SupportedOSPlatform("windows")]
        private void btnBrowse_Click(object sender, RoutedEventArgs e)
        {
            using var dialog = new System.Windows.Forms.FolderBrowserDialog();
            if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                txtSavePath.Text = dialog.SelectedPath;
        }
    }
}
