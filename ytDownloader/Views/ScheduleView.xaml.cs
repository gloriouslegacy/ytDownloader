using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ytDownloader.Localization;
using ytDownloader.Models;
using ytDownloader.Services;

namespace ytDownloader.Views
{
    /// <summary>
    /// 예약 탭: 등록된 작업 스케줄러 예약 목록·편집·삭제·새로고침
    /// </summary>
    public partial class ScheduleView : UserControl
    {
        private SettingsService _settingsService = null!;
        private AppSettings _currentSettings = null!;
        private Action<string> _appendOutput = null!;

        // DataGrid용 ObservableCollection
        private ObservableCollection<ScheduleTaskInfo> _autoScheduledTasksCollection = new ObservableCollection<ScheduleTaskInfo>();

        public ScheduleView()
        {
            InitializeComponent();

            // DataGrid ItemsSource 설정
            lstAutoScheduledTasks.ItemsSource = _autoScheduledTasksCollection;
        }

        /// <summary>
        /// 부모 창의 설정·서비스·로그 출력을 연결한다 (AppServices 도입 전 임시 주입)
        /// </summary>
        internal void Initialize(SettingsService settingsService, AppSettings currentSettings, Action<string> appendOutput)
        {
            _settingsService = settingsService;
            _currentSettings = currentSettings;
            _appendOutput = appendOutput;
        }

        private void AppendOutput(string message) => _appendOutput(message);

        /// <summary>
        /// 자동 예약 설정 버튼 클릭
        /// </summary>
        private void btnAutoScheduleSettings_Click(object sender, RoutedEventArgs e)
        {
            // Show Defender warning dialog first (if not disabled)
            if (!_currentSettings.DontShowDefenderWarning)
            {
                var warningWindow = new DefenderWarningWindow();
                warningWindow.Owner = Window.GetWindow(this);
                bool? warningResult = warningWindow.ShowDialog();

                // If user cancels, don't open the schedule settings
                if (warningResult != true)
                {
                    return;
                }

                // Save user's "don't show again" preference
                if (warningWindow.DontShowAgain)
                {
                    _currentSettings.DontShowDefenderWarning = true;
                    _settingsService.SaveSettings(_currentSettings);
                }
            }

            var scheduleWindow = new ScheduleSettingsWindow();
            scheduleWindow.Owner = Window.GetWindow(this);
            scheduleWindow.ShowDialog();

            // 다이얼로그가 닫히면 자동으로 스케줄러 상태 업데이트
            UpdateSchedulerStatus();
        }

        /// <summary>
        /// 스케줄러 상태 업데이트
        /// </summary>
        private void UpdateSchedulerStatus()
        {
            _ = UpdateSchedulerStatusAsync();
        }

        /// <summary>
        /// 스케줄러 상태 비동기 업데이트
        /// </summary>
        internal async Task UpdateSchedulerStatusAsync()
        {
            var schedulerService = new TaskSchedulerService();

            // UI 스레드를 차단하지 않도록 작업을 백그라운드에서 실행
            var tasks = await Task.Run(() => schedulerService.GetAllScheduledTasks());

            await Dispatcher.InvokeAsync(() =>
            {
                _autoScheduledTasksCollection.Clear();

                foreach (var task in tasks)
                {
                    task.FrequencyDays = FrequencyText(task.Frequency);
                    _autoScheduledTasksCollection.Add(task);
                }
            });
        }

        /// <summary>주기(일 수) 표시 문구. 서비스 대신 UI 가 Loc 로 만든다(design D8)</summary>
        internal static string FrequencyText(int days) => days switch
        {
            1 => Loc.T("Schedule_FreqDaily"),
            7 => Loc.T("Schedule_FreqWeekly"),
            14 => Loc.T("Schedule_FreqEvery2Weeks"),
            21 => Loc.T("Schedule_FreqEvery3Weeks"),
            30 => Loc.T("Schedule_FreqMonthly"),
            _ => Loc.T("Schedule_FreqEveryNDays", days)
        };

        /// <summary>
        /// 상태 새로고침 버튼 클릭
        /// </summary>
        private void btnRefreshScheduleStatus_Click(object sender, RoutedEventArgs e)
        {
            UpdateSchedulerStatus();
        }

        /// <summary>
        /// 자동 예약 DataGrid 행 클릭 시 체크박스 토글
        /// </summary>
        private void lstAutoScheduledTasks_PreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var grid = sender as System.Windows.Controls.DataGrid;
            if (grid == null) return;

            // 클릭된 요소 추적
            var hit = e.OriginalSource as System.Windows.DependencyObject;
            System.Windows.Controls.DataGridRow? row = null;
            System.Windows.Controls.DataGridCell? cell = null;

            // 비주얼 트리를 따라 올라가며 행과 셀 찾기
            while (hit != null)
            {
                if (hit is System.Windows.Controls.DataGridCell)
                    cell = hit as System.Windows.Controls.DataGridCell;
                if (hit is System.Windows.Controls.DataGridRow)
                {
                    row = hit as System.Windows.Controls.DataGridRow;
                    break;
                }
                hit = System.Windows.Media.VisualTreeHelper.GetParent(hit);
            }

