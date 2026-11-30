using System.Globalization;

namespace ytDownloader.Services
{
    /// <summary>
    /// URL 입력 해석 (F1, design D2, 순수 코드): 줄 분리와 http·https 검사. 큐 추가와 실행 전 사전 검사가 같은 검사를 쓴다.
    /// </summary>
    public static class UrlInput
    {
        /// <summary>한 번에 받는 줄 수 상한(F1). 넘는 줄은 잘못된 줄로 센다</summary>
        public const int MaxLines = 1000;

        /// <summary>한 줄 길이 상한(F1)</summary>
        public const int MaxLength = 2048;

        /// <summary>Lines 가 나누는 입력 길이 상한: MaxLines 줄 × (MaxLength + 줄바꿈 2자)</summary>
        private const int MaxTextLength = MaxLines * (MaxLength + 2);

        /// <summary>상한을 넘은 나머지 자리. 제어 문자라 IsHttpUrl 이 항상 거부 → Enqueue 가 잘못된 줄 1개로 센다</summary>
        private const string OverflowLine = "\0";

        /// <summary>
        /// 여러 줄 입력 → 앞뒤 공백을 뗀 비어 있지 않은 줄들. 결과가 비면 입력이 빈 것(F1 "버튼 비활성").
        /// 입력이 MaxTextLength 를 넘으면 그 안의 마지막 줄바꿈까지만 나누고, 나머지(걸친 줄 포함)는 나누지 않고 잘못된 줄 1개(OverflowLine)로 둔다
        /// </summary>
        public static IReadOnlyList<string> Lines(string? text)
        {
            text ??= string.Empty;
            if (text.Length <= MaxTextLength)
                return Split(text);
            int cut = text.LastIndexOf('\n', MaxTextLength - 1) + 1;
            return [.. Split(text[..cut]), OverflowLine];
        }

        private static string[] Split(string text) =>
            text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        /// <summary>
        /// http:// 또는 https:// 로 시작(대소문자 무시)하는 MaxLength 이하의 절대 URL 이고, 호스트가 있으며
        /// 사용자정보(user:pass@)·공백(줄·문단 구분자 포함)·제어 문자·유니코드 형식 문자(방향 제어·폭 없는 문자 등)가 없으면 true(한 줄에 URL 하나, F1)
        /// </summary>
        public static bool IsHttpUrl(string line) =>
            line.Length <= MaxLength
            && (line.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || line.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            && !line.Any(c => char.IsWhiteSpace(c) || char.IsControl(c) || char.GetUnicodeCategory(c) == UnicodeCategory.Format)
            && Uri.TryCreate(line, UriKind.Absolute, out Uri? uri)
            && uri.Host.Length > 0
            && uri.UserInfo.Length == 0;
    }
}
