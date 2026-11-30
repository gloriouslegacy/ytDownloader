using System.Diagnostics;
using System.IO;

namespace ytDownloader.Services
{
    /// <summary>
    /// 저장 폴더 생성·쓰기 가능 확인 (design 5-1, F2 "저장 폴더 쓰기 불가" 사전 검사)
    /// </summary>
    public static class FolderProbe
    {
        /// <summary>폴더가 없으면 만들고 임시 파일을 하나 써 본다(닫을 때 삭제). 실패하면 false, 원인은 Trace 경고 로그</summary>
        public static bool CanWrite(string folder, string correlationId)
        {
            if (string.IsNullOrWhiteSpace(folder))
                return false;

            try
            {
                Directory.CreateDirectory(folder);
                string probe = Path.Combine(folder, $".ytd_probe_{Guid.NewGuid():N}.tmp");
                using (new FileStream(probe, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1, FileOptions.DeleteOnClose)) { }
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                Trace.TraceWarning($"folder_probe_failed id={correlationId} error={ex}");
                return false;
            }
        }
    }
}
