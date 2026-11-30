using System.IO;

namespace ytDownloader.Services.Tools
{
    /// <summary>
    /// 실행 폴더 tools\ 아래 도구 경로
    /// </summary>
    public class ToolPaths
    {
        private readonly string _toolsPath;
        private readonly string _ytdlpPath;
        private readonly string _ffmpegPath;

        public string ToolsPath => _toolsPath;
        public string YtDlpPath => _ytdlpPath;
        public string FfmpegPath => _ffmpegPath;

        public ToolPaths()
        {
            _toolsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools");
            _ytdlpPath = Path.Combine(_toolsPath, "yt-dlp.exe");
            _ffmpegPath = Path.Combine(_toolsPath, "ffmpeg.exe");

            // tools 폴더가 없으면 생성
            if (!Directory.Exists(_toolsPath))
            {
                Directory.CreateDirectory(_toolsPath);
            }
        }
    }
}
