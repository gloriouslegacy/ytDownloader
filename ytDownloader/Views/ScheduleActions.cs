using System.Linq;
using System.Windows;
using ytDownloader.Localization;
using ytDownloader.Services;

namespace ytDownloader.Views
{
    /// <summary>
    /// 예약 탭 삭제 조작(선택 삭제·전체 삭제) — ScheduleView 의 partial (design 5-5)
    /// </summary>
    public partial class ScheduleView
    {
        /// <summary>
        /// 자동 예약 선택 삭제 버튼 클릭 (체크박스 선택된 항목들 삭제)
        /// </summary>
        private void btnDeleteSelectedAutoSchedule_Click(object sender, RoutedEventArgs e)
        {
            // IsSelected=true인 항목들 찾기
            var selectedTasks = _autoScheduledTasksCollection.Where(t => t.IsSelected).ToList();

            if (selectedTasks.Count == 0)
            {
                MessageBox.Show(Loc.T("Message_CheckAutoSchedulesToDelete"), Loc.T("Dialog_Notice"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var result = MessageBox.Show(Loc.T("Message_ConfirmDeleteSelectedAutoSchedules", selectedTasks.Count), Loc.T("Dialog_Confirm"), MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                var schedulerService = new TaskSchedulerService();
                int successCount = 0;
                int failCount = 0;

                foreach (var task in selectedTasks)
                {
                    if (schedulerService.DeleteScheduledTask(task.TaskName))
                    {
                        // 관련 스케줄러 설정 파일도 함께 삭제
                        _settingsService.DeleteSchedulerSettings(task.TaskName);
                        successCount++;
                        AppendOutput(Loc.T("Schedule_Deleted", task.TaskName));
                    }
                    else
                    {
                        failCount++;
                        AppendOutput(Loc.T("Schedule_DeleteFailed", task.TaskName));
                    }
                }

                UpdateSchedulerStatus();

                MessageBoxImage icon = failCount > 0 ? MessageBoxImage.Warning : MessageBoxImage.Information;
                MessageBox.Show(Loc.T("Message_DeleteResult", successCount, failCount), Loc.T("Dialog_DeleteResult"), MessageBoxButton.OK, icon);
            }
        }

        /// <summary>
        /// 자동 예약 전체 삭제 버튼 클릭
        /// </summary>
        private void btnDeleteAllAutoSchedules_Click(object sender, RoutedEventArgs e)
        {
            var schedulerService = new TaskSchedulerService();
            var tasks = schedulerService.GetAllScheduledTasks();

            if (tasks.Count == 0)
            {
                MessageBox.Show(Loc.T("Message_NoAutoSchedulesToDelete"), Loc.T("Dialog_Notice"), MessageBoxButton.OK, MessageBoxImage.Information);
                return;
            }

            var result = MessageBox.Show(Loc.T("Message_ConfirmDeleteAllAutoSchedules", tasks.Count), Loc.T("Dialog_DeleteAllConfirm"), MessageBoxButton.YesNo, MessageBoxImage.Question);

            if (result == MessageBoxResult.Yes)
            {
                // 각 태스크의 설정 파일도 함께 삭제
                foreach (var task in tasks)
                {
                    _settingsService.DeleteSchedulerSettings(task.TaskName);
                }

                int deletedCount = schedulerService.DeleteAllScheduledTasks();

                if (deletedCount > 0)
                {

                    MessageBox.Show(Loc.T("Message_AutoSchedulesDeleted", deletedCount), Loc.T("Dialog_DeleteComplete"), MessageBoxButton.OK, MessageBoxImage.Information);
                    UpdateSchedulerStatus();
                    AppendOutput(Loc.T("Schedule_AllDeleted", deletedCount));
                }
                else
                {
                    MessageBox.Show(Loc.T("Message_AutoScheduleDeleteFailed"), Loc.T("Dialog_DeleteFailed"), MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
        }
    }
}
