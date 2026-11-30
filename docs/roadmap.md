# 로드맵 — UI 개편 (Mac 버전 정렬)

근거: docs/requirements/ui-revamp.md · docs/spec/ui-revamp.md (F1~F10) · docs/design/ui-revamp.md (5-4 구현 순서)
검증 방식: 이 환경에 dotnet 이 없다. 단계마다 정적 검증(참조 grep·XAML 이름/키 대조·시그니처 일치) + reviewer. **CI 빌드(release.yml)는 최종 1~2회만**(사용자 지시 2026-11-30). Windows 실측 항목(yt-dlp 출력 형식·종료 코드·트레이 풍선·시스템 테마)은 최종 CI·실행 때 몰아서 확인한다.

| 단계 | 상태 | F | 내용 | 발주 묶음 | 완료 기준 |
|---|---|---|---|---|---|
| 0 | 완료 | S0 | 기존 결함 4건 | fix_i18n · fix_cleanup | reviewer 충족 |
| 1 | 완료 | 기반·F9 | 스타일·예약 탭·Loc 순수 이동 | 1a 스타일+App.xaml / 1b ScheduleView / 1c Loc 이동 / 1d ScheduleActions 분할 | 화면·동작 동일, 이동 전후 본문 동일 |
| 2 | 완료 | F4(V1)·F2 | FormatPreset·YtDlpArguments 추출, 최대 N 0 → 인자 생략 | 1건 | 같은 입력에 같은 인자(0 처리만 다름) |
| 2.5 | 완료 | — | MainWindow.xaml.cs 순수 분할(899 → 182줄 + partial 6개, 사용자 결정) | s25a / s25b | 줄 집합 동일, 500줄 이하 |
| 3 | 완료 | F2·F3·F10 | DownloadService 단발화, 출력 파서, 폴더 검사, AppLog | 3a / 3b / 3c | 단발 실행·종료 코드 판정·취소, 로그 안내 문구 리소스화 |
| 4 | 대기 | F1·F2·F3·F10 | 큐(QueueRunner)·입력 패널·큐 탭·로그 패널 | 4a / 4b / 4c | T1.*, T2.1~2.6, T3.* |
| 5 | 대기 | F5 | 기록 저장소·기록 탭 | 5a / 5b | T5.* |
| 6 | 대기 | F9·F2 | 예약을 큐로, 트레이 알림 | 1건 | T9.*, 큐 끝 풍선 |
| 7 | 대기 | F4·F10 | Options 편집기·기본값 분리, 창 상태 저장 | 7a / 7b | T4.1·4.2, T10.2·10.3 |
| 8 | 대기 | F6·F4·F10 | 설정 창, 테마 시스템, 메뉴 축소 | 8a / 8b / 8c | T6.*, T4.3, T10.1 |
| 9 | 대기 | F7·F8 | 도구 서비스 분할, 업데이트 정책, 배너, 종료 확인 | 9a / 9b / 9c / 9d / 9e | T7.*, T8.* |
| 10 | 대기 | F10 | 기존 서비스 한국어 로그 문구 리소스화 | 2건 | T10.4 |
| 최종 | 대기 | 전부 | CI 빌드 1~2회 + Windows 실측 | — | 빌드 성공, 실측 항목 확인 |

규칙: 단계 순서는 design 5-4 를 따른다(3 → 4, 7 → 8 고정, 9a 는 앞당겨도 됨). 모듈 경계를 건드린 단계 끝에는 architect 점검.
