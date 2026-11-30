# ytDownloader/ (WPF 앱 본체)
역할: Windows용 yt-dlp 프런트엔드. 화면·다운로드·큐·기록·예약·업데이트가 바뀔 때 수정된다
스택: .NET 8 WPF, C# 12. 코드비하인드 + UserControl(MVVM 없음, design D1·D9)
의존: Views → Services → Models 방향만(design 의존 방향 규칙). 외부 도구 yt-dlp·ffmpeg(tools\), 작업 스케줄러(schtasks.exe). 금지: Updater/ 직접 참조
| 경로 | 역할 |
|---|---|
| App.xaml.cs | 시작 분기(`--scheduled` → ScheduledRun, 아니면 MainWindow), 테마(시스템 추종)·언어 |
| MainWindow.xaml(.cs) + MainWindow.*.cs | 메인 창(배너·입력·Options·탭·메뉴·종료 확인). partial: Options·Menu·Updates |
| SettingsWindow + Views/Settings/(GeneralTab·ToolsTab·AboutView) | 설정 창(즉시 저장, 닫기 하나) |
| Services/AppServices.cs | 합성 루트(설정·다운로더·QueueRunner·HistoryStore·AppStateStore·UpdateChecker·AppLog) |
| Services/ScheduledRun.cs · Notifier.cs | 예약 실행(큐→기록→예약 로그→종료) / 트레이 풍선(WinForms 완전 수식) |
| Views/InputPanel · QueueView(+QueueConverters) · LogPanel · DownloadOptionsEditor · BannerHost | 입력 / 큐 / 로그 / 이번 옵션 / 배너 3종 |
| Views/HistoryView · Services/HistoryStore.cs | 기록 탭 / history.json(Mutex, 최대 500) |
| Views/ScheduleView(+ScheduleActions) · ScheduleSettingsWindow · Services/TaskSchedulerService.cs | 예약 탭 / 예약 등록 창 / 작업 스케줄러(schtasks) |
| Services/QueueRunner.cs · UrlInput.cs | 순차 큐(중복·상태 전이·Hold) / URL 해석·검사 |
| Services/DownloadService.cs · YtDlpArguments.cs · YtDlpOutputParser.cs · FolderProbe.cs | yt-dlp 1회 실행(ArgumentList) / 인자 / 출력 해석·판정 / 폴더 쓰기 검사 |
| Services/UpdateChecker.cs · AppUpdateService.cs · Tools/(YtDlpTool·FfmpegTool·ToolPaths·ToolIo) · BannerService.cs | 확인 정책(앱 매 시작·도구 24h) / 앱 업데이트 / 도구 확인·설치(SHA-256 검증) / 배너 상태 |
| Services/AppLog.cs · AppStateStore.cs · SettingsService.cs · Localization/Loc.cs | 로그 문구화 / state.json / 설정 / 문구 조회 |
| Models/ · Themes/ · Resources/ | 모델 / 색·스타일 사전 / Korean·English(키 동일) |
빌드: Windows `dotnet build ytDownloader.sln`. Linux 환경엔 dotnet 없음 — 정적 검증, CI(release.yml)로 빌드
규칙: 사용자 문구는 Resources 키로만(ko·en 같은 키, Services/ 는 LogEntry 키만 — Loc 금지). 색은 Themes 키 + DynamicResource. yt-dlp 인자는 ArgumentList 토큰만. 기록·설정 파일 경로 값은 비신뢰(검사 후 사용)
설계: docs/design/ui-revamp.md · 명세: docs/spec/ui-revamp.md · 단계: docs/roadmap.md · 실행기: Updater/CLAUDE.md
