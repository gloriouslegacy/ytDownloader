# ytDownloader/ (WPF 앱 본체)
역할: Windows용 yt-dlp 프런트엔드. 화면·다운로드·큐·예약·업데이트가 바뀔 때 수정된다
스택: .NET 8 WPF, C# 12. 진입점 App.xaml(.cs) → MainWindow. 코드비하인드 + UserControl(MVVM 없음, design D1·D9)
의존: Views → Services → Models 방향만(design 의존 방향 규칙). 외부 도구 yt-dlp·ffmpeg 프로세스, 작업 스케줄러(COM). 금지: Updater/ 직접 참조
| 경로 | 역할 |
|---|---|
| MainWindow.xaml(.cs) + MainWindow.*.cs | 메인 창 틀(입력 패널·탭·옵션 열·메뉴). partial: Options·Menu·Updates·Scheduled·Download(6단계까지 예약 호환) |
| Services/AppServices.cs | 합성 루트(설정·다운로더·QueueRunner·AppLog 생성·연결) |
| Views/InputPanel · QueueView(+QueueConverters) · LogPanel | URL 입력 / 큐 목록·조작 / 접히는 로그 |
| Views/ScheduleView(+ScheduleActions) | 예약 탭 |
| Services/QueueRunner.cs · UrlInput.cs | 순차 큐(중복·상태 전이) / URL 줄 해석·검사 |
| Services/DownloadService.cs · YtDlpArguments.cs · YtDlpOutputParser.cs · FolderProbe.cs | yt-dlp 1회 실행(ArgumentList) / 인자 / 출력 해석·판정 / 폴더 쓰기 검사 |
| Services/AppLog.cs · Localization/Loc.cs | LogEntry → 문구 / 리소스 문구 조회 Loc.T |
| Services/Tool·AppUpdateService · SettingsService · TaskSchedulerService | 업데이트 / %APPDATA% 설정 / 작업 스케줄러 |
| Models/ | QueueItem·DownloadEvent·FormatPreset·LogEntry·옵션·설정 |
| Themes/ | Dark·Light 색 사전(런타임 교체), Controls.Inputs·Lists(앱 범위 스타일) |
| Resources/Korean·English.xaml | 언어 사전(키 동일 유지) |
빌드: Windows `dotnet build ytDownloader.sln`. Linux 환경엔 dotnet 없음 — 정적 검증, CI(release.yml)는 최종에만
규칙: 사용자 문구는 Resources 키로만(ko·en 같은 키). 색은 Themes 키 + DynamicResource. yt-dlp 인자는 ArgumentList 토큰으로만
설계: docs/design/ui-revamp.md · 명세: docs/spec/ui-revamp.md · 단계: docs/roadmap.md
