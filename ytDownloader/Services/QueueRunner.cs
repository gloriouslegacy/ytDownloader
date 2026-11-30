using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using ytDownloader.Models;

namespace ytDownloader.Services
{
    /// <summary>Enqueue 결과(F1): 추가 / 잘못된 줄(UrlInput.IsHttpUrl 거부·MaxLines 초과분) / 중복으로 건너뛴 개수</summary>
    public sealed record EnqueueResult(int Added, int Invalid, int Duplicate);

    /// <summary>
    /// 큐 순차 실행 상태 기계 (design D2, F1·F2·F3). IDownloader 에만 의존한다.
    /// UI 스레드 전용(design D2): 생성·호출·이벤트 모두 그 스레드. 실행 루프는 하나뿐이라 '진행' 항목은 최대 1개(Q1),
    /// 진행 이벤트는 Progress&lt;T&gt; 가 생성 스레드(UI)로 보낸다. 상태가 바뀌면 PropertyChanged(전체)로 Summary·IsPaused·IsHeld·HasUnfinished 를 알린다.
    /// </summary>
    public sealed class QueueRunner : INotifyPropertyChanged
    {
        /// <summary>진행 항목을 취소한 이유 — 취소 결과를 어느 상태로 둘지 정한다. 뒤에 둔 값이 앞 값을 덮는다(Stop): 삭제 &gt; Skip &gt; 일시정지</summary>
        private enum StopIntent { None, Pause, Skip, Remove }

        private static readonly PropertyChangedEventArgs AllChanged = new(string.Empty);

        private readonly IDownloader _downloader;
        private QueueItem? _current;
        private CancellationTokenSource? _cts;
        // 마지막으로 시작한 항목 실행(끝나면 완료된 Task). StopAllAsync 가 진행 항목이 끝나기를 기다릴 때 쓴다
        private Task _run = Task.CompletedTask;
        private StopIntent _intent;
        private bool _looping;
        private bool _isPaused;
        private int _holds;

        public QueueRunner(IDownloader downloader) => _downloader = downloader;

        public event PropertyChangedEventHandler? PropertyChanged;

        /// <summary>영상 하나 완료(기록 1건, F5). 같은 항목에서 이미 보낸 파일 경로면 내지 않는다</summary>
        public event Action<QueueItem, DownloadEvent.VideoDone>? VideoCompleted;

        /// <summary>항목 실행 1회가 끝남(결과 무관). 사유별 배너 등은 구독자가 한다</summary>
        public event Action<QueueItem, DownloadResult>? ItemFinished;

        /// <summary>큐가 모두 끝남(남은 대기·진행·일시 중지됨 없음): 목록의 완료 개수, 실패 개수(F2 알림)</summary>
        public event Action<int, int>? QueueDrained;

        /// <summary>실행 중 로그 한 줄(F10 로그 패널)</summary>
        public event Action<QueueItem, LogEntry>? LogWritten;

        public ObservableCollection<QueueItem> Items { get; } = new();

        /// <summary>전체 중지 또는 종료 실패로 일시정지됨(F2 요약 "[중지됨]", F3)</summary>
        public bool IsPaused
        {
            get => _isPaused;
            private set
            {
                _isPaused = value;
                Changed();
            }
        }

        /// <summary>도구 설치 중 보류됨(F2 "도구 설치 중 대기", 요약 줄 Queue_Held). Hold 횟수만큼 Release 해야 풀린다</summary>
        public bool IsHeld => _holds > 0;

        /// <summary>대기·진행·일시 중지됨 항목이 있음</summary>
        public bool HasUnfinished => Items.Any(i => i.IsActive);

        public QueueSummary Summary => new(
            Items.Count, Count(QueueItemState.Running), Count(QueueItemState.Paused), Count(QueueItemState.Waiting),
            Count(QueueItemState.Completed), Count(QueueItemState.Failed), Count(QueueItemState.Skipped));

        /// <summary>
        /// URL 들을 '대기' 항목으로 추가한다(F1·F5·F9 공통 진입점). 앞뒤 공백을 떼고 빈 줄은 무시,
        /// UrlInput.MaxLines 를 넘는 줄·UrlInput.IsHttpUrl 거부 → Invalid, URL 문자열과 포맷이 같은 활성 항목(이번 호출에서 넣은 것 포함)이 있으면 → Duplicate.
        /// </summary>
        public EnqueueResult Enqueue(IEnumerable<string> urls, DownloadOptions options, string source)
        {
            int added = 0, invalid = 0, duplicate = 0, lines = 0;
            var seen = Items.Where(i => i.IsActive).Select(i => (i.Url, i.Options.Format)).ToHashSet();
            foreach (string raw in urls)
            {
                string url = raw.Trim();
                if (url.Length == 0)
                    continue;
                if (++lines > UrlInput.MaxLines || !UrlInput.IsHttpUrl(url))
                    invalid++;
                else if (!seen.Add((url, options.Format)))
                    duplicate++;
                else
                {
                    Items.Add(new QueueItem(url, options, source));
                    added++;
                }
            }
            Trace.TraceInformation($"queue_enqueue source={source} added={added} invalid={invalid} duplicate={duplicate}");
            Changed();
            RunLoop();
            return new EnqueueResult(added, invalid, duplicate);
        }

