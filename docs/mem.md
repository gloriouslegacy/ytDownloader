# 세션 메모 (갱신 2026-11-30 · 커밋 v1.0.0 태그 기준)

## 끝낸 것
- UI 개편 0~10단계 완료(docs/roadmap.md), 명세 F1~F10·구조안 docs/design/ui-revamp.md
- CI 빌드 통과(3회째, 수정 2건: App 패턴 문법, QueueRunner System.IO) → v1.0.0 정식 릴리스 생성(setup.exe·zip 3종)
- 확인용 v0.0.0-dev 프리릴리스도 GitHub 에 남아 있음

## 열린 것
- Windows 실측 미완: yt-dlp 템플릿 출력·종료 코드 101·-P home:·`--` 뒤 URL·after_move(이미 받은 파일)·트레이 풍선·시스템 테마 감지·schtasks 출력 파싱·explorer /select·SHA-256 검증 실제 설치
- 단일 영상 DoneCount 0 → "새 영상 없음" 표시(실측 뒤 재검토)
- Updater/ 프로젝트 한국어 하드코딩 35건(범위 밖), ScheduleSettingsWindow.xaml.cs 473줄(예산 초과)
- TECHNICAL.md·README 는 개편 전 내용

## 다음에
- 사용자 Windows 실행 확인 결과에 따라 버그 수정, 필요하면 v0.0.0-dev 프리릴리스 정리
