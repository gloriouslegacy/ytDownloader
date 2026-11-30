using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using ytDownloader.Localization;
using ytDownloader.Models;
using ytDownloader.Services;

namespace ytDownloader.Views
{
    /// <summary>
    /// URL 입력(F1): 여러 줄 입력란·붙여넣기·드래그앤드롭·Add to Queue·추가 결과 문구
    /// </summary>
    public partial class InputPanel : UserControl
    {
        private QueueRunner _queue = null!;
        private Func<DownloadOptions?> _currentOptions = null!;
        private bool _optionsValid = true;

        public InputPanel()
        {
            InitializeComponent();
        }

        /// <summary>
        /// 큐와 이번 다운로드 옵션(F4) 공급자를 연결한다 (AppServices 도입 전 임시 주입). 옵션은 추가하는 순간 읽고 QueueRunner 가 항목마다 복사한다.
        /// 공급자가 null 을 내면(저장 폴더를 만들 수 없거나 쓸 수 없음) 추가하지 않는다
        /// </summary>
        internal void Initialize(QueueRunner queue, Func<DownloadOptions?> currentOptions)
        {
            _queue = queue;
            _currentOptions = currentOptions;
        }

        /// <summary>Options 편집기 값이 유효한가(F4 최대 N). false 면 Add to Queue 비활성</summary>
        internal void SetOptionsValid(bool valid)
        {
            _optionsValid = valid;
            UpdateAddEnabled();
        }

        /// <summary>
        /// 입력이 비면 버튼 비활성·안내 문구 표시(F1). UrlInput.Lines 가 빈 결과를 내는 경우와 같다(공백만 있는 입력)
        /// </summary>
        private void txtUrls_TextChanged(object sender, TextChangedEventArgs e)
        {
            UpdateAddEnabled();
            txtPlaceholder.Visibility = txtUrls.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        private void UpdateAddEnabled() => btnAdd.IsEnabled = _optionsValid && !string.IsNullOrWhiteSpace(txtUrls.Text);

        /// <summary>
        /// 유효한 줄마다 '대기' 항목 추가 → 추가·무효·중복 개수 문구, 입력란 비움(F1).
        /// 저장 폴더를 만들 수 없거나 쓸 수 없으면 추가하지 않고 문구만, 입력은 그대로 둔다(F4)
        /// </summary>
        private void btnAdd_Click(object sender, RoutedEventArgs e)
        {
            DownloadOptions? options = _currentOptions();
            if (options == null)
            {
                txtStatus.Text = Loc.T("Input_FolderRejected");
                return;
            }
            EnqueueResult r = _queue.Enqueue(UrlInput.Lines(txtUrls.Text), options, "manual");
            var parts = new List<string>();
            if (r.Added > 0) parts.Add(Loc.T("Input_Added", r.Added));
            if (r.Invalid > 0) parts.Add(Loc.T("Input_SkippedInvalid", r.Invalid));
            if (r.Duplicate > 0) parts.Add(Loc.T("Input_SkippedDuplicate", r.Duplicate));
            txtStatus.Text = string.Join(" ", parts);
            txtUrls.Clear();
        }

        /// <summary>
        /// 클립보드 텍스트를 입력란 끝에 새 줄로 붙인다. 클립보드가 다른 프로그램에 잠겨 있으면 실패 문구(복구)
        /// </summary>
        private void btnPaste_Click(object sender, RoutedEventArgs e)
        {
            string text;
            try
            {
                text = Clipboard.ContainsText() ? Clipboard.GetText() : string.Empty;
            }
            catch (ExternalException ex)
            {
                Trace.TraceWarning($"clipboard_read result=failed error={ex}");
                txtStatus.Text = Loc.T("Input_PasteFailed");
                return;
            }
            if (string.IsNullOrWhiteSpace(text))
            {
                txtStatus.Text = Loc.T("Input_PasteEmpty");
                return;
            }
            AppendLines(text);
        }

        /// <summary>
        /// 텍스트(링크 포함)만 복사 끌기 허용. TextBox 기본 끌어 놓기(커서 위치 삽입)를 막고 PreviewDrop 에서 줄로 붙인다
        /// </summary>
        private void txtUrls_PreviewDragOver(object sender, DragEventArgs e)
        {
            e.Effects = e.Data.GetDataPresent(DataFormats.UnicodeText) ? DragDropEffects.Copy : DragDropEffects.None;
            e.Handled = true;
        }

        private void txtUrls_PreviewDrop(object sender, DragEventArgs e)
        {
            e.Handled = true;
            if (e.Data.GetData(DataFormats.UnicodeText) is string text && !string.IsNullOrWhiteSpace(text))
                AppendLines(text);
        }

        /// <summary>
        /// 기존 입력 뒤에 줄을 바꿔 붙이고 커서를 끝으로 옮긴다
        /// </summary>
        private void AppendLines(string text)
        {
            string current = txtUrls.Text;
            string separator = current.Length > 0 && !current.EndsWith('\n') ? Environment.NewLine : string.Empty;
            txtUrls.AppendText(separator + text.Trim() + Environment.NewLine);
            txtUrls.CaretIndex = txtUrls.Text.Length;
            txtUrls.ScrollToEnd();
        }
    }
}
