using Newtonsoft.Json;

namespace ytDownloader.Models
{
    /// <summary>
    /// 기록 1건 = 완료된 영상 1개 (design D3, F5). history.json 의 items 원소. 필드 추가는 version 1 유지(없는 필드는 기본값).
    /// </summary>
    public sealed class HistoryRecord
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        /// <summary>개별 영상 URL(webpage_url). 재생목록 URL 이 아니다</summary>
        public string Url { get; set; } = string.Empty;

        public string Title { get; set; } = string.Empty;

        /// <summary>저장 파일 경로. 같은 경로는 기록에 한 번만(F5 중복 금지, 대소문자 무시)</summary>
        public string FilePath { get; set; } = string.Empty;

        public long? SizeBytes { get; set; }

        public DateTime FinishedAtUtc { get; set; }

        /// <summary>받을 때 포맷(파일에는 VideoFormat 정수 값)</summary>
        public VideoFormat Format { get; set; }

        /// <summary>받을 때 옵션 전체 스냅샷(다시 큐에 넣기용). Url 은 비운다 — 다시 넣을 때 위 Url 을 쓴다</summary>
        public DownloadOptions Options { get; set; } = new();

        /// <summary>`manual` | `scheduled:&lt;taskName&gt;`</summary>
        public string Source { get; set; } = "manual";

        /// <summary>영상 완료 이벤트와 그 큐 항목 옵션으로 기록을 만든다. 옵션은 복사본(Url 제외)이라 원본이 바뀌어도 기록은 그대로다</summary>
        public static HistoryRecord FromVideo(DownloadEvent.VideoDone done, DownloadOptions options, string source, DateTime finishedAtUtc)
        {
            // shortcut: DownloadOptions.Clone() 이 없어 JSON 왕복으로 복사(QueueItem 과 같음), 7단계에서 Clone() 이 생기면 교체
            var snapshot = JsonConvert.DeserializeObject<DownloadOptions>(JsonConvert.SerializeObject(options))!;
            snapshot.Url = string.Empty;
            return new HistoryRecord
            {
                Url = done.Url,
                Title = done.Title,
                FilePath = done.FilePath,
                SizeBytes = done.SizeBytes,
                FinishedAtUtc = finishedAtUtc,
                Format = options.Format,
                Options = snapshot,
                Source = source
            };
        }
    }
}