            // 체크박스 컬럼을 클릭한 경우는 기본 동작 허용 (자동 처리됨)
            if (cell != null && cell.Column is DataGridCheckBoxColumn)
                return;

            // 다른 셀을 클릭한 경우 체크박스 토글
            if (row != null && row.Item is ScheduleTaskInfo task)
            {
                task.IsSelected = !task.IsSelected;
                e.Handled = true;
            }
        }

        /// <summary>
        /// 자동 예약 DataGrid 더블클릭 이벤트 - 편집 기능
        /// </summary>
        private void lstAutoScheduledTasks_MouseDoubleClick(object sender, MouseButtonEventArgs e)
        {
            // 더블클릭 시 선택된 항목 편집
            var grid = sender as DataGrid;
            if (grid == null || grid.SelectedItem == null) return;

            if (grid.SelectedItem is ScheduleTaskInfo task)
            {
                EditAutoSchedule(task);
            }
        }

        /// <summary>
        /// 자동 예약 편집 버튼 클릭 (컨텍스트 메뉴)
        /// </summary>
        private void btnEditAutoSchedule_Click(object sender, RoutedEventArgs e)
        {
            // 선택된 첫 번째 항목 편집
            var selectedTask = lstAutoScheduledTasks.SelectedItem as ScheduleTaskInfo;

            if (selectedTask == null)
            {
                // 체크박스로 선택된 항목 찾기
                selectedTask = _autoScheduledTasksCollection.FirstOrDefault(t => t.IsSelected);
            }

            if (selectedTask == null)
            {
                MessageBox.Show(Loc.T("Message_SelectScheduleToEdit"), Loc.T("Dialog_Notice"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            EditAutoSchedule(selectedTask);
        }

        /// <summary>
        /// 자동 예약 편집 실행
        /// </summary>
        private void EditAutoSchedule(ScheduleTaskInfo task)
        {
            // Show Defender warning dialog first (if not disabled)
            if (!_currentSettings.DontShowDefenderWarning)
            {
                var warningWindow = new DefenderWarningWindow();
                warningWindow.Owner = Window.GetWindow(this);
                bool? warningResult = warningWindow.ShowDialog();

                // If user cancels, don't open the schedule settings
                if (warningResult != true)
                {
                    return;
                }

                // Save user's "don't show again" preference
                if (warningWindow.DontShowAgain)
                {
                    _currentSettings.DontShowDefenderWarning = true;
                    _settingsService.SaveSettings(_currentSettings);
                }
            }

            var scheduleWindow = new ScheduleSettingsWindow();
            scheduleWindow.Owner = Window.GetWindow(this);

            // 편집 모드로 스케줄 설정 로드
            scheduleWindow.LoadScheduleForEdit(task);

            scheduleWindow.ShowDialog();

            // 다이얼로그가 닫히면 자동으로 스케줄러 상태 업데이트
            UpdateSchedulerStatus();
        }

        /// <summary>
        /// 스케줄 편집 버튼 클릭 (메인)
        /// </summary>
        private void btnEditScheduleMain_Click(object sender, RoutedEventArgs e)
        {
            // 선택된 스케줄 확인 (DataGrid 선택 + 체크박스 선택)
            var selectedTasks = new List<ScheduleTaskInfo>();

            // DataGrid에서 선택된 항목 추가
            if (lstAutoScheduledTasks.SelectedItems.Count > 0)
            {
                foreach (var item in lstAutoScheduledTasks.SelectedItems)
                {
                    if (item is ScheduleTaskInfo task && !selectedTasks.Contains(task))
                    {
                        selectedTasks.Add(task);
                    }
                }
            }

            // 체크박스로 선택된 항목 추가
            foreach (var task in _autoScheduledTasksCollection.Where(t => t.IsSelected))
            {
                if (!selectedTasks.Contains(task))
                {
                    selectedTasks.Add(task);
                }
            }

            // 선택된 스케줄이 없는 경우
            if (selectedTasks.Count == 0)
            {
                MessageBox.Show(Loc.T("Message_SelectScheduleToEdit"), Loc.T("Dialog_Notice"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // 여러 스케줄이 선택된 경우
            if (selectedTasks.Count > 1)
            {
                MessageBox.Show(Loc.T("Message_EditScheduleMultipleSelected"), Loc.T("Dialog_Notice"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            // 정확히 하나의 스케줄이 선택된 경우 편집 실행
            EditAutoSchedule(selectedTasks[0]);
        }

        /// <summary>
        /// 작업 스케줄러 열기 버튼 클릭
        /// </summary>
        private void btnOpenTaskScheduler_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "taskschd.msc",
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show(Loc.T("Message_OpenTaskSchedulerFailed", ex.Message), Loc.T("Dialog_Error"), MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
    }
}
