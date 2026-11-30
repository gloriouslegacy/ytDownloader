namespace ytDownloader.Models
{
    /// <summary>
    /// 로그 항목 1개 (design D8). 앱 안내 문구는 리소스 키 + 인자(AppLog 가 UI 스레드에서 Loc 로 문자열화),
    /// yt-dlp 원문 줄은 Raw(text).
    /// </summary>
    /// <param name="Key">리소스 키. 원문 줄이면 null</param>
    /// <param name="Args">키 문구의 인자</param>
    /// <param name="Text">yt-dlp 원문 줄. 키 항목이면 null</param>
    public sealed record LogEntry(string? Key, object?[] Args, string? Text)
    {
        public static LogEntry Raw(string text) => new(null, Array.Empty<object?>(), text);
    }
}
