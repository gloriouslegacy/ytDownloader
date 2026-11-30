using System.Globalization;
using System.Windows.Data;
using ytDownloader.Localization;
using ytDownloader.Models;

namespace ytDownloader.Views
{
    /// <summary>
    /// 큐 항목 → 표시 문구(F2). ConverterParameter "State" 면 상태 이름, 아니면 상세 줄(단계·%·속도·남은 시간·n/N 영상 / 일시 중지됨 · n% / 사유).
    /// values[0] 은 항목 자신({Binding}), 나머지 바인딩은 그 속성이 바뀔 때 다시 계산하게 하는 용도
    /// </summary>
    public sealed class QueueItemTextConverter : IMultiValueConverter
    {
        public object Convert(object[] values, Type targetType, object? parameter, CultureInfo culture)
        {
            if (values[0] is not QueueItem item)
                return string.Empty;
            return "State".Equals(parameter) ? Loc.T("Queue_State_" + item.State) : Detail(item);
        }

        public object[] ConvertBack(object? value, Type[] targetTypes, object? parameter, CultureInfo culture) =>
            throw new NotSupportedException();

        private static string Detail(QueueItem item) => item.State switch
        {
            QueueItemState.Running => Join(
                Videos(item),
                Loc.T("Queue_Stage_" + item.Stage),
                item.Percent is double p ? Pct(p) + "%" : null,
                item.Speed,
                item.Eta is string eta ? Loc.T("Queue_Eta", eta) : null),
            QueueItemState.Paused => Join(Videos(item), Loc.T("Queue_PausedAt", Pct(item.Percent ?? 0))),
            QueueItemState.Completed when item.Result is { } r => Completed(r),
            QueueItemState.Failed when item.Result is { } r => Failed(r),
            _ => string.Empty,
        };

        /// <summary>F2: 일부 실패면 "실패 n개", 받은 영상 0개면 "새 영상 없음"</summary>
        private static string Completed(DownloadResult r) =>
            r.FailedVideoCount > 0 ? Loc.T("Queue_Reason_FailedVideos", r.FailedVideoCount)
            : r.DoneCount == 0 ? Loc.T("Queue_Reason_NoNewVideos")
            : string.Empty;

        /// <summary>F2: 사전 검사·종료 실패 사유는 사유별 문구, 그 밖에는 마지막 오류 줄 → 종료 코드 → 시작 못 함</summary>
        private static string Failed(DownloadResult r) =>
            r.Reason is not (DownloadFailureReason.None or DownloadFailureReason.ProcessError) ? Loc.T("Queue_Reason_" + r.Reason)
            : r.LastErrorLine ?? (r.ExitCode is int code ? Loc.T("Queue_Reason_ExitCode", code) : Loc.T("Queue_Reason_NotStarted"));

        private static string? Videos(QueueItem item) =>
            item.Index is int n && item.Count is int total ? Loc.T("Queue_Videos", n, total) : null;

        private static string Pct(double percent) => percent.ToString("0.#", CultureInfo.CurrentCulture);

        private static string Join(params string?[] parts) => string.Join(" · ", parts.Where(s => !string.IsNullOrEmpty(s)));
    }
}
