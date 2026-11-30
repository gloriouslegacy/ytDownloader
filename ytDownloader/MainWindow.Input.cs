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
        /// <summary>
        /// 붙여넣기 버튼 (URL)
        /// </summary>
        private void btnPaste_Click(object sender, RoutedEventArgs e)
        {
            if (Clipboard.ContainsText())
            {
                txtUrls.AppendText(Clipboard.GetText() + Environment.NewLine);
            }
        }

        /// <summary>
        /// 지우기 버튼 (URL)
        /// </summary>
        private void btnUrlsClear_Click(object sender, RoutedEventArgs e)
        {
            txtUrls.Clear();
        }

        /// <summary>
        /// 붙여넣기 버튼 (채널)
        /// </summary>
        private void btnChannelPaste_Click(object sender, RoutedEventArgs e)
        {
            if (Clipboard.ContainsText())
            {
                txtChannelUrl.AppendText(Clipboard.GetText() + Environment.NewLine);
            }
        }

        /// <summary>
        /// 지우기 버튼 (채널)
        /// </summary>
        private void btnChannelClear_Click(object sender, RoutedEventArgs e)
        {
            txtChannelUrl.Clear();
        }

        // ===== 드래그 앤 드롭 이벤트 핸들러 =====

        /// <summary>
        /// 드래그 오버 이벤트 (텍스트 데이터만 허용)
        /// </summary>
        private void TextBox_PreviewDragOver(object sender, System.Windows.DragEventArgs e)
        {
            e.Handled = true;
            if (e.Data.GetDataPresent(System.Windows.DataFormats.Text) || e.Data.GetDataPresent(System.Windows.DataFormats.UnicodeText))
            {
                e.Effects = System.Windows.DragDropEffects.Copy;
            }
            else
            {
                e.Effects = System.Windows.DragDropEffects.None;
            }
        }

        /// <summary>
        /// txtUrls 드롭 이벤트
        /// </summary>
        private void txtUrls_Drop(object sender, System.Windows.DragEventArgs e)
        {
            if (e.Data.GetDataPresent(System.Windows.DataFormats.Text) || e.Data.GetDataPresent(System.Windows.DataFormats.UnicodeText))
            {
                string text = (string)e.Data.GetData(System.Windows.DataFormats.Text) ??
                              (string)e.Data.GetData(System.Windows.DataFormats.UnicodeText);

                if (!string.IsNullOrWhiteSpace(text))
                {
                    txtUrls.AppendText(text.Trim() + Environment.NewLine);
                    AppendOutput("✅ URL 드래그 앤 드롭 완료");
                }
            }
        }

        /// <summary>
        /// txtChannelUrl 드롭 이벤트
        /// </summary>
        private void txtChannelUrl_Drop(object sender, System.Windows.DragEventArgs e)
        {
            if (e.Data.GetDataPresent(System.Windows.DataFormats.Text) || e.Data.GetDataPresent(System.Windows.DataFormats.UnicodeText))
            {
                string text = (string)e.Data.GetData(System.Windows.DataFormats.Text) ??
                              (string)e.Data.GetData(System.Windows.DataFormats.UnicodeText);

                if (!string.IsNullOrWhiteSpace(text))
                {
                    txtChannelUrl.AppendText(text.Trim() + Environment.NewLine);
                    AppendOutput("✅ 채널/재생목록 URL 드래그 앤 드롭 완료");
                }
            }
        }
    }
}
