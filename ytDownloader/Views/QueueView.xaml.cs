using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ytDownloader.Localization;
using ytDownloader.Models;
using ytDownloader.Services;

namespace ytDownloader.Views
{
    /// <summary>
    /// 대기열 탭(F2·F3): 큐 목록·항목 조작·전체 조작·요약 줄, 아래 로그 패널. 부모가 Initialize 로 QueueRunner 를 넘긴다(design D1).
    /// 상태 전이는 QueueRunner 가 하고, 이 화면은 표시와 버튼 → 러너 호출만 한다
    /// </summary>
    public partial class QueueView : UserControl
    {
        /// <summary>언어 사전이 바뀌면 값이 바뀌는 속성 — 코드에서 만든 문구(요약 줄·항목 상세)를 다시 계산하는 신호</summary>
        private static readonly DependencyProperty LanguageProbeProperty = DependencyProperty.Register(
            "LanguageProbe", typeof(object), typeof(QueueView), new PropertyMetadata(null, (d, _) => ((QueueView)d).RefreshTexts()));

        private QueueRunner? _runner;
        private Action<string> _showStatus = _ => { };

        public QueueView()
        {
            InitializeComponent();
            SetResourceReference(LanguageProbeProperty, "Queue_Summary");
        }

        /// <summary>로그 패널(F10). 부모가 로그 줄을 Append 한다</summary>
        public LogPanel Log => logPanel;

        /// <summary>러너 연결. showStatus 는 상태 표시줄에 문구를 띄운다(전체 중지·재개 안내)</summary>
        internal void Initialize(QueueRunner runner, Action<string> showStatus)
        {
            _runner = runner;
            _showStatus = showStatus;
            itemsList.ItemsSource = runner.Items;
            runner.PropertyChanged += (_, _) => RefreshSummary();
            RefreshSummary();
        }

        private void RefreshTexts()
        {
            RefreshSummary();
            if (itemsList.ItemsSource != null)
                CollectionViewSource.GetDefaultView(itemsList.ItemsSource).Refresh();
        }

        /// <summary>요약 줄(F2, 일시정지면 "[중지됨]")·빈 목록 안내·전체 버튼 활성 상태</summary>
        private void RefreshSummary()
        {
            if (_runner == null)
                return;
            QueueSummary s = _runner.Summary;
            string text = Loc.T("Queue_Summary", s.Total, s.Running, s.Paused, s.Waiting, s.Completed, s.Failed, s.Skipped);
            summaryText.Text = _runner.IsPaused ? Loc.T("Queue_SummaryStopped", text) : text;
            emptyText.Visibility = s.Total == 0 ? Visibility.Visible : Visibility.Collapsed;
            stopAllButton.IsEnabled = !_runner.IsPaused;
            resumeButton.IsEnabled = _runner.IsPaused;
            clearFinishedButton.IsEnabled = s.Completed > 0;
        }

        private static QueueItem ItemOf(object sender) => (QueueItem)((FrameworkElement)sender).DataContext;

        private void Skip_Click(object sender, RoutedEventArgs e) => _runner?.Skip(ItemOf(sender));

        private void Remove_Click(object sender, RoutedEventArgs e) => _runner?.Remove(ItemOf(sender));

        private void Retry_Click(object sender, RoutedEventArgs e) => _runner?.Retry(ItemOf(sender));

        private void StopAll_Click(object sender, RoutedEventArgs e)
        {
            _runner?.StopAll();
            _showStatus(Loc.T("Queue_StoppedStatus"));
        }

        private void Resume_Click(object sender, RoutedEventArgs e)
        {
            _runner?.Resume();
            _showStatus(Loc.T("Queue_ResumedStatus"));
        }

        private void ClearFinished_Click(object sender, RoutedEventArgs e) => _runner?.ClearFinished();
    }
}
