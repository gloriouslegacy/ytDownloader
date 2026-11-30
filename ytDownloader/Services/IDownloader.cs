using ytDownloader.Models;

namespace ytDownloader.Services
{
    /// <summary>
    /// 다운로드 실행 계약 (design D2, 외부 프로세스 I/O 경계). 한 번에 URL 하나를 받고 끝날 때까지 기다린다.
    /// 취소(ct)는 예외가 아니라 Outcome=Cancelled(종료 실패면 Failed + StopFailed)로 돌려준다(F3).
    /// </summary>
    public interface IDownloader
    {
        Task<DownloadResult> RunAsync(DownloadOptions options, string correlationId, IProgress<DownloadEvent> events, CancellationToken ct);
    }
}
