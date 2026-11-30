# 세션 메모 (갱신 2026-11-30 · 커밋 bdc2bcc 기준, 아래 변경 전부 미커밋)

## 끝낸 것
- 요구사항·명세(F1~F10)·구조안·로드맵 확정(docs/requirements·spec·design/ui-revamp.md, docs/roadmap.md). 목업 prototype/ 승인
- 단계 0~3 완료: 결함 4건, 스타일·ScheduleView·Loc 이동, FormatPreset·YtDlpArguments, MainWindow partial 분할(182줄+6), DownloadService 단발화(IDownloader·파서·FolderProbe·AppLog), 인자 주입 차단(ArgumentList·URL 검사·-P/-o), 실행 안정성, 출력 경로 검증
- 모든 발주 reviewer 충족(인자·경로 관련은 security-reviewer 병행)

## 열린 것
- 빌드 미검증: CI(release.yml) 최종 1~2회만. Windows 실측 [추정] 목록: yt-dlp 템플릿 출력·종료 코드 101·-P home:·`--` 뒤 URL·after_move 이미 받은 파일·트레이 풍선
- 단일 영상 DoneCount 0 → "새 영상 없음" 표시(실측 뒤 재생목록 여부를 결과에 넣을지)
- DownloadFailureReason 에 InvalidUrl·UnknownFormat 값 없음(ProcessError + 로그 키로 대신) — 4단계에서
- 남은 하드코딩 한국어: DownloadService.LogMessage, AboutWindow, TaskSchedulerService 주기(10단계)

## 다음에
- 4단계(큐): 4a 모델+QueueRunner+UrlInput → 4b InputPanel·QueueView·LogPanel → 4c AppServices·MainWindow 연결 (design 5-4)
