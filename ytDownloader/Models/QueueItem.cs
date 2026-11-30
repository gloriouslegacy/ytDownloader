using System.ComponentModel;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;

namespace ytDownloader.Models
{
    /// <summary>큐 항목 상태 6종(F2): 대기 / 진행 / 일시 중지됨 / 완료 / 실패 / 건너뜀</summary>
    public enum QueueItemState { Waiting, Running, Paused, Completed, Failed, Skipped }

    /// <summary>큐 목록 위 요약 줄의 개수들(F2). 일시정지 표시는 QueueRunner.IsPaused</summary>
    public sealed record QueueSummary(int Total, int Running, int Paused, int Waiting, int Completed, int Failed, int Skipped);

    /// <summary>
    /// 큐 항목 1개 (design D2, V2). 화면 바인딩용 속성 변경 알림. 상태 전이는 QueueRunner 만 한다.
    /// 상태별 버튼 표시(F3 "해당 상태가 아니면 보이지 않음")는 CanSkip·CanRetry 에 바인딩한다(삭제는 모든 상태).
    /// </summary>
    public sealed class QueueItem : INotifyPropertyChanged
    {
        private QueueItemState _state = QueueItemState.Waiting;
        private DownloadStage _stage;
        private double? _percent;
        private string? _speed;
        private string? _eta;
        private int? _index;
        private int? _count;
        private DownloadResult? _result;

        /// <param name="url">앞뒤 공백을 뗀 http·https URL</param>
        /// <param name="options">추가 순간의 이번 다운로드 옵션(F1). 복사해 두고 Url 만 이 항목 URL 로 바꾼다</param>
        /// <param name="source">넣은 곳(`manual` | `history` | `scheduled:&lt;taskName&gt;`)</param>
        public QueueItem(string url, DownloadOptions options, string source)
        {
            Url = url;
            Source = source;
            // shortcut: DownloadOptions.Clone() 이 없어 JSON 왕복으로 복사, 7단계에서 Clone() 이 생기면 교체
            Options = JsonConvert.DeserializeObject<DownloadOptions>(JsonConvert.SerializeObject(options))!;
            Options.Url = url;
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>로그 상관 ID(IDownloader correlationId)</summary>
        public string Id { get; } = Guid.NewGuid().ToString("N")[..8];

        public string Url { get; }

        public string Source { get; }

        /// <summary>이 항목 실행 옵션(복사본, Url = 이 항목 URL)</summary>
        public DownloadOptions Options { get; }

        /// <summary>이미 기록으로 보낸 완료 파일 경로. 재개·재시도 때 같은 VideoDone 이 다시 와도 기록을 중복하지 않는다(design D2)</summary>
        public HashSet<string> RecordedFiles { get; } = new(StringComparer.OrdinalIgnoreCase);

        public QueueItemState State
        {
            get => _state;
            internal set
            {
                if (!Set(ref _state, value))
                    return;
                OnChanged(nameof(CanSkip));
                OnChanged(nameof(CanRetry));
            }
        }

        /// <summary>대기·진행·일시 중지됨: 중복 판단 대상이고 아직 끝나지 않은 항목(F1·F3)</summary>
        public bool IsActive => _state is QueueItemState.Waiting or QueueItemState.Running or QueueItemState.Paused;

        /// <summary>Skip 가능: 대기·진행·일시 중지됨(F3)</summary>
        public bool CanSkip => IsActive;

        /// <summary>재시도 가능: 실패·건너뜀(F3)</summary>
        public bool CanRetry => _state is QueueItemState.Failed or QueueItemState.Skipped;

        public DownloadStage Stage { get => _stage; internal set => Set(ref _stage, value); }

        /// <summary>현재 영상 진행률. null 이면 불확정(F2 변환 단계). 일시 중지됨이면 마지막 값 유지(F3)</summary>
        public double? Percent { get => _percent; internal set => Set(ref _percent, value); }

        public string? Speed { get => _speed; internal set => Set(ref _speed, value); }

        public string? Eta { get => _eta; internal set => Set(ref _eta, value); }

        /// <summary>재생목록 순번 n(F2 "n/N 영상"), 단일 영상이면 null</summary>
        public int? Index { get => _index; internal set => Set(ref _index, value); }

        /// <summary>재생목록 개수 N, 단일 영상이면 null</summary>
        public int? Count { get => _count; internal set => Set(ref _count, value); }

        /// <summary>마지막 실행 결과(완료·실패 사유 표시용). 대기·진행 중이면 null</summary>
        public DownloadResult? Result { get => _result; internal set => Set(ref _result, value); }

        private bool Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
        {
            if (EqualityComparer<T>.Default.Equals(field, value))
                return false;
            field = value;
            OnChanged(name);
            return true;
        }

        private void OnChanged(string? name) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
