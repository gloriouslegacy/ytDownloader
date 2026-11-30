using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using Newtonsoft.Json;
using ytDownloader.Localization;
using ytDownloader.Models;
using ytDownloader.Services;

namespace ytDownloader.Views
{
    /// <summary>
    /// 기록 탭(F5): 기록 목록(최신이 위)·개수·전체 삭제, 항목별 탐색기에서 보기·다시 큐에 넣기·삭제. 부모가 Initialize 로 서비스를 넘긴다(design D1).
    /// 저장은 HistoryStore 가 하고, 이 화면은 표시와 버튼 → 저장소·큐 호출만 한다. 기록 파일 내용은 비신뢰(다른 프로세스·사용자가 고칠 수 있음)
    /// </summary>
    public partial class HistoryView : UserControl
    {
        /// <summary>언어 사전이 바뀌면 값이 바뀌는 속성 — 코드에서 만든 문구(개수·포맷 칸)를 다시 계산하는 신호</summary>
        private static readonly DependencyProperty LanguageProbeProperty = DependencyProperty.Register(
            "LanguageProbe", typeof(object), typeof(HistoryView), new PropertyMetadata(null, (d, _) => ((HistoryView)d).ShowItems(refresh: true)));

        private AppServices? _services;
        private Func<string> _currentSavePath = () => string.Empty;
        private Action<string> _showStatus = _ => { };

        public HistoryView()
        {
            InitializeComponent();
            // ko·en 값이 다른 키여야 언어 전환 때 값이 바뀌어 신호가 온다(History_Count 는 두 언어 모두 "{0} / {1}")
            SetResourceReference(LanguageProbeProperty, "History_ClearAll");
        }

        /// <summary>서비스 연결. currentSavePath 는 현재 설정의 저장 폴더, showStatus 는 상태 표시줄에 문구를 띄운다</summary>
        internal void Initialize(AppServices services, Func<string> currentSavePath, Action<string> showStatus)
        {
            _services = services;
            _currentSavePath = currentSavePath;
            _showStatus = showStatus;
            services.HistoryChanged += () => ShowItems();
            ShowItems();
        }

        /// <summary>
        /// 보안(F5): path 가 드라이브 문자 절대 경로(X:\)이고 정규화 후 root(현재 설정 저장 폴더) 하위(그 폴더 자신 포함)면 정규화한 경로, 아니면 null.
        /// UNC(\\)·\\?\·\\.\·URL 스킴·상대 경로·제어 문자·대체 데이터 스트림(두 번째 ':')은 거부. root 도 같은 규칙을 통과해야 한다.
        /// 기록의 SavePath 는 기록 파일(비신뢰)에서 오므로 root 로 쓰지 않는다
        /// </summary>
        internal static string? SafeLocalPath(string? path, string? root)
        {
            string? full = DriveFullPath(path), rootFull = DriveFullPath(root);
            return full != null && rootFull != null && WithSeparator(full).StartsWith(WithSeparator(rootFull), StringComparison.OrdinalIgnoreCase)
                ? full : null;
        }

        private static string? DriveFullPath(string? path)
        {
            if (path == null || path.Length < 3 || !char.IsAsciiLetter(path[0]) || path[1] != ':' || path[2] != '\\'
                || path.IndexOf(':', 2) >= 0 || path.Any(char.IsControl) || !Path.IsPathFullyQualified(path))
                return null;
            try
            {
                return Path.GetFullPath(path);
            }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException)
            {
                // 번역: 정규화할 수 없는 경로는 안전하지 않은 경로(호출부가 거부 사유를 남긴다)
                return null;
            }
        }

        private static string WithSeparator(string path) => Path.EndsInDirectorySeparator(path) ? path : path + Path.DirectorySeparatorChar;

        /// <summary>목록·개수·빈 기록 안내·전체 삭제 활성 상태. refresh 면 같은 목록이어도 칸 문구를 다시 계산(언어 변경)</summary>
        private void ShowItems(bool refresh = false)
        {
            if (_services == null)
                return;
            IReadOnlyList<HistoryRecord> items = _services.History.Items;
            recordsGrid.ItemsSource = items;
            if (refresh)
                recordsGrid.Items.Refresh();
            countText.Text = Loc.T("History_Count", items.Count, HistoryStore.MaxItems);
            emptyText.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            clearAllButton.IsEnabled = items.Count > 0;
        }

