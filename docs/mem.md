# 세션 메모 (갱신 2026-11-30 · 커밋 4b7ad54 기준)

## 끝낸 것
- 요구사항·명세(F1~F10)·구조안·로드맵 확정(docs/requirements·spec·design/ui-revamp.md, docs/roadmap.md). 목업 prototype/ 승인
- 단계 0~3 완료·main 커밋 4b7ad54(결함 정리, 구조 분할, DownloadService 재작성·인자 주입 차단·경로 검증)

## 열린 것
- 사용자 지시: 4~10단계 끝나면 main 푸시 + v* 태그로 CI 빌드·릴리스까지 진행(버전 번호는 그때 사용자 확인). CI 는 최종 1~2회만
- Windows 실측 [추정]: yt-dlp 템플릿 출력·종료 코드 101·-P home:·`--` 뒤 URL·after_move 이미 받은 파일·트레이 풍선
- 단일 영상 DoneCount 0 → "새 영상 없음" 표시(실측 뒤 재검토)
- 남은 하드코딩 한국어: DownloadService.LogMessage, AboutWindow, TaskSchedulerService 주기(10단계)

## 다음에
- 4단계 진행 중: 4a 모델+QueueRunner+UrlInput → 4b InputPanel·QueueView·LogPanel → 4c AppServices·MainWindow 연결 (design 5-4)
