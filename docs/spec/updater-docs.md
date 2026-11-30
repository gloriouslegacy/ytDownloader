# 명세 — 업데이트 실행기 문구 정리 · 작업 문서 갱신

근거: 사용자 결정 2026-11-30(업데이트 실행기 언어 = 본 앱 설정 파일, 범위 = 화면 문구 + 로그 영문화, 문서 = TECHNICAL.md·README.md 둘 다)

## F1 업데이트 실행기(Updater/) 문구 2개 언어

| 칸 | 내용 |
|---|---|
| 입력 | `%AppData%\ytDownloader\settings.json` 의 `Language`. `"en"` → 영어, 그 밖의 값·파일 없음·크기 1MB 초과·읽기·파싱 실패 → 한국어. 파일은 읽기만 한다 |
| 실행 인자 | 기존 3개(zip 경로·설치 폴더·대상 exe) 형식 그대로. 추가·순서 변경 없음 |
| 출력 | 창 제목·상태 문구·오류 메시지 창이 모두 고른 언어로 나온다. 문구는 Updater 안 한 곳(문구 표)에 ko·en 같은 키로 둔다 |
| 로그 | `%TEMP%` 의 `updater_debug.log`·`ytDownloader_updater.log` 두 로그 줄 모두 영문 이벤트 형식(`[LEVEL] event key=value`, 레벨 INFO·WARN·ERROR). 경로·인자 값은 지금처럼 남긴다(메인 결정: 완료 기준상 두 로그 모두 대상) |
| 예외 | 설정 읽기 실패는 로그 한 줄(`settings_read_failed`)만 남기고 한국어로 계속. 업데이트 동작은 막지 않는다 |
| 불변 | 인자 해석·압축 해제·파일 복사·재시작 순서와 결과는 바뀌지 않는다. 주석은 한국어 그대로 |
| 완료 기준 | Updater/ 의 .cs·.xaml 에서 주석과 문구 표 밖 한글 리터럴 0건, 위 불변 유지 |

## F2 작업 문서 갱신

| 칸 | 내용 |
|---|---|
| TECHNICAL.md | 현재 구조로 다시 쓴다: 기술 스택, 프로젝트 구조(ytDownloader/·Updater/), 아키텍처(코드비하인드 + UserControl, Views → Services → Models), 주요 컴포넌트(큐·다운로드·출력 판정·기록·상태·업데이트 정책·도구 설치 SHA-256 검증·예약 실행·알림·설정), 빌드·배포(CI: workflow_dispatch → v0.0.0-dev 프리릴리스, `v*` 태그 → 정식), 설정·상태 파일(settings.json·state.json·history.json), 다국어(F1 포함), 테마(System·Light·Dark), 개발 가이드 |
| README.md | 절 순서는 최대한 유지하고 주요 기능·사용 방법·예약·진행 상황(큐·기록 탭)·FAQ 를 새 화면(여러 URL 큐, 기록 탭, 설정 창, 배너, 종료 확인, 트레이 알림)에 맞춘다 |
| 손대지 않음 | README.pdf·README.jpeg(여기서 다시 만들 수 없음) |
| 완료 기준 | 두 문서에 개편 전 개념(MVVM, ToolUpdateService, AboutWindow, 단발 다운로드 흐름) 언급 0, 적힌 파일·동작이 실제 코드와 일치 |
