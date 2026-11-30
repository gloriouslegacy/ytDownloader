namespace ytDownloader.Models
{
    /// <summary>다운로드 단계(F2): 다운로드 / 변환(병합·오디오 추출 등 후처리)</summary>
    public enum DownloadStage { Download, Convert }

    /// <summary>
    /// IDownloader 실행 중 이벤트 3종 (design D2). 사용자 문구 없이 데이터만 담는다(문구는 UI 가 Loc 로).
    /// </summary>
    public abstract record DownloadEvent
    {
        /// <summary>
        /// 진행 상황. Percent=null 이면 진행 막대 불확정(F2 변환 단계). Speed·Eta 는 yt-dlp 표기 그대로(예: "1.23MiB/s", "00:07"), 모르면 null.
        /// Index/Count 는 재생목록 "n/N 영상"(단일 영상이면 null).
        /// </summary>
        public sealed record Progress(DownloadStage Stage, double? Percent, string? Speed, string? Eta, int? Index, int? Count) : DownloadEvent;

        /// <summary>
        /// 영상 하나 완료(기록 1건 단위, F5). SizeBytes 는 출력 줄에 없어 파서는 null 로 두고 실행 쪽이 파일에서 채운다.
        /// </summary>
        public sealed record VideoDone(string Url, string Title, string FilePath, long? SizeBytes) : DownloadEvent;

        /// <summary>로그 한 줄(해석 못 한 yt-dlp 줄 포함)</summary>
        public sealed record Log(LogEntry Entry) : DownloadEvent;
    }

    /// <summary>실행 결과 구분(F2·F3)</summary>
    public enum DownloadOutcome { Completed, Failed, Cancelled }

    /// <summary>실패 사유(F1·F2·F3). 문구는 UI 가 사유별 리소스 키로 고른다. InvalidUrl·UnknownFormat 은 사전 검사 거부(UrlInput.IsHttpUrl 거부 — http·https 아님·너무 김·사용자정보·공백·제어·형식 문자 / 프리셋 표에 없는 포맷)</summary>
    public enum DownloadFailureReason { None, YtDlpMissing, FfmpegMissing, FolderNotWritable, ProcessError, StopFailed, InvalidUrl, UnknownFormat }

    /// <summary>
    /// 한 번의 실행 결과 (design D2).
    /// </summary>
    /// <param name="ExitCode">yt-dlp 종료 코드. 실행 전 사전 검사에서 끝났으면 null</param>
    /// <param name="LastErrorLine">마지막 "ERROR:" 줄(F2 "사유에 마지막 오류 줄"), 없으면 null</param>
    /// <param name="DoneCount">완료된 영상 수(VideoDone 개수)</param>
    /// <param name="FailedVideoCount">재생목록에서 실패한 영상 수(F2 "실패 n개"), 단일 영상이면 0</param>
    public sealed record DownloadResult(
        DownloadOutcome Outcome,
        DownloadFailureReason Reason,
        int? ExitCode,
        string? LastErrorLine,
        int DoneCount,
        int FailedVideoCount);
}