        /// <summary>F3 Skip: 진행이면 프로세스를 끝내고, 대기·일시 중지됨이면 바로 '건너뜀'</summary>
        public void Skip(QueueItem item)
        {
            if (!item.CanSkip)
                return;
            Trace.TraceInformation($"queue_skip id={item.Id} state={item.State}");
            if (item == _current)
                Stop(StopIntent.Skip);
            else
                SetState(item, QueueItemState.Skipped);
        }

        /// <summary>F3 삭제: 목록에서 제거. 진행이면 프로세스를 먼저 끝내고 끝난 뒤 제거한다(종료 실패면 '실패'로 남김)</summary>
        public void Remove(QueueItem item)
        {
            Trace.TraceInformation($"queue_remove id={item.Id} state={item.State}");
            if (item == _current)
                Stop(StopIntent.Remove);
            else if (Items.Remove(item))
                Changed();
        }

        /// <summary>F3 재시도: 실패·건너뜀 → 제자리 '대기'</summary>
        public void Retry(QueueItem item)
        {
            if (!item.CanRetry)
                return;
            Trace.TraceInformation($"queue_retry id={item.Id} state={item.State}");
            item.Result = null;
            SetState(item, QueueItemState.Waiting);
            RunLoop();
        }

        /// <summary>F3 전체 중지: 큐 일시정지, 진행 항목은 프로세스를 끝내고 '일시 중지됨'(진행률 유지)</summary>
        public void StopAll()
        {
            Trace.TraceInformation($"queue_stop_all running={_current?.Id}");
            IsPaused = true;
            if (_current != null)
                Stop(StopIntent.Pause);
        }

        /// <summary>F8 종료: StopAll 후 진행 항목의 yt-dlp 가 끝날 때까지(DownloadService 종료 대기 상한까지) 기다리는 Task. 진행 항목이 없으면 완료된 Task</summary>
        public Task StopAllAsync()
        {
            StopAll();
            return _run;
        }

        /// <summary>
        /// F8 [폴더 바꾸기]: 대기·실패·건너뜀 항목 중 저장 폴더가 fromFolder 인(끝 구분자·대소문자 무시) 항목의 저장 폴더를 toFolder 로 바꾼다. 바꾼 개수.
        /// 항목 Options 는 그 항목 전용 복사본(QueueItem 생성자)이라 제자리에서 바꿔도 다른 항목·기본값에 번지지 않는다
        /// </summary>
        public int ChangeSavePath(string fromFolder, string toFolder)
        {
            string from = Path.TrimEndingDirectorySeparator(fromFolder);
            int changed = 0;
            foreach (QueueItem item in Items.Where(i => i.State is QueueItemState.Waiting or QueueItemState.Failed or QueueItemState.Skipped
                && string.Equals(Path.TrimEndingDirectorySeparator(i.Options.SavePath), from, StringComparison.OrdinalIgnoreCase)))
            {
                item.Options.SavePath = toFolder;
                changed++;
            }
            Trace.TraceInformation($"queue_change_save_path changed={changed}");
            return changed;
        }

        /// <summary>F3 재개: 일시정지 해제 → '일시 중지됨' 항목 먼저, 그다음 맨 위 '대기'</summary>
        public void Resume()
        {
            Trace.TraceInformation("queue_resume");
            IsPaused = false;
            RunLoop();
        }

        /// <summary>도구 설치 시작(design D2·F2): 보류 중엔 다음 항목을 시작하지 않는다. 진행 중 항목은 그대로 끝까지 받는다</summary>
        public void Hold()
        {
            _holds++;
            Trace.TraceInformation($"queue_hold holds={_holds}");
            Changed();
        }

        /// <summary>도구 설치 끝(성공·실패 무관): 마지막 보류가 풀리면 일시정지가 아닌 한 다음 항목을 시작한다. 보류가 없으면 무시</summary>
        public void Release()
        {
            if (_holds == 0)
                return;
            _holds--;
            Trace.TraceInformation($"queue_release holds={_holds}");
            Changed();
            RunLoop();
        }

        /// <summary>F3 완료 항목 정리: '완료'만 제거</summary>
        public void ClearFinished()
        {
            foreach (QueueItem item in Items.Where(i => i.State == QueueItemState.Completed).ToList())
                Items.Remove(item);
            Changed();
        }

