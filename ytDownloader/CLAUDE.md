# ytDownloader/ (WPF 앱 본체)
역할: Windows용 yt-dlp 프런트엔드. 화면·다운로드·예약·업데이트가 바뀔 때 수정된다
스택: .NET 8 WPF, C# 12. 진입점 App.xaml(.cs) → MainWindow. 코드비하인드 + UserControl(MVVM 없음, design D1·D9)
의존: 외부 도구 yt-dlp·ffmpeg 프로세스, Windows 작업 스케줄러(COM). 금지: Updater/ 프로젝트 코드 직접 참조. Views → Services 방향만(design 의존 방향 규칙)
| 경로 | 역할 |
|---|---|
| MainWindow.xaml(.cs) | 메인 창(다운로드 탭·메뉴), 시작 시 업데이트, 예약 자동 실행 |
| Views/ScheduleView.xaml(.cs) | 예약 탭(목록·편집·삭제·새로고침). MainWindow 가 Initialize 로 상태 주입 |
| ScheduleSettingsWindow.xaml(.cs) | 예약 등록·편집 창 |
| AboutWindow / DefenderWarningWindow | 정보 창 / Defender 예외 경고 창 |
| Services/DownloadService.cs | yt-dlp 인자 조립·실행·취소 |
| Services/ToolUpdateService.cs · AppUpdateService.cs | 도구·앱 업데이트(설치형·포터블) |
| Services/SettingsService.cs | %APPDATA%\ytDownloader\ JSON 설정 |
| Services/TaskSchedulerService.cs | 작업 스케줄러 등록 |
| Models/ | 옵션·설정 모델 |
| Themes/Dark·LightTheme.xaml | 테마 색 사전(런타임 교체) |
| Themes/Controls.Inputs·Lists.xaml | 앱 범위 암시적 컨트롤 스타일(App.xaml 병합). TextBlock 스타일은 MainWindow 에 둠 |
| Resources/Korean·English.xaml | 언어 리소스 사전(DynamicResource 키) |
빌드: Windows에서 `dotnet build ytDownloader.sln`. 이 Linux 환경엔 dotnet 없음 — 정적 검증 후 CI(release.yml)는 최종에만
규칙: 사용자에게 보이는 문구는 Resources/*.xaml 키로만(ko·en 양쪽에 같은 키). 색은 Themes 키 + DynamicResource 로만
설계: docs/design/ui-revamp.md · 명세: docs/spec/ui-revamp.md · 단계: docs/roadmap.md
