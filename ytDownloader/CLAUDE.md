# ytDownloader/ (WPF 앱 본체)
역할: Windows용 yt-dlp 프런트엔드. 화면·다운로드·큐·기록·예약·업데이트가 바뀔 때 수정된다
스택: .NET 8 WPF, C# 12. 코드비하인드 + UserControl(MVVM 없음, design D1·D9)
의존: Views → Services → Models 방향만(design 의존 방향 규칙). 외부 도구 yt-dlp·ffmpeg(tools\), 작업 스케줄러(COM). 금지: Updater/ 직접 참조
| 경로 | 역할 |
|---|---|
| App.xaml.cs | 시작 분기: `--scheduled` 면 ScheduledRun(창 없음), 아니면 MainWindow |
| MainWindow.xaml(.cs) + MainWindow.*.cs | 메인 창 틀(입력 패널·탭·옵션 열·메뉴). partial: Options·Menu·Updates |
| Services/AppServices.cs | 합성 루트(설정·다운로더·QueueRunner·HistoryStore·AppLog). MainWindow·ScheduledRun 이 각자 생성 |
| Services/ScheduledRun.cs · Notifier.cs | 예약 실행(큐→기록→예약 로그→종료) / 트레이 풍선(WinForms 완전 수식) |
| Views/InputPanel · QueueView(+QueueConverters) · LogPanel | URL 입력 / 큐 목록·조작 / 접히는 로그 |
| Views/HistoryView · Services/HistoryStore.cs | 기록 탭 / history.json(Mutex, 최대 500) |
| Views/ScheduleView(+ScheduleActions) | 예약 탭 |
| Services/QueueRunner.cs · UrlInput.cs | 순차 큐(중복·상태 전이) / URL 줄 해석·검사 |
| Services/DownloadService.cs · YtDlpArguments.cs · YtDlpOutputParser.cs · FolderProbe.cs | yt-dlp 1회 실행(ArgumentList) / 인자 / 출력 해석·판정 / 폴더 쓰기 검사 |
| Services/AppLog.cs · Localization/Loc.cs | LogEntry → 문구 / 리소스 문구 조회 Loc.T |
| Services/Tool·AppUpdateService · SettingsService · TaskSchedulerService | 업데이트 / %APPDATA% 설정 / 작업 스케줄러 |
| Models/ | QueueItem·HistoryRecord·DownloadEvent·FormatPreset·LogEntry·옵션·설정 |
| Themes/ · Resources/ | Dark·Light 색 사전 + Controls 스타일 / Korean·English 언어 사전(키 동일) |
빌드: Windows `dotnet build ytDownloader.sln`. Linux 환경엔 dotnet 없음 — 정적 검증, CI(release.yml)는 최종에만
규칙: 사용자 문구는 Resources 키로만(ko·en 같은 키). 색은 Themes 키 + DynamicResource. yt-dlp 인자는 ArgumentList 토큰으로만. 기록 파일 내용은 비신뢰(경로는 현재 저장 폴더 하위만)
설계: docs/design/ui-revamp.md · 명세: docs/spec/ui-revamp.md · 단계: docs/roadmap.md
