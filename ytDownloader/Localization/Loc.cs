using System.Windows;

namespace ytDownloader.Localization
{
    /// <summary>
    /// 언어 리소스 문구 조회(design D8). UI 스레드에서만 호출한다
    /// </summary>
    internal static class Loc
    {
        /// <summary>
        /// 현재 언어 리소스(Resources/*.xaml)의 문구 조회. 키가 없으면 키를 그대로 보여 누락이 드러나게 한다
        /// </summary>
        internal static string T(string key, params object?[] args) =>
            string.Format(Application.Current.TryFindResource(key) as string ?? key, args);
    }
}
