using System.Collections.ObjectModel;
using System.Diagnostics;

namespace ytDownloader.Services
{
    /// <summary>배너 종류(F8). 이 순서대로 위에서부터 보인다</summary>
    public enum BannerKind { ToolMissing, AppUpdate, FolderNotWritable }

    /// <summary>
    /// 배너 1개의 원인(F8). Args: ToolMissing = 없는 도구 이름들("ffmpeg"·"yt-dlp", 이름순), AppUpdate = UpdateCheckResult 1개, FolderNotWritable = 폴더 경로 1개.
    /// 문구는 화면(BannerHost)이 Args 로 만든다
    /// </summary>
    public sealed record Banner(BannerKind Kind, IReadOnlyList<object> Args);

    /// <summary>
    /// 배너 목록과 닫힘 규칙(design D6, F8). 종류당 1개. 닫으면(Dismiss) Clear 전까지 같은 원인으로는 다시 뜨지 않고,
    /// 원인이 없어졌다 다시 생기거나(Clear 후 Show) 원인이 바뀌면(Args 가 다름) 다시 뜬다. 다음 실행은 새로 계산한다(메모리만). UI 스레드 전용
    /// </summary>
    public sealed class BannerService
    {
        private readonly Dictionary<BannerKind, Banner> _causes = new();
        private readonly HashSet<BannerKind> _dismissed = new();

        /// <summary>지금 보이는 배너(닫힌 것 제외), BannerKind 순</summary>
        public ObservableCollection<Banner> Items { get; } = new();

        /// <summary>지금 원인(닫혀 숨은 것 포함). 원인이 없으면 null</summary>
        public Banner? Current(BannerKind kind) => _causes.GetValueOrDefault(kind);

        /// <summary>원인 등록·갱신. 같은 원인으로 닫혀 있으면 숨긴 채 둔다</summary>
        public void Show(BannerKind kind, params object[] args)
        {
            if (_dismissed.Contains(kind) && _causes[kind].Args.SequenceEqual(args))
                return;
            var banner = new Banner(kind, args);
            _causes[kind] = banner;
            _dismissed.Remove(kind);
            Remove(kind);
            Items.Insert(Items.Count(b => b.Kind < kind), banner);
            // 인자(폴더 경로 등 개인정보 가능)는 남기지 않는다
            Trace.TraceInformation($"banner_show kind={kind}");
        }

        /// <summary>원인이 없어짐: 숨김을 풀고 목록에서 뺀다(다음 Show 는 다시 보인다)</summary>
        public void Clear(BannerKind kind)
        {
            if (!_causes.Remove(kind))
                return;
            _dismissed.Remove(kind);
            Remove(kind);
            Trace.TraceInformation($"banner_clear kind={kind}");
        }

        /// <summary>사용자가 닫음: 원인은 두고 Clear 또는 다른 원인의 Show 전까지 숨긴다</summary>
        public void Dismiss(BannerKind kind)
        {
            if (!_causes.ContainsKey(kind) || !_dismissed.Add(kind))
                return;
            Remove(kind);
            Trace.TraceInformation($"banner_dismiss kind={kind}");
        }

        private void Remove(BannerKind kind)
        {
            if (Items.FirstOrDefault(b => b.Kind == kind) is Banner shown)
                Items.Remove(shown);
        }
    }
}
