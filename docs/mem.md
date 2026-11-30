# 세션 메모 (갱신 2026-11-30 · 커밋 d6f9d53 기준)

## 끝낸 것
- UI 개편 0~10단계 완료 → v1.0.0 정식 릴리스(docs/roadmap.md)
- Updater 문구 ko·en(settings.json Language)·로그 영문화·zip slip 차단·종료 Dispatcher (docs/spec/updater-docs.md F1)
- TECHNICAL.md·README.md 개편 후 기준으로 재작성(F2). CI 통과(run 46405294910, v0.0.0-dev 갱신)

## 열린 것
- Windows 실측 미완(사용자가 차후 진행): yt-dlp 템플릿·종료 코드 101·-P home:·after_move·트레이 풍선·시스템 테마·schtasks 파싱·explorer /select·SHA-256 설치·Updater en/ko 화면
- Updater 낮음 결함: 제외 규칙(tools/·updater/·Updater.exe)을 정규화 전 이름으로 검사, 로그 값 따옴표 없음, %TEMP% 쓰기 실패 시 시작 예외, update_failed_stack 중복
- README.pdf·jpeg 는 개편 전 내용. ScheduleSettingsWindow.xaml.cs 473줄(예산 초과)
- 앱 manifest requireAdministrator vs 설치형 PrivilegesRequired=lowest 충돌 여부 모름

## 다음에
- 사용자 Windows 실행 결과로 버그 수정, 필요하면 v1.0.1 태그
