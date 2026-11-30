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
        /// 설정을 UI에 로드
        /// </summary>
        private void LoadSettingsToUI()
        {
            txtSavePath.Text = _currentSettings.SavePath;
            ChkSingleVideo.IsChecked = _currentSettings.SingleVideoOnly;
            SubtitleCheckBox.IsChecked = _currentSettings.DownloadSubtitle;
            SetComboBoxValue(SubtitleLangComboBox, _currentSettings.SubtitleLang);
            SetComboBoxValue(SubtitleFormatComboBox, _currentSettings.SubtitleFormat);
            ChkWriteThumbnail.IsChecked = _currentSettings.SaveThumbnail;
            ChkStructuredFolders.IsChecked = _currentSettings.UseStructuredFolder;
            comboFormat.SelectedValue = _currentSettings.Format;
            txtMaxDownloads.Text = _currentSettings.MaxDownloads.ToString();
            ChkEnableNotification.IsChecked = _currentSettings.EnableNotification;

            // 예약 목록 로드
            RefreshScheduledChannelsList();
        }

        /// <summary>
        /// UI 설정 변경 이벤트 핸들러 연결
        /// </summary>
        private void AttachSettingsEventHandlers()
        {
            txtSavePath.TextChanged += (s, e) => SaveCurrentSettings();
            ChkSingleVideo.Checked += (s, e) => SaveCurrentSettings();
            ChkSingleVideo.Unchecked += (s, e) => SaveCurrentSettings();
            SubtitleCheckBox.Checked += (s, e) => SaveCurrentSettings();
            SubtitleCheckBox.Unchecked += (s, e) => SaveCurrentSettings();
            SubtitleLangComboBox.SelectionChanged += (s, e) => SaveCurrentSettings();
            SubtitleLangComboBox.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,
                new System.Windows.Controls.TextChangedEventHandler((s, e) => SaveCurrentSettings()));
            SubtitleFormatComboBox.SelectionChanged += (s, e) => SaveCurrentSettings();
            SubtitleFormatComboBox.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,
                new System.Windows.Controls.TextChangedEventHandler((s, e) => SaveCurrentSettings()));
            ChkWriteThumbnail.Checked += (s, e) => SaveCurrentSettings();
            ChkWriteThumbnail.Unchecked += (s, e) => SaveCurrentSettings();
            ChkStructuredFolders.Checked += (s, e) => SaveCurrentSettings();
            ChkStructuredFolders.Unchecked += (s, e) => SaveCurrentSettings();
            comboFormat.SelectionChanged += (s, e) => SaveCurrentSettings();
            txtMaxDownloads.TextChanged += (s, e) => SaveCurrentSettings();
            ChkEnableNotification.Checked += (s, e) => SaveCurrentSettings();
            ChkEnableNotification.Unchecked += (s, e) => SaveCurrentSettings();
        }

        /// <summary>
        /// 현재 UI 설정을 저장
        /// </summary>
        private void SaveCurrentSettings()
        {
            try
            {
                _currentSettings.SavePath = txtSavePath.Text;
                _currentSettings.SingleVideoOnly = ChkSingleVideo.IsChecked ?? false;
                _currentSettings.DownloadSubtitle = SubtitleCheckBox.IsChecked ?? false;
                _currentSettings.SubtitleLang = GetComboBoxValue(SubtitleLangComboBox);
                _currentSettings.SubtitleFormat = GetComboBoxValue(SubtitleFormatComboBox);
                _currentSettings.SaveThumbnail = ChkWriteThumbnail.IsChecked ?? false;
                _currentSettings.UseStructuredFolder = ChkStructuredFolders.IsChecked ?? false;
                _currentSettings.Format = comboFormat.SelectedValue is VideoFormat format ? format : VideoFormat.BestVideo;
                _currentSettings.MaxDownloads = int.TryParse(txtMaxDownloads.Text, out int n) && n >= 0 ? n : 5;
                _currentSettings.EnableNotification = ChkEnableNotification.IsChecked ?? true;

                _settingsService.SaveSettings(_currentSettings);
            }
            catch (Exception ex)
            {
                AppendOutput($"❌ 설정 저장 오류: {ex.Message}");
            }
        }

        /// <summary>
        /// ComboBox에 값 설정
        /// </summary>
        private void SetComboBoxValue(System.Windows.Controls.ComboBox comboBox, string value)
        {
            if (comboBox.IsEditable)
            {
                comboBox.Text = value;
            }
            else
            {
                for (int i = 0; i < comboBox.Items.Count; i++)
                {
                    var item = comboBox.Items[i];
                    string itemValue = "";

                    if (item is System.Windows.Controls.ComboBoxItem comboBoxItem)
                    {
                        itemValue = comboBoxItem.Content?.ToString() ?? "";
                    }
                    else
                    {
                        itemValue = item?.ToString() ?? "";
                    }

                    if (itemValue == value)
                    {
                        comboBox.SelectedIndex = i;
                        return;
                    }
                }
                comboBox.Text = value;
            }
        }

        /// <summary>
        /// ComboBox에서 값 가져오기
        /// </summary>
        private string GetComboBoxValue(System.Windows.Controls.ComboBox comboBox)
        {
            if (comboBox.SelectedItem != null)
            {
                if (comboBox.SelectedItem is System.Windows.Controls.ComboBoxItem item)
                {
                    return item.Content?.ToString() ?? "";
                }
                return comboBox.SelectedItem.ToString() ?? "";
            }
            return comboBox.Text ?? "";
        }

        /// <summary>
        /// 저장 경로 찾기 버튼
        /// </summary>
        [SupportedOSPlatform("windows")]
        private void btnBrowse_Click(object sender, RoutedEventArgs e)
        {
            using (var dialog = new System.Windows.Forms.FolderBrowserDialog())
            {
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                {
                    txtSavePath.Text = dialog.SelectedPath;
                }
            }
        }

        /// <summary>
        /// 폴더 열기 버튼
        /// </summary>
        [SupportedOSPlatform("windows")]
        private void btnOpenFolder_Click(object sender, RoutedEventArgs e)
        {
            if (Directory.Exists(txtSavePath.Text))
            {
                Process.Start("explorer.exe", txtSavePath.Text);
            }
        }

        /// <summary>
        /// 프로그램 재시작 버튼
        /// </summary>
        private void pgRestart_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                string exePath = Process.GetCurrentProcess().MainModule?.FileName ?? "";
                if (string.IsNullOrWhiteSpace(exePath))
                {
                    MessageBox.Show(Loc.T("Message_ExePathNotFound"), Loc.T("Dialog_Error"), MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                Process.Start(new ProcessStartInfo
                {
                    FileName = exePath,
                    UseShellExecute = true
                });

                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                MessageBox.Show(Loc.T("Message_RestartFailed", ex.Message), Loc.T("Dialog_Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
