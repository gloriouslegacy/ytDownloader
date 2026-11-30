using ytDownloader.Localization;
using ytDownloader.Models;

namespace ytDownloader.Services
{
    /// <summary>
    /// 로그 창에 쓰는 단일 경로 (design D8). 키 항목은 Loc 로 현재 언어 문구로, 원문 줄은 그대로 쓴다.
    /// Loc 를 쓰므로 UI 스레드에서만 호출한다(의존 방향 규칙 2 의 예외)
    /// </summary>
    internal sealed class AppLog
    {
        private readonly Action<string> _write;

        /// <param name="write">로그 창에 한 줄 쓰기</param>
        public AppLog(Action<string> write) => _write = write;

        public void Write(LogEntry entry) => _write(entry.Text ?? Loc.T(entry.Key!, entry.Args));
    }
}