        /// <summary>탭을 열 때 파일을 다시 읽는다(예약 프로세스가 남긴 기록 반영, design D3)</summary>
        private void HistoryView_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (_services == null || !IsVisible)
                return;
            _services.History.Load();
            // Load 실패(읽기 실패·잠금 시간 초과)는 저장소가 Trace 로 남기고 이전 목록을 유지 — 저장 실패 문구는 띄우지 않는다
            _services.ReportHistory(saved: true);
            ShowItems();
        }

        private static HistoryRecord RecordOf(object sender) => (HistoryRecord)((FrameworkElement)sender).DataContext;

        /// <summary>F5: 파일을 탐색기에서 선택해 보인다. 파일이 없으면 안내 + 폴더가 있으면 폴더만. 경로 검사를 통과한 것만 열고 파일 자체는 열지 않는다</summary>
        private void ShowInExplorer_Click(object sender, RoutedEventArgs e)
        {
            HistoryRecord record = RecordOf(sender);
            string savePath = _currentSavePath();
            string? file = SafeLocalPath(record.FilePath, savePath);
            if (file == null)
            {
                Trace.TraceWarning($"history_open_rejected id={record.Id} reason=unsafe_path");
                _showStatus(Loc.T("History_UnsafePath"));
                return;
            }
            if (File.Exists(file))
            {
                OpenExplorer(record.Id, "/select,", file);
                return;
            }
            _showStatus(Loc.T("History_FileNotFound"));
            string? folder = SafeLocalPath(Path.GetDirectoryName(file), savePath);
            if (folder != null && Directory.Exists(folder))
                OpenExplorer(record.Id, folder);
        }

        /// <summary>탐색기 실행(셸 실행 없이 인자 토큰으로). Windows 폴더의 explorer.exe 를 직접 지정해 앱 폴더·PATH 의 같은 이름 파일을 타지 않는다</summary>
        private void OpenExplorer(string id, params string[] args)
        {
            var info = new ProcessStartInfo(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")) { UseShellExecute = false };
            foreach (string arg in args)
                info.ArgumentList.Add(arg);
            try
            {
                using Process? process = Process.Start(info);
                Trace.TraceInformation($"history_open id={id} select={args.Length > 1}");
            }
            catch (Win32Exception ex)
            {
                // 복구(UI 경계): 탐색기를 못 띄워도 앱은 계속. 사용자에게는 짧은 문구만, 스택은 Trace
                Trace.TraceWarning($"history_open_failed id={id} error={ex}");
                _showStatus(Loc.T("Dialog_Error"));
            }
        }

        /// <summary>
        /// F5: 저장된 URL·옵션으로 '대기' 항목 추가. QueueRunner.Enqueue 가 URL 검사·중복 규칙(F1)을 그대로 적용한다.
        /// 보안: 저장 폴더는 기록(비신뢰) 값 대신 현재 설정 저장 폴더로 바꾼다 — 기록 파일 변조로 임의 폴더에 쓰지 못하게
        /// </summary>
        private void Requeue_Click(object sender, RoutedEventArgs e)
        {
            if (_services == null)
                return;
            HistoryRecord record = RecordOf(sender);
            // shortcut: DownloadOptions.Clone() 이 없어 JSON 왕복으로 복사(HistoryRecord·QueueItem 과 같음), 7단계에서 Clone() 이 생기면 교체
            var options = JsonConvert.DeserializeObject<DownloadOptions>(JsonConvert.SerializeObject(record.Options))!;
            options.SavePath = _currentSavePath();
            EnqueueResult r = _services.Queue.Enqueue(new[] { record.Url }, options, "manual");
            _showStatus(r.Added > 0 ? Loc.T("History_Requeued")
                : r.Duplicate > 0 ? Loc.T("History_RequeueDuplicate")
                : Loc.T("Input_SkippedInvalid", 1));
        }

        /// <summary>F5: 기록 1건 삭제(파일은 남김)</summary>
        private void Remove_Click(object sender, RoutedEventArgs e)
        {
            if (_services == null)
                return;
            _services.ReportHistory(_services.History.Remove(RecordOf(sender).Id));
            ShowItems();
        }

        /// <summary>확인 겹침을 연다: 뒤쪽 목록은 키보드·마우스로 못 닿게 끄고, 기본 포커스는 취소(실수로 Enter 를 눌러도 지우지 않게)</summary>
        private void ClearAll_Click(object sender, RoutedEventArgs e)
        {
            confirmOverlay.Visibility = Visibility.Visible;
            recordsGrid.IsEnabled = false;
            cancelClearButton.Focus();
        }

        private void CloseConfirm()
        {
            confirmOverlay.Visibility = Visibility.Collapsed;
            recordsGrid.IsEnabled = true;
        }

        private void CancelClear_Click(object sender, RoutedEventArgs e) => CloseConfirm();

        private void ConfirmOverlay_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Escape)
                return;
            CloseConfirm();
            e.Handled = true;
        }

        /// <summary>F5: 확인 뒤 전체 삭제(파일은 남김)</summary>
        private void ConfirmClear_Click(object sender, RoutedEventArgs e)
        {
            CloseConfirm();
            if (_services == null)
                return;
            bool saved = _services.History.Clear();
            ShowItems();
            if (saved)
                _showStatus(Loc.T("History_Cleared"));
            _services.ReportHistory(saved);
        }
    }

    /// <summary>기록 칸 표시: VideoFormat → 프리셋 문구(표에 없는 값은 숫자 그대로 — 기록 파일은 비신뢰), DateTime(UTC) → 현지 시각 "yyyy-MM-dd HH:mm"</summary>
    public sealed class HistoryCellTextConverter : IValueConverter
    {
        public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
        {
            VideoFormat f => FormatPreset.All.FirstOrDefault(p => p.Id == f) is { } preset
                ? Loc.T(preset.ResourceKey) : ((int)f).ToString(CultureInfo.InvariantCulture),
            DateTime t => DateTime.SpecifyKind(t, DateTimeKind.Utc).ToLocalTime().ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
            _ => value?.ToString() ?? string.Empty,
        };

        public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => throw new NotSupportedException();
    }
}