        /// <summary>
        /// 실행 루프(하나만 돈다). 일시정지가 아니면 '일시 중지됨' 먼저, 없으면 맨 위 '대기'를 받는다. 실패해도 다음으로(F2).
        /// async void: UI 이벤트처럼 시작만 하고, 예상 못 한 예외는 디스패처의 처리되지 않은 예외로 올라간다
        /// </summary>
        private async void RunLoop()
        {
            if (_looping)
                return;
            _looping = true;
            bool ran = false;
            try
            {
                while (Next() is QueueItem item)
                {
                    ran = true;
                    _run = RunItemAsync(item);
                    await _run;
                }
            }
            finally
            {
                _looping = false;
            }
            if (ran && !HasUnfinished)
            {
                Trace.TraceInformation($"queue_drained completed={Count(QueueItemState.Completed)} failed={Count(QueueItemState.Failed)}");
                QueueDrained?.Invoke(Count(QueueItemState.Completed), Count(QueueItemState.Failed));
            }
        }

        private QueueItem? Next() =>
            IsPaused || IsHeld ? null
            : Items.FirstOrDefault(i => i.State == QueueItemState.Paused) ?? Items.FirstOrDefault(i => i.State == QueueItemState.Waiting);

        private async Task RunItemAsync(QueueItem item)
        {
            using var cts = new CancellationTokenSource();
            _current = item;
            _cts = cts;
            _intent = StopIntent.None;
            item.Result = null;
            SetState(item, QueueItemState.Running);
            Trace.TraceInformation($"queue_item_start id={item.Id} source={item.Source}");
            DownloadResult result;
            try
            {
                result = await _downloader.RunAsync(item.Options, item.Id, new Progress<DownloadEvent>(ev => OnEvent(item, ev)), cts.Token);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // 작업 단위(항목 1개) 경계(복구): 실행 결함이어도 이 항목만 '실패'로 끝내고 루프는 다음 항목으로(F2). 로그 패널에는 안내 문구만(스택은 Trace)
                Trace.TraceError($"queue_item_failed id={item.Id} error={ex}");
                LogWritten?.Invoke(item, new LogEntry("Queue_RunFailed", Array.Empty<object?>(), null));
                result = new DownloadResult(DownloadOutcome.Failed, DownloadFailureReason.ProcessError, null, null, 0, 0);
            }
            finally
            {
                _current = null;
                _cts = null;
            }
            Finish(item, result);
        }

        /// <summary>결과 → 항목 상태. 종료 실패면 '실패' + 큐 일시정지(Q1), 삭제 요청이면 제거, 취소면 취소 이유대로, 나머지는 결과대로</summary>
        private void Finish(QueueItem item, DownloadResult result)
        {
            item.Result = result;
            if (result.Reason == DownloadFailureReason.StopFailed)
            {
                Trace.TraceWarning($"queue_paused id={item.Id} reason=stop_failed");
                item.State = QueueItemState.Failed;
                IsPaused = true;
            }
            else if (_intent == StopIntent.Remove)
                Items.Remove(item);
            else
            {
                item.State = result.Outcome switch
                {
                    DownloadOutcome.Completed => QueueItemState.Completed,
                    DownloadOutcome.Failed => QueueItemState.Failed,
                    _ => _intent == StopIntent.Skip ? QueueItemState.Skipped : QueueItemState.Paused,
                };
            }
            Trace.TraceInformation($"queue_item_end id={item.Id} outcome={result.Outcome} reason={result.Reason} intent={_intent} state={item.State}");
            Changed();
            ItemFinished?.Invoke(item, result);
        }

        private void OnEvent(QueueItem item, DownloadEvent ev)
        {
            switch (ev)
            {
                case DownloadEvent.Progress p:
                    item.Stage = p.Stage;
                    item.Percent = p.Percent;
                    item.Speed = p.Speed;
                    item.Eta = p.Eta;
                    item.Index = p.Index;
                    item.Count = p.Count;
                    break;
                case DownloadEvent.VideoDone done when item.RecordedFiles.Add(done.FilePath):
                    VideoCompleted?.Invoke(item, done);
                    break;
                case DownloadEvent.Log log:
                    LogWritten?.Invoke(item, log.Entry);
                    break;
            }
        }

        /// <summary>진행 항목 취소 요청. 상태는 RunAsync 가 돌아온 뒤 Finish 가 정한다. 이미 더 강한 이유가 있으면 덮지 않는다(예: Skip 대기 중 전체 중지 → 건너뜀 유지)</summary>
        private void Stop(StopIntent intent)
        {
            if (intent > _intent)
                _intent = intent;
            _cts?.Cancel();
        }

        private void SetState(QueueItem item, QueueItemState state)
        {
            item.State = state;
            Changed();
        }

        private int Count(QueueItemState state) => Items.Count(i => i.State == state);

        private void Changed() => PropertyChanged?.Invoke(this, AllChanged);
    }
}
