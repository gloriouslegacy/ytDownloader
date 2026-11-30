namespace ytDownloader.Models
{
    /// <summary>
    /// 포맷 프리셋 표 (design D10, V1).
    /// 새 프리셋 = VideoFormat 값(끝에만 추가) + 이 표 한 줄 + Resources/Korean·English.xaml 키.
    /// Args 의 각 원소는 yt-dlp 인자 토큰 1개(따옴표 없음, ProcessStartInfo.ArgumentList 한 칸).
    /// </summary>
    /// <param name="Id">저장 값(settings·예약 설정의 int)</param>
    /// <param name="ResourceKey">표시 문구 리소스 키</param>
    /// <param name="FileSuffix">출력 파일명 꼬리(%(title)s_시각_꼬리.%(ext)s)</param>
    /// <param name="IsAudio">오디오 프리셋 여부</param>
    /// <param name="RequiresFfmpeg">ffmpeg 필요 여부(병합·오디오 추출·썸네일 임베드)</param>
    /// <param name="Args">포맷 인자</param>
    /// <param name="ArgsWithoutFfmpeg">ffmpeg 없을 때 대안 인자(병합 없는 단일 파일). null 이면 ffmpeg 없을 때 실패(F2)</param>
    public sealed record FormatPreset(
        VideoFormat Id,
        string ResourceKey,
        string FileSuffix,
        bool IsAudio,
        bool RequiresFfmpeg,
        string[] Args,
        string[]? ArgsWithoutFfmpeg)
    {
        /// <summary>콤보 표시 순서 = VideoFormat 값 순서</summary>
        public static IReadOnlyList<FormatPreset> All { get; } = new[]
        {
            new FormatPreset(VideoFormat.BestVideo, "Format_BestVideo", "best", false, true,
                new[] { "-f", "bestvideo+bestaudio", "--merge-output-format", "mp4" }, null),
            new FormatPreset(VideoFormat.Video1080p, "Format_Video1080p", "1080p", false, true,
                new[] { "-f", "bestvideo[height=1080]+bestaudio/best[height=1080]", "--merge-output-format", "mp4" },
                new[] { "-f", "best[height=1080]" }),
            new FormatPreset(VideoFormat.Video720p, "Format_Video720p", "720p", false, true,
                new[] { "-f", "bestvideo[height=720]+bestaudio/best[height=720]", "--merge-output-format", "mp4" },
                new[] { "-f", "best[height=720]" }),
            new FormatPreset(VideoFormat.Video480p, "Format_Video480p", "480p", false, true,
                new[] { "-f", "bestvideo[height=480]+bestaudio/best[height=480]", "--merge-output-format", "mp4" },
                new[] { "-f", "best[height=480]" }),
            new FormatPreset(VideoFormat.AudioMP3, "Format_AudioMP3", "audio_mp3", true, true,
                new[] { "--extract-audio", "--audio-format", "mp3", "--audio-quality", "0", "--embed-thumbnail", "--add-metadata" }, null),
            new FormatPreset(VideoFormat.AudioBest, "Format_AudioBest", "audio_best", true, true,
                new[] { "--extract-audio", "--audio-format", "best", "--embed-thumbnail", "--add-metadata" }, null),
            new FormatPreset(VideoFormat.AudioFLAC, "Format_AudioFLAC", "audio_flac", true, true,
                new[] { "--extract-audio", "--audio-format", "flac", "--embed-thumbnail", "--add-metadata" }, null),
        };
    }
}
