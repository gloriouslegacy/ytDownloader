# Updater/ (포터블 업데이트 실행기, Updater.exe)
역할: 본 앱(AppUpdateService)이 내려받은 zip 을 설치 폴더에 풀고 본 앱을 다시 실행한다. 포터블 설치에서만 쓰인다
스택: .NET 8 WPF, C# 12. 단독 실행 파일(본 앱과 프로젝트 참조 없음)
진입: `Updater.exe <zipPath> <installDir> <targetExe>` — 인자 3개 형식은 공개 진입점이라 바꾸지 않는다(이전 버전 본 앱이 부른다)
의존: 본 앱 코드 참조 금지. 본 앱과 공유하는 것은 `%AppData%\ytDownloader\settings.json`(읽기만, Language) 하나
| 경로 | 역할 |
|---|---|
| App.xaml.cs | 인자 해석, 압축 해제·복사, 재시작, 디버그 로그 |
| UpdateWindow.xaml(.cs) | 진행 상태 창 |
규칙: 사용자 문구는 Updater 안 문구 표(ko·en 같은 키)로만, 언어는 settings.json Language("en" 외엔 한국어). 디버그 로그는 영문 이벤트 형식 `[LEVEL] event key=value`. 주석은 한국어
빌드: Windows `dotnet build ytDownloader.sln`. Linux 환경엔 dotnet 없음 — 정적 검증, CI(release.yml)로 빌드
명세: docs/spec/updater-docs.md F1
