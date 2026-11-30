using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;
using ytDownloader.Localization;

namespace ytDownloader.Views
{
    /// <summary>
    /// 접히는 로그 패널: 로그 텍스트, 전체 복사, 파일 저장 (spec F10, design D1)
    /// </summary>
    public partial class LogPanel : UserControl
    {
        // shortcut: 상한·잘라내기 단위는 고정값, 실사용에서 느리거나 부족하면 다시 정한다
        private const int MaxLines = 5000;
        private const int TrimLines = 500;

        private int _lineCount;
        private bool _isExpanded;

        /// <summary>접힘 상태가 바뀔 때 (7단계에서 창 상태 저장에 씀)</summary>
        public event EventHandler? IsExpandedChanged;

        public LogPanel()
        {
            InitializeComponent();
        }

        /// <summary>현재 로그 전체</summary>
        public string Text => txtLog.Text;

        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                if (_isExpanded == value) return;
                _isExpanded = value;
                bodyPanel.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
                btnToggle.SetResourceReference(ContentProperty, value ? "Log_Collapse" : "Log_Expand");
                IsExpandedChanged?.Invoke(this, EventArgs.Empty);
            }
        }

        /// <summary>
        /// 한 줄 추가 후 맨 아래로 스크롤. MaxLines 를 넘으면 앞에서 잘라 MaxLines - TrimLines 줄만 남긴다
        /// </summary>
        public void Append(string line)
        {
            if (!Dispatcher.CheckAccess())
            {
                Dispatcher.Invoke(() => Append(line));
                return;
            }

            txtLog.AppendText(line + Environment.NewLine);
            _lineCount += line.Count(c => c == '\n') + 1;
            if (_lineCount > MaxLines)
            {
                string text = txtLog.Text;
                int cut = 0;
                for (int i = _lineCount - (MaxLines - TrimLines); i > 0; i--)
                    cut = text.IndexOf('\n', cut) + 1;
                txtLog.Text = text.Substring(cut);
                _lineCount = MaxLines - TrimLines;
            }
            txtLog.ScrollToEnd();
        }

        private void btnToggle_Click(object sender, RoutedEventArgs e) => IsExpanded = !IsExpanded;

        private void btnCopy_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(Text);
                txtStatus.Text = Loc.T("Log_Copied");
            }
            catch (ExternalException ex) // 다른 프로그램이 클립보드를 잡고 있을 때(COMException 포함)
            {
                txtStatus.Text = Loc.T("Log_CopyFailed");
                Append($"{Loc.T("Log_CopyFailed")} ({ex.GetType().Name}: {ex.Message})");
            }
        }

        private void btnSave_Click(object sender, RoutedEventArgs e) => Save();

        /// <summary>
        /// 로그를 파일로 저장(패널 버튼·메뉴·Ctrl+S 공용, F10). 파일 대화상자 → 결과는 패널 상태 문구, 실패 → "로그를 저장하지 못했습니다" + 로그 한 줄.
        /// UI 경계(async void): 파일 쓰기 실패만 잡는다
        /// </summary>
        public async void Save()
        {
            var dialog = new SaveFileDialog
            {
                Filter = Loc.T("Log_SaveFilter"),
                FileName = $"ytDownloader_log_{DateTime.Now:yyyyMMdd_HHmmss}.txt",
            };
            if (dialog.ShowDialog() != true) return;

            try
            {
                await File.WriteAllTextAsync(dialog.FileName, Text);
                txtStatus.Text = Loc.T("Log_Saved", dialog.FileName);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                txtStatus.Text = Loc.T("Log_SaveFailed");
                Append($"{Loc.T("Log_SaveFailed")} path={dialog.FileName} ({ex.GetType().Name}: {ex.Message})");
            }
        }
    }
}
