namespace ytDownloader.Models
{
    /// <summary>
    /// 창·런타임 상태 = state.json 내용 통째 (design D5). 사용자 선호가 아니라 settings.json 과 따로 둔다. 파일에 없는 필드는 기본값.
    /// 예약 프로세스는 창 필드를 쓰지 않는다(ToolsInstalledUtc 만).
    /// </summary>
    public sealed class AppState
    {
        public const double DefaultWidth = 900;
        public const double DefaultHeight = 640;

        /// <summary>마지막 보통(최대화 아님) 창 위치. 없으면 주 모니터 가운데</summary>
        public double? WindowLeft { get; set; }
        public double? WindowTop { get; set; }
        public double WindowWidth { get; set; } = DefaultWidth;
        public double WindowHeight { get; set; } = DefaultHeight;
        public bool IsMaximized { get; set; }

        /// <summary>Options(F4)·로그 패널(F10) 펼침. 기본 접힘</summary>
        public bool OptionsExpanded { get; set; }
        public bool LogPanelExpanded { get; set; }

        // 아래는 9단계(design D6 UpdateChecker)에서 쓴다: 도구 확인 시각·확인 결과 캐시·첫 실행 도구 설치 기록(F7)
        public DateTime? LastToolCheckUtc { get; set; }
        public string? LastKnownYtDlp { get; set; }
        public string? LastKnownFfmpeg { get; set; }
        public DateTime? ToolsInstalledUtc { get; set; }
    }
}
