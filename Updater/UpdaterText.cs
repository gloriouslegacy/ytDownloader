using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace Updater
{
    // 사용자 문구 표(ko·en 같은 키)와 언어 선택. 언어는 본 앱 settings.json 의 Language("en" 외엔 한국어)
    internal static class UpdaterText
    {
        private const long MaxSettingsBytes = 1024 * 1024;

        private static readonly Dictionary<string, string> Ko = new()
        {
            ["Title"] = "업데이트 중",
            ["Preparing"] = "업데이트 준비 중...",
            ["BadArgs"] = "잘못된 인자 개수입니다. 예상: 3개, 실제: {0}개",
            ["ZipMissing"] = "업데이트 ZIP 파일이 존재하지 않습니다.",
            ["Extracting"] = "업데이트 파일 압축 해제 중...",
            ["ZipEmpty"] = "ZIP 파일이 비어 있습니다.",
            ["Processing"] = "파일 처리 중... ({0}/{1})",
            ["Done"] = "업데이트 완료. 프로그램을 다시 시작합니다.",
            ["Error"] = "오류 발생: {0}",
        };

        private static readonly Dictionary<string, string> En = new()
        {
            ["Title"] = "Updating",
            ["Preparing"] = "Preparing update...",
            ["BadArgs"] = "Invalid number of arguments. Expected: 3, actual: {0}",
            ["ZipMissing"] = "The update ZIP file does not exist.",
            ["Extracting"] = "Extracting update files...",
            ["ZipEmpty"] = "The ZIP file is empty.",
            ["Processing"] = "Processing files... ({0}/{1})",
            ["Done"] = "Update complete. Restarting the program.",
            ["Error"] = "An error occurred: {0}",
        };

        private static Dictionary<string, string> _table = Ko;

        public static string Get(string key, params object[] args) =>
            args.Length == 0 ? _table[key] : string.Format(_table[key], args);

        // 설정 파일은 읽기만 한다. 파일 없음·1MB 초과·읽기·파싱 실패는 한국어로 계속(실패는 logWarn 한 줄)
        public static void Load(Action<string> logWarn)
        {
            string path = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ytDownloader", "settings.json");
            try
            {
                var info = new FileInfo(path);
                if (!info.Exists)
                    return;
                if (info.Length > MaxSettingsBytes)
                {
                    logWarn($"settings_read_failed path={path} reason=too_large bytes={info.Length}");
                    return;
                }

                using var doc = JsonDocument.Parse(File.ReadAllText(path));
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object
                    && root.TryGetProperty("Language", out var language)
                    && language.ValueKind == JsonValueKind.String
                    && language.GetString() == "en")
                    _table = En;
            }
            catch (Exception ex)
            {
                logWarn($"settings_read_failed path={path} error={ex.GetType().Name}: {ex.Message}");
            }
        }
    }
}
