# ADR: UI 개편 구조 (큐·기록·설정 창·배너·업데이트 정책)

- 상태: 초안 r2 (2026-11-30, architect) — 사용자 결정 Q-A~Q-I 반영
- 범위: `ytDownloader/` WPF 앱 본체. `Updater/` 는 건드리지 않는다
- 근거 문서: `docs/requirements/ui-revamp.md`(S1~S10, Q1~Q2, C1~C3, V1~V2), `docs/spec/ui-revamp.md`(F1~F10), `prototype/main.html`·`settings.html`(S9 승인), `ytDownloader/CLAUDE.md`
- 표시: `[실측]` 코드·명령 근거 / `[추정]` / `[제안]` / `[모름]`
- r1 → r2 에서 바뀐 것: 재생목록=항목 1개 확정, 상태 '일시 중지됨' 추가, 영상 단위 기록 이벤트, 알림 3종 폐기(기존 키 1개), 저장 폴더는 일반 탭만, 첫 실행 자동 설치, 앱 버전 매 시작 확인, 예약은 별도 프로세스 확정(R2 기각), S0 완료 반영, 모듈 예산 350줄 기준으로 분할 조정

---

## 1. 조건

### 1-1. 명세가 정한 것 → 구조 영향
| F | 구조에 주는 영향 |
|---|---|
| F1 | 줄 단위 URL 검사, **URL+포맷 중복 규칙**(F5 다시 넣기·F9 예약도 같은 규칙) → 중복 판단은 큐 소유자 한 곳 |
| F2·F3 | 상태 6종(대기/진행/일시 중지됨/완료/실패/건너뜀), 조작 6종, 재생목록 "n/N 영상", 도구·폴더 사전 검사, 설치 중 시작 보류, 종료 실패 시 일시정지 → **큐 상태 기계가 UI 밖에** |
| F4·F6 | 이번 옵션 ↔ 기본값 분리, 기본값 변경은 Options 즉시 덮기, 저장 폴더는 일반 탭만, 최대 N 0=전부 |
| F5 | 영상마다 기록 1건(재생목록은 받은 수만큼), 완료만, 500 상한, 두 프로세스 동시 쓰기 무손실, 깨지면 `.bak` |
| F6 | 즉시 저장, 테마 시스템/라이트/다크(실행 중 추종), 새 설치만 기본 시스템 |
| F7 | 앱 버전 매 시작, 도구 24시간, **첫 실행만 도구 자동 설치**, 도구 탭 버튼은 큐가 빌 때만 |
| F8 | 배너 3종(도구 미설치·새 버전·폴더 쓰기 불가), 닫아도 원인 재발·다음 실행에 다시, 종료 확인(진행·대기·일시 중지됨) |
| F9 | 예약은 **별도 숨은 프로세스 유지**, 그 프로세스 안의 큐로 받고 기록만 공유, MessageBox 없이 트레이 풍선 |
| F10 | 메뉴 축소·Ctrl+,, 로그 패널(앱 안내 문구도 리소스), 900×640 시작·최소 720×520·크기·위치·접힘 상태 기억 |
| V1·V2 | 프리셋 추가·큐 상태 추가가 각각 한 모듈 안 소수 파일로 끝나야 함 |

### 1-2. 현재 코드 (기준선) [실측]
- `MainWindow.xaml.cs` 1249줄, `MainWindow.xaml` 1027줄(1~524줄이 `Window.Resources` 암시적 스타일). S0(죽은 핸들러·MessageBox 문구·중복 중지·테마/언어 중복)은 끝남 — MessageBox 는 모두 `Loc(...)` 경유, 사전 교체는 `App.ApplyTheme/ApplyLanguage`. `Loc` 는 아직 `MainWindow` 의 `internal static`(1221줄).
- 서비스는 `MainWindow` 생성자에서 `new`, 합성 루트 없음.
- `DownloadService` 349줄: 동시 실행 전제(`_runningProcesses`), **종료 코드 미확인**, 진행률 정규식, 제목·파일 경로 미수집. 포맷별 인자는 `switch`, 모든 프리셋이 ffmpeg 를 쓴다(병합·`--extract-audio`·`--embed-thumbnail`). 1080/720/480 은 `/best[height=N]` 단일 파일 대안이 있다. `--max-downloads {N}` 를 채널 모드에서 N=0 이어도 그대로 넘긴다.
- `VideoFormat` 은 `settings.json` 에 int, 콤보는 `SelectedIndex = (int)Format`.
- `SettingsService` 320줄: 키마다 손 직렬화, 없는 키는 기본값 → 추가형 변경 하위 호환. 설정 파일이 없을 때 기본 테마 `"Dark"`(93줄), 키가 없을 때도 `"Dark"`(62줄).
- 예약 설정(`SchedulerSettings`)에 **예약별 `EnableNotification`** 이 따로 있고 예약 편집 창에 체크가 있다.
- `ToolUpdateService` 390줄(이미 예산 350 초과), 도구 경로는 실행 폴더 `tools\`. `UpdateYtDlpAsync` 는 `yt-dlp -U` 로 확인·설치를 한 번에 한다.
- `AppUpdateService.UpdateCheckResult` 에 릴리스 페이지 URL 필드가 없다(`DownloadUrl` 은 자산 URL).
- 단일 인스턴스 장치(Mutex 등) 없음. csproj 에 `UseWindowsForms` 없음. NuGet: `Newtonsoft.Json`, `Ookii.Dialogs.Wpf`.

---

## 2. 결정

### D1. 화면 분할: 창 1 + UserControl, 코드비하인드 유지 (MVVM 프레임워크 없음) — 지금 도입
- `MainWindow` 는 틀(메뉴·배너 자리·입력·Options·탭 3개·상태 표시줄)과 창 수명(크기·위치 기억, 종료 확인, Ctrl+,)만.
- 화면 조각 `Views/`: `InputPanel`, `DownloadOptionsEditor`, `QueueView`(안에 `LogPanel`), `HistoryView`, `ScheduleView`, `BannerHost`.
- 설정 창 `SettingsWindow` + `Views/Settings/GeneralTab`·`ToolsTab`·`AboutView`. 다운로드 기본값 탭은 **`DownloadOptionsEditor` 재사용, `ShowSavePath=false`**(Q-F: 저장 폴더는 일반 탭만). 메인 Options 는 `ShowSavePath=true`.
- 실시간 목록(큐 항목, 기록, 배너)만 `INotifyPropertyChanged` + `ObservableCollection` 바인딩. 나머지는 이벤트 핸들러.
- 암시적 스타일(약 510줄)은 `Themes/Controls.Inputs.xaml`(Button·TextBox·ComboBox·CheckBox·RadioButton)·`Themes/Controls.Lists.xaml`(Menu·Tab·ListBox·DataGrid·ScrollBar)로 나눠 `App.xaml` 에 병합 — `SettingsWindow` 도 같은 스타일을 받아야 하고, 한 파일이면 예산 350 초과.
- 되돌리기 쉬움(내부 구조).

### D2. 큐: `QueueRunner` 는 `IDownloader` 위에 따로 — 지금 도입
- **`IDownloader`(외부 프로세스 I/O 경계)** 구현체 `DownloadService` 1개. 계약 [제안]:
  `Task<DownloadResult> RunAsync(DownloadOptions o, string correlationId, IProgress<DownloadEvent> events, CancellationToken ct)`
  - `DownloadEvent` 3종: `Progress(Stage, Percent?, Speed, Eta, Index?, Count?)` / `VideoDone(Url, Title, FilePath, SizeBytes)` / `Log(LogEntry)`. `Percent=null` 이면 진행 막대 불확정 표시(F2 변환 단계).
  - `DownloadResult`: `Outcome`(Completed/Failed/Cancelled), `Reason`(None/YtDlpMissing/FfmpegMissing/FolderNotWritable/ProcessError/StopFailed), `ExitCode`, `LastErrorLine`, `DoneCount`, `FailedVideoCount`.
  - 사전 검사(실행 전, `DownloadService` 안): yt-dlp 파일 없음 → `YtDlpMissing` / 프리셋 `RequiresFfmpeg` 인데 ffmpeg 없음 → `FfmpegMissing` / `FolderProbe` 실패 → `FolderNotWritable`.
  - 판정 [추정 — 단계 3 Windows 실측]: 종료 코드 0·101(`--max-downloads` 도달) → Completed. 재생목록(단일 영상만 꺼짐)은 `--ignore-errors` 를 주고, 종료 코드 1 이어도 `VideoDone` ≥1 이면 Completed + `FailedVideoCount`(F2 "실패 n개"), 0이면 Failed. 취소 → Cancelled.
  - 취소: `ct` → `Kill(entireProcessTree:true)` 후 `WaitForExitAsync` 5초. 안 끝나면 `StopFailed`(F3 예외).
  - 프로세스 목록·`_isCancelled`·`DownloadCompleted`·`ProgressChanged` 이벤트 삭제(동시 실행 전제 제거, Q1).
- **`QueueRunner`**(UI 스레드 전용, `ObservableCollection<QueueItem>` 소유):
  - `Enqueue(IEnumerable<string> urls, DownloadOptions o, string source) → EnqueueResult{Added, Invalid, Duplicate}` — F1·F5·F9 가 모두 이 진입점을 쓴다. 중복 = `대기·진행·일시 중지됨` 항목 중 URL 문자열과 `Format` 이 같음, 또는 같은 호출 안에서 겹침. URL 형식 검사는 `UrlInput.Parse`(순수 함수).
  - `Skip / Remove / Retry / StopAll / Resume / ClearFinished`, `IsPaused`, `HasUnfinished`(대기·진행·일시 중지됨 존재), `Summary`.
  - `Hold(string reason) → IDisposable`: 잡혀 있는 동안 새 항목을 시작하지 않는다(F2 "도구 설치 중 대기"). 도구 설치가 잡는다.
  - 루프: 보류·일시정지가 아니면 `일시 중지됨` 항목 먼저, 없으면 맨 위 `대기` → `진행` → `RunAsync` → 결과로 `완료/실패/건너뜀` → 다음. 실패해도 계속(F2).
  - StopAll: 진행 항목 취소 → `일시 중지됨`(마지막 % 유지), 큐 일시정지. Resume: 일시정지 해제(같은 항목을 다시 실행 → yt-dlp 기본 `.part` 이어받기 [추정]). Skip: 진행·일시 중지됨·대기 → `건너뜀`. Retry: 실패·건너뜀 → 제자리 `대기`. `StopFailed` → 항목 `실패` + 큐 일시정지(Q1 보장).
  - 이벤트: `VideoCompleted(QueueItem, VideoDone)`, `ItemFinished(QueueItem, DownloadResult)`, `QueueDrained(완료 n, 실패 n)`. 기록·알림·배너는 **구독자(AppServices)가** 한다.
  - 재개·재시도 때 이미 받은 영상의 `VideoDone` 이 다시 올 수 있다 [추정] → `QueueItem.RecordedFiles`(경로 집합)에 있으면 `VideoCompleted` 를 내지 않는다(기록 중복 방지).
- 상태·전이 가능 여부(`CanSkip/CanRetry/CanRemove`)는 `Models/QueueItem.cs` 한 곳. 버튼 표시는 여기에 바인딩(F3 "해당 상태가 아니면 보이지 않음").
- D2-b. 인자 조립 `YtDlpArguments.cs`, 출력 해석 `YtDlpOutputParser.cs`.
  - 영상 완료: `--print after_move:"YTD_DONE %(webpage_url)s\t%(title)s\t%(filepath)s"`. 진행: `--newline --progress --progress-template "download:YTD_PROG ..."`. `--print` 가 `--quiet` 를 함축하므로 `--progress` 필요 [추정].
  - 재생목록 순번: `[download] Downloading item n of N` 줄 [추정, 버전마다 문구 다름 → 단계 3 실측]. 변환 단계: `[Merger]`·`[ExtractAudio]`·`[VideoConvertor]` 접두 [추정].
  - 최대 N: **0 이면 `--max-downloads` 를 넘기지 않는다**(0=전부, S10). 지금은 0을 그대로 넘긴다 [실측] — yt-dlp 의 0 해석은 [모름], 생략이 안전.

### D3. 기록 저장소: `%APPDATA%\ytDownloader\history.json`, Newtonsoft, 최대 500 — 지금 도입
- 형식(**되돌리기 어려움 — 저장 데이터 형식**): `{ "version": 1, "items": [HistoryRecord...] }`, 최신이 앞. `HistoryRecord`: `Id`, `Url`(영상 URL, `webpage_url`), `Title`, `FilePath`, `SizeBytes`, `FinishedAtUtc`, `Format`(int, `VideoFormat` 값), `Options`(다시 넣기용 스냅샷, URL 제외), `Source`(`manual` | `scheduled:<taskName>`).
- 단위: **영상마다 1건**(`VideoCompleted` 마다 추가). 대상은 완료만(Q-D).
- 쓰기: 추가·삭제 때마다 이름 있는 Mutex `Local\ytDownloader.history` 안에서 **다시 읽기 → 변경 적용 → 500 초과분 자름 → 임시 파일 쓰고 `File.Replace`**. 예약이 별도 프로세스(Q-H)라 필수(F5 T5.4).
- 읽기: 시작 시 1회 + 기록 탭 선택 때 다시 읽기(다른 프로세스 추가분 반영). FileSystemWatcher 는 두 번째 필요가 생기면.
- 깨진 파일: `history.json.bak` 으로 옮기고(이미 있으면 덮음) 빈 목록, 로그 경고(F5).
- 쓰기 실패: `false` 반환 → AppServices 가 상태 표시 "기록을 저장하지 못했습니다" + 로그, 메모리 목록은 이번 실행 동안 유지(F5).
- 전체 삭제는 기록만(파일 유지). 500건 × 약 0.5KB ≈ 250KB [추정] → 매번 전체 재작성으로 충분.
- 버전 올림 규칙: 필드 추가는 version 유지(없는 필드 기본값). 의미 변경 시 version 2 + 읽기 쪽이 1을 계속 읽는 기간 1개 릴리스.

### D4. 설정: 기본값 ↔ 이번 옵션 분리, 즉시 저장 — 지금 도입
- `AppSettings` 의 기존 다운로드 필드(`SavePath`·`Format`·자막·썸네일·구조화·`MaxDownloads`·`SingleVideoOnly`)를 **그대로 기본값으로 해석** → 데이터 이주 없음. `SavePath` 는 일반 탭에서만 편집(Q-F).
- 이번 옵션 = `MainWindow` 메모리의 `DownloadOptions` 1개. 시작 시 기본값에서 복사. Options 변경은 저장하지 않는다(현 `AttachSettingsEventHandlers` 의 매 변경 저장 폐지 — 사용자 동작 변경, F4 명시).
- 큐에 넣는 순간 `Clone()` 이 `QueueItem.Options`.
- **기본값 변경 → Options 즉시 덮기(Q-C)**: `SettingsService.SettingsChanged` 를 `MainWindow` 가 구독해 이번 옵션을 새 기본값으로 다시 만든다(이미 큐에 든 항목은 그대로).
- 설정 창 저장 시점: 체크·콤보·라디오 즉시, 텍스트(폴더·최대 N)는 포커스 잃음·Enter. 테마·언어는 저장 후 `App.ApplyTheme/ApplyLanguage`. 저장 실패 → 값은 이번 실행만, "설정을 저장하지 못했습니다"(F6). `SaveSettings` 는 `bool` 반환으로 바꾼다.
- 폴더 선택 검사: `FolderProbe.EnsureWritable(path)`(없으면 만들고 임시 파일 쓰기·삭제). 실패 → 선택 거부·이전 값 유지(F6), 추가 거부 + 폴더 배너(F4).
- 알림(Q-G): **새 키 없음**. 기존 `EnableNotification` 하나를 일반 탭 체크로. 알림 3종안 폐기.
- 테마: 값 `System` 추가. **설정 파일이 없을 때만** 기본 `System`(93줄 분기), 파일은 있는데 키가 없으면 기존 `Dark` 유지 → 기존 사용자 값 불변(F6). 구버전이 `System` 을 읽으면 다크로 떨어진다 [실측: `theme == "Light" ? Light : Dark`] → 다운그레이드 안전.
- 시스템 테마: `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme` + `SystemEvents.UserPreferenceChanged` [추정: WindowsDesktop 런타임 포함]. `App.ApplyTheme` 안에서 `System` 을 Light/Dark 로 푼다. 감지 실패 → 라이트 + 로그(F6).

### D5. 창·런타임 상태 `AppStateStore` (`%APPDATA%\ytDownloader\state.json`) — 지금 도입
- 내용: `WindowLeft/Top/Width/Height/IsMaximized`, `OptionsExpanded`, `LogPanelExpanded`, `LastToolCheckUtc`, `LastKnownYtDlp/Ffmpeg`(확인 결과 캐시), `ToolsInstalledUtc`(첫 실행 판정, F7).
- `settings.json` 과 나눈 이유: 사용자 선호가 아니고, `SettingsService` 는 필드 1개 = 3곳 수정. `state.json` 은 `JsonConvert` 객체 통째 → 1곳.
- 저장: `Update(Action<AppState>)` = Mutex `Local\ytDownloader.state` 안에서 다시 읽기 → 변경 → 임시 파일 교체. 예약 프로세스도 `ToolsInstalledUtc` 만 쓸 수 있고, 다시 읽기 덕분에 창 크기를 덮지 않는다. 예약 프로세스는 창 필드를 쓰지 않는다.
- 손상·없음 → 기본값(900×640, 접힘 기본). 저장 실패 → 로그만(F10).
- 창 복원: 저장 영역이 `SystemParameters.VirtualScreen*` 와 겹치지 않으면 주 모니터 가운데(F10). `MinWidth=720`, `MinHeight=520`.

### D6. 업데이트·배너: `UpdateChecker` + `BannerService` — 지금 도입
- 시작 시(예약 모드 제외) `UpdateChecker.RunAsync()` 1회:
  1. **첫 실행 도구 설치(Q-E)**: `ToolsInstalledUtc` 가 없으면 → 도구가 이미 다 있으면 기록만 남김(기존 사용자 업그레이드), 없는 도구만 설치(`QueueRunner.Hold` 잡고) → 성공 시 기록. 예약 모드도 이 단계만 수행(F7).
  2. 그 뒤 도구가 없어지면 → 배너 `ToolMissing` [설치](자동 설치 안 함).
  3. 도구 새 버전: `LastToolCheckUtc` 가 24시간 안이면 네트워크 없이 캐시로 도구 탭 표시만. 아니면 확인 → 성공 시에만 시각 갱신. 실패 → 도구 탭 "확인 실패"(메모리) + 로그. 자동 설치 안 함, 배너 없음(도구 탭 '업데이트 있음').
  4. **앱 새 버전: 매 시작 확인(Q-B)** → `AppUpdate` 배너 [업데이트]·[새 기능 보기](Q-I).
- `ToolUpdateService` 는 **확인과 설치로 나누고 도구별로 쪼갠다**(지금 390줄 > 350): `Services/Tools/YtDlpTool.cs`·`FfmpegTool.cs`(각 `GetCurrentVersionAsync`·`GetLatestVersionAsync`·`InstallOrUpdateAsync`) + `Services/Tools/ToolPaths.cs`(경로·존재 확인). 기존 `ToolUpdateService.cs`·`UpdateAllToolsAsync` 삭제. yt-dlp 최신은 GitHub `releases/latest` 태그, 현재는 `yt-dlp --version` [제안].
- `AppUpdateService`: `UpdateCheckResult.ReleasePageUrl`(`html_url`) 추가, HttpClient 타임아웃 10초. 설치형·포터블 분기(C2)는 그대로, [업데이트]가 기존 `RunUpdateAsync` 호출.
- `BannerService`: `ObservableCollection<Banner>`, 종류(`ToolMissing`·`AppUpdate`·`FolderNotWritable`)당 1개. `Show(kind,args)`/`Clear(kind)`/`Dismiss(kind)`. 닫힘은 `Clear` 전까지 숨김 → 원인이 없어졌다 다시 생기면(`Clear` 후 `Show`) 다시 뜨고, 다음 실행은 새로 계산(F8).
- 배너 원인 연결(AppServices): `ItemFinished.Reason` 이 `YtDlpMissing/FfmpegMissing` → `ToolMissing`, `FolderNotWritable` → 폴더 배너. 폴더 검사는 시작 시·기본 폴더 변경 시·Options 폴더 변경 시·추가 시.
- 도구 탭 업데이트 버튼: `QueueRunner.HasUnfinished` 동안 비활성(F7).
- 외부 호출 규칙:

| 경계 | 타임아웃 | 재시도 | 인증 | 실패 시 | 측정(로그) |
|---|---|---|---|---|---|
| GitHub API(앱·yt-dlp 버전) | 10초 | 없음(다음 시작) | 없음(비인증 60회/시) | 앱: 배너 없음 / 도구: "확인 실패", 시각 갱신 안 함 | `update_check target=… status=… ms=…` |
| 도구 내려받기·교체 | 5분 | 없음(사용자가 다시 누름) | 없음 | 배너 유지 + "도구를 설치하지 못했습니다", 기존 파일 유지(임시 파일 → 교체) | `tool_install tool=… result=… ms=…` |
| yt-dlp 실행 | 없음(긴 다운로드), 종료 대기 5초 | 없음(재시도 버튼) | — | 항목 `실패` + 사유·마지막 오류 줄 | 모든 줄 `[q:<항목Id>]` 상관 ID, 끝에 `exit=… ms=… done=… failed=…` |
| history/state 파일 | Mutex 대기 5초 | 없음 | — | 기록: 상태 표시 + 메모리 유지 / 상태: 로그만 | `store=… op=… result=…` |

### D7. 예약 실행: 별도 숨은 프로세스 + 그 프로세스의 큐 (Q-H 확정) — 지금 도입
- 작업 스케줄러 인자 `--scheduled <taskName>`·`App.OnStartup` 숨김 처리 유지 [실측].
- `MainWindow.AutoExecuteScheduledDownloads` → `Services/ScheduledRun.cs`: 예약 설정 로드 → URL 비었음·잘못됨이면 로그 오류 후 종료 → `SchedulerSettings` 를 `DownloadOptions` 로 대응(포맷·자막·썸네일·구조화·단일 영상·최대 N, F9) → `QueueRunner.Enqueue(..., source=scheduled:<task>)` → `QueueDrained` 대기 → 알림 → `AppLog` 를 기존 예약 로그 위치에 저장 → 종료.
- 기록은 일반 실행과 같은 구독 경로(D3). 열린 앱과는 큐 별개, 기록 파일만 공유(Mutex).
- 예약 모드에서 하지 않는 것: 업데이트 확인(첫 실행 설치 제외), 창 상태 저장, 종료 확인, MessageBox.
- 열린 앱과 예약이 동시에 받으면 다운로드 2건이 동시에 돈다(Q1 은 프로세스 안에서만 보장) — 사용자 결정으로 수용.

### D8. `Loc` 와 로그 문구: `Localization/Loc.cs` + `LogEntry` — 지금 도입
- `internal static class Loc { string T(string key, params object?[] args) }`. 모든 창·View 가 쓴다. **UI 스레드에서만** 호출 [추정: 비 UI 스레드 리소스 접근 안전성 미확인].
- 서비스는 `Loc` 를 부르지 않는다. 앱 안내 문구는 `Models/LogEntry(Key, Args)` 로 내보내고 `AppLog` 가 UI 스레드에서 `Loc` 로 문자열화(F10 "앱 안내 문구도 리소스", S10). yt-dlp 원문 줄은 `LogEntry.Raw(text)`.
- 새 코드는 처음부터 `LogEntry`. 기존 서비스(`AppUpdateService`·`TaskSchedulerService`·`SettingsService`)의 한국어 `LogMessage` 문자열은 마지막 단계에서 일괄 이전.

### D9. MVVM 도입하지 않음 (도입 조건 명시)
- 가장 단순한 안 "MainWindow partial 분할"(대안 C)이 안 되는 이유: ① XAML 1027줄은 partial 로 못 나눔 ② private 필드 공유로 수정 사유 경계가 안 생김 ③ 설정 창의 `DownloadOptionsEditor` 재사용 불가.
- D1 로 충분한 이유: 실시간 목록만 바인딩, 화면 규칙이 얕다. 같은 상태를 두 화면(메인 Options·기본값 탭)이 편집하지만 저장 대상이 달라 동기화는 `SettingsChanged` 한 줄.
- 도입 조건: ① 화면 로직 단위 테스트 프로젝트를 만들기로 할 때 ② 같은 상태를 3곳 이상이 편집할 때 → `CommunityToolkit.Mvvm`(대안 B).

### D10. 포맷 프리셋 표 `Models/FormatPreset.cs` (V1) — 지금 도입
- `FormatPreset { VideoFormat Id; string ResourceKey; bool IsAudio; bool RequiresFfmpeg; string[] Args; string[]? ArgsWithoutFfmpeg }` 정적 목록. `YtDlpArguments`·콤보 3곳(메인 Options·기본값 탭·`ScheduleSettingsWindow`)이 이 목록을 쓴다.
- ffmpeg 없을 때(F2): `RequiresFfmpeg=true` 이고 `ArgsWithoutFfmpeg` 가 없으면 사전 검사에서 `FfmpegMissing`. 있으면 그 인자로 진행(병합·임베드 없이). 프리셋별 값은 6장 Q-J.
- `VideoFormat` 은 int 저장 → **값은 끝에만 추가, 순서 변경·삭제 금지**(저장 데이터 계약, settings·schedule·history 3곳). 콤보는 `SelectedValue = Id`.
- V1 새 프리셋 1개 = `VideoFormat.cs` + `FormatPreset.cs` + `Korean.xaml`·`English.xaml` = **4파일, 한 모듈**.
- V2 새 큐 상태 1개 = `QueueItem.cs` + `QueueRunner.cs` + `QueueView.xaml` + 언어 2파일 = **5파일, 한 모듈**(버튼 추가면 `QueueView.xaml.cs` 포함 6).

### 의존 방향 규칙
```
App ─▶ AppServices(합성 루트) ─▶ MainWindow·SettingsWindow ─▶ Views/* ─▶ Services/* ─▶ Models/*
                                   └──────────────┴──▶ Localization/Loc
```
1. `Models/` 는 아무것도 참조하지 않는다(WPF 타입 금지, `System.ComponentModel` 만).
2. `Services/` 는 `Models/` 만. View·창·`Loc`·`MessageBox` 금지. 예외: `Notifier`(WinForms `NotifyIcon`), `AppLog`(UI 스레드에서 `Loc` 문자열화) — 둘은 `AppServices` 가 UI 스레드에서만 부른다.
3. `Views/` 끼리 참조 금지. 서비스는 부모가 `Initialize(AppServices)` 로 넘긴다.
4. `QueueRunner` 는 `IDownloader` 에만 의존. 기록·알림·배너 연결은 `AppServices` 의 이벤트 구독.
5. `Updater/` 직접 참조 금지(기존).

---

## 3. 근거
- 경계는 변경 축(V1 프리셋, V2 큐 상태)과 외부 I/O(yt-dlp 프로세스, GitHub HTTP, `%APPDATA%` 파일 3종, `tools\` 파일, 작업 스케줄러, 트레이)에 그었다. 파일마다 수정 사유가 하나다(5장 표).
- `DownloadService` 를 큐에 합치지 않는 이유: V2 가 들어올 때 프로세스·인코딩 코드를 같이 열게 된다.
- 기록 JSON: 500건, 질의 없음, 기존 Newtonsoft. 두 프로세스 쓰기는 Mutex + 다시 읽기로 충분.
- 설정 이주 없음, 알림 키 추가 없음 → 되돌리기 쉬움. 되돌리기 어려운 것은 `history.json` 형식과 `VideoFormat` 값 순서 두 가지뿐.

## 4. 검토한 대안

| 안 | 내용 | 얻는 것 | 포기하는 것 | 판정 |
|---|---|---|---|---|
| **A (채택)** | 창 + UserControl + 코드비하인드, 바인딩 모델 일부, 평범한 서비스, 합성 루트 1개 | 기존 코드 이동 쉬움, NuGet 없음, 단계별 빌드 가능 | 화면 로직 단위 테스트 어려움, 상태 동기화는 손으로 | 채택 |
| B | MVVM + `CommunityToolkit.Mvvm` | 테스트 가능, 상태 일관성 | 새 NuGet, 1249줄 사실상 재작성, Windows 빌드 확인 간격 길어짐 | D9 조건 충족 시 |
| C | `MainWindow` partial 분할만 | 가장 쌈 | XAML 그대로, 경계 없음, 설정 창 재사용 불가 | 기각(D9) |
| R1 | 큐를 `DownloadService` 안에 | 파일 수 적음 | V2 가 프로세스 코드와 섞임 | 기각 |
| R2 | 단일 인스턴스 + 명명 파이프로 예약을 열린 창 큐에 넘김 | Q1 이 프로세스 간에도 성립 | IPC·실패 모드 추가 | **기각(Q-H 사용자 결정)** |
| R3 | 기록 JSON Lines 추가 쓰기 | 추가가 쌈 | 500 자르기·삭제 때 재작성, 동시 쓰기 꼬임 | 기각 |
| R4 | 재생목록을 `--flat-playlist` 사전 조회로 영상별 항목 | 영상별 Skip | 추가가 느림, 조회 실패 모드 | **기각(Q-A 사용자 결정)** |
| R5 | 알림을 Windows 토스트 | 현대적 알림 | NuGet + TFM `net8.0-windows10.0.17763` 변경 | 기각(Q-G: 트레이 풍선) |

---

## 5. 결과

### 5-1. 새 파일 (경로 / 역할 · 무엇이 바뀔 때 수정되는가 / 예상 줄 [추정])
| 경로 | 역할 · 수정 사유 | 줄 |
|---|---|---|
| `AppServices.cs` | 합성 루트: 서비스 생성·이벤트 연결(영상 완료→기록, 큐 끝→알림, 실패 사유→배너) · 서비스 간 연결이 바뀔 때 | 140 |
| `Localization/Loc.cs` | 리소스 키 조회 · 문구 조회 방식이 바뀔 때 | 30 |
| `Models/FormatPreset.cs` | 프리셋 표(ffmpeg 필요 여부 포함) · V1 | 100 |
| `Models/QueueItem.cs` | 큐 항목(INPC)·상태 6종·전이 가능 여부·`RecordedFiles` · V2 | 150 |
| `Models/DownloadEvent.cs` | `DownloadEvent` 3종·`DownloadResult`·사유 enum · 실행 결과 정보가 바뀔 때 | 70 |
| `Models/LogEntry.cs` | 로그 항목(키+인자 / 원문) · 로그 항목 형태가 바뀔 때 | 25 |
| `Models/HistoryRecord.cs` | 기록 1건 · 기록 필드가 바뀔 때 | 40 |
| `Models/AppState.cs` | 창·접힘·확인 시각·설치 기록 · 상태 항목이 바뀔 때 | 40 |
| `Models/Banner.cs` | 배너 종류·문구 키·동작 · 배너 종류 추가 때 | 40 |
| `Services/IDownloader.cs` | 다운로드 실행 계약 · 계약이 바뀔 때 | 15 |
| `Services/UrlInput.cs` | 줄 분리·http(s) 검사 · URL 허용 규칙이 바뀔 때 | 30 |
| `Services/FolderProbe.cs` | 폴더 생성·쓰기 가능 확인 · 확인 방식이 바뀔 때 | 40 |
| `Services/YtDlpArguments.cs` | 옵션 → yt-dlp 인자 · yt-dlp 옵션 사용법이 바뀔 때 | 130 |
| `Services/YtDlpOutputParser.cs` | 출력 줄 → 진행·순번·단계·영상 완료·오류 · yt-dlp 출력 형식이 바뀔 때 | 130 |
| `Services/QueueRunner.cs` | 순차 실행 상태 기계·중복 규칙·보류 · 큐 조작 규칙(V2)이 바뀔 때 | 260 |
| `Services/HistoryStore.cs` | history.json·500 자르기·Mutex·`.bak` · 기록 저장 방식이 바뀔 때 | 160 |
| `Services/AppStateStore.cs` | state.json·Mutex · 상태 저장 방식이 바뀔 때 | 70 |
| `Services/UpdateChecker.cs` | 첫 실행 설치·24시간·앱 매 시작 판단 → 배너·도구 탭 상태 · 업데이트 정책이 바뀔 때 | 160 |
| `Services/Tools/ToolPaths.cs` | `tools\` 경로·존재 확인 · 도구 위치가 바뀔 때 | 40 |
| `Services/Tools/YtDlpTool.cs` | yt-dlp 버전 확인·설치 · yt-dlp 배포 방식이 바뀔 때 | 160 |
| `Services/Tools/FfmpegTool.cs` | ffmpeg 버전 확인·설치(zip 풀기) · ffmpeg 배포 방식이 바뀔 때 | 220 |
| `Services/BannerService.cs` | 배너 목록·닫힘 규칙 · 배너 표시 규칙이 바뀔 때 | 70 |
| `Services/AppLog.cs` | 로그 버퍼·시각 접두·문자열화·파일 저장 · 로그 형식이 바뀔 때 | 90 |
| `Services/Notifier.cs` | 트레이 풍선(`NotifyIcon`) · 알림 수단이 바뀔 때 | 60 |
| `Services/ScheduledRun.cs` | 예약 모드 흐름 · 예약 실행 흐름이 바뀔 때 | 130 |
| `Views/InputPanel.xaml(.cs)` | URL 입력·붙여넣기·드롭·추가 결과 표시 · 입력 방식이 바뀔 때 | 40+80 |
| `Views/DownloadOptionsEditor.xaml(.cs)` | 옵션 편집(메인·기본값 공용, `ShowSavePath`, 최대 N 검증) · 옵션 항목이 바뀔 때 | 110+140 |
| `Views/QueueView.xaml(.cs)` | 큐 목록·조작 버튼·요약 · 큐 화면이 바뀔 때 | 150+150 |
| `Views/LogPanel.xaml(.cs)` | 접히는 로그·복사·저장 · 로그 화면이 바뀔 때 | 30+60 |
| `Views/HistoryView.xaml(.cs)` | 기록 목록·탐색기·다시 넣기·삭제·전체 삭제 · 기록 화면이 바뀔 때 | 80+130 |
| `Views/ScheduleView.xaml(.cs)` | 예약 탭(현 MainWindow 740~1220줄 이동) · 예약 탭 화면이 바뀔 때 | 140+300 |
| `Views/BannerHost.xaml(.cs)` | 배너 표시·닫기·동작 · 배너 모양이 바뀔 때 | 50+50 |
| `SettingsWindow.xaml(.cs)` | 설정 창 틀·탭 선택(정보 탭 진입)·닫기 · 설정 창 구성이 바뀔 때 | 60+60 |
| `Views/Settings/GeneralTab.xaml(.cs)` | 언어·테마·알림·기본 저장 폴더 · 일반 설정 항목이 바뀔 때 | 80+120 |
| `Views/Settings/ToolsTab.xaml(.cs)` | 도구 버전·최신·경로·마지막 확인·업데이트·지금 확인 · 도구 관리 화면이 바뀔 때 | 80+130 |
| `Views/Settings/AboutView.xaml(.cs)` | 정보(현 AboutWindow 내용) · 정보 화면이 바뀔 때 | 100+40 |
| `Themes/Controls.Inputs.xaml` | 입력 컨트롤 스타일 · 입력 컨트롤 모양이 바뀔 때 | 260 |
| `Themes/Controls.Lists.xaml` | 메뉴·탭·목록 스타일 · 목록 컨트롤 모양이 바뀔 때 | 250 |

### 5-2. 기존 파일 변화
| 파일 | 변화 |
|---|---|
| `MainWindow.xaml` | 1027 → 약 160줄(스타일 이동, 탭 내용 UserControl, 최소 720×520) |
| `MainWindow.xaml.cs` | 1249 → 약 220줄(메뉴·Ctrl+,·창 상태·종료 확인·이번 옵션·`SettingsChanged` 구독). 시작 시 자동 업데이트·예약 자동 실행·`ApplyTheme/ApplyLanguage` 래퍼·`Loc` 정의 삭제 |
| `App.xaml(.cs)` | `AppServices` 생성, `Controls.*.xaml` 병합, `ApplyTheme("System")` 풀이·시스템 테마 추종, 예약 모드면 `ScheduledRun` |
| `ytDownloader.csproj` | `<UseWindowsForms>true</UseWindowsForms>`(트레이 풍선, Q-G) |
| `Services/DownloadService.cs` | 349 → 약 170줄: `IDownloader`, 사전 검사, 단발 실행, 종료 코드, `DownloadEvent` |
| `Services/ToolUpdateService.cs` | 삭제 → `Services/Tools/*` 3개로 |
| `Services/AppUpdateService.cs` | `ReleasePageUrl` 추가, 타임아웃 10초, 로그를 `LogEntry` 로(마지막 단계) |
| `Services/SettingsService.cs` | 파일 없을 때 테마 `System`, `SaveSettings` → `bool`, `SettingsChanged` 이벤트. 새 키 없음 |
| `Models/AppSettings.cs` | `Theme` 주석(System/Light/Dark) 정도 |
| `Models/DownloadOptions.cs` | `Clone()` 추가. `IsChannelMode` 는 "`SingleVideoOnly` 꺼짐"으로 대체(F1 입력 통합) |
| `Models/VideoFormat.cs` | 값 고정 주석(끝에만 추가) |
| `ScheduleSettingsWindow.xaml(.cs)` | 포맷 콤보를 `FormatPreset` 목록 + `SelectedValue` 로(그 외 유지) |
| `AboutWindow.xaml(.cs)` | `AboutView` 로 이동 후 삭제(도움말 > 정보 = 설정 창 정보 탭) |
| `Resources/Korean·English.xaml` | 새 키(양쪽 같은 키) |
| `ytDownloader/CLAUDE.md` | 경로 표 갱신(메인이 단계 끝에) |

### 5-3. 손대지 않아도 되는 것
- `TaskSchedulerService.cs`(380줄, 예산 초과지만 이번 개편에서 수정 사유 없음 — 마지막 단계의 로그 문구 이전 때만 열고, 그때 400줄을 넘으면 분할 검토): 인자 `--scheduled "<task>"` 유지.
- `SettingsService` 의 예약 설정 파일(`ytSchedule/`) 부분, `SchedulerSettings`·`ScheduledChannel` 모델.
- `ScheduleSettingsWindow` 의 옵션 필드(473줄, 콤보 외 변경 없음): `DownloadOptionsEditor` 로 바꿀 수 있지만 요구사항에 없음 → 두 번째 변경 요구가 오면.
- `AppUpdateService` 설치형/포터블 분기(C2), `DefenderWarningWindow`, `Themes/Dark·LightTheme.xaml` 색 키 체계, `Updater/`.
- 도구 경로(실행 폴더 `tools\`). 목업의 `%LOCALAPPDATA%\…\tools` 로 옮기지 않고 도구 탭은 실제 경로 표시.

### 5-4. 구현 순서 (로드맵 단계 후보, 각 단계 끝 Windows 빌드·실행 확인)
S0 은 끝났으므로 1단계부터. "발주" 칸은 수정 파일 5개 이하로 나눈 implementer 발주 묶음 제안.

| 단계 | F | 내용 | 주요 파일 | 끝 상태(빌드·확인) | 발주 |
|---|---|---|---|---|---|
| 1 | (기반) F9 예약 탭 유지 | 순수 이동: 스타일 → `Controls.Inputs/Lists.xaml`, 예약 탭 → `ScheduleView`, `Loc` → `Localization/Loc.cs` | `MainWindow.xaml(.cs)`, `App.xaml`, `Themes/Controls.*`, `Views/ScheduleView.*`, `Localization/Loc.cs` | 빌드 가능. 화면·동작 동일, 예약 등록·편집·삭제 동작 | 1a 스타일+App.xaml / 1b ScheduleView / 1c Loc 이동(기계적, medium) |
| 2 | F4(V1)·F2(ffmpeg 표) | `FormatPreset`·`YtDlpArguments` 추출, 콤보 `SelectedValue`, 최대 N 0 → 인자 생략 | `Models/FormatPreset.cs`, `Services/YtDlpArguments.cs`, `DownloadService.cs`, `MainWindow.xaml.cs`, `ScheduleSettingsWindow.xaml.cs` | 빌드 가능. 같은 입력에 같은 인자(0 처리만 다름, 로그 비교) | 1건 |
| 3 | F2(판정·사전 검사·n/N·변환 %)·F3(취소·종료 실패)·F10(로그 안내 문구) | `DownloadService` 단발화(`IDownloader`·`DownloadEvent`·종료 코드·사전 검사), `YtDlpOutputParser`, `FolderProbe`, `LogEntry`·`AppLog`. 기존 버튼은 URL 을 **순서대로 await**(임시) | `Services/IDownloader.cs`, `DownloadService.cs`, `YtDlpOutputParser.cs`, `Models/DownloadEvent.cs`, `FolderProbe.cs`, `AppLog.cs`, `Models/LogEntry.cs`, `MainWindow.xaml.cs` | 빌드 가능. **Windows 실측**: 종료 코드 0/1/101, `--print after_move`·`--progress-template`, "item n of N" 문구, 변환 % 유무, ffmpeg 없을 때 동작, `.part` 이어받기 | 3a 계약 타입+파서(순수) / 3b DownloadService+FolderProbe / 3c AppLog+LogEntry+MainWindow 연결 |
| 4 | F1·F2·F3·F10(로그 패널) | `QueueItem`·`QueueRunner`·`UrlInput`, `InputPanel`·`QueueView`·`LogPanel`, 탭 Queue/History(빈 자리)/Schedule, `AppServices` 첫 도입 | `Models/QueueItem.cs`, `Services/QueueRunner.cs`, `UrlInput.cs`, `Views/InputPanel.*`, `QueueView.*`, `LogPanel.*`, `AppServices.cs`, `MainWindow.*`, `App.xaml.cs` | 빌드 가능. T1.1~1.3, T2.1~2.5, T3.1~3.5 | 4a 모델+러너+UrlInput(UI 미연결로도 빌드) / 4b InputPanel+QueueView+LogPanel / 4c AppServices+MainWindow+App 연결 |
| 5 | F5 | `HistoryRecord`·`HistoryStore`·`HistoryView`, `VideoCompleted`→기록 연결, 다시 넣기(중복 규칙) | `Models/HistoryRecord.cs`, `Services/HistoryStore.cs`, `Views/HistoryView.*`, `AppServices.cs`, `MainWindow.xaml` | 빌드 가능. T5.1~5.4(5.4 는 두 프로세스 수동) | 5a 저장소 / 5b 화면+연결 |
| 6 | F9·F2(큐 끝 알림) | `ScheduledRun`(예약 옵션 대응·URL 검사·로그 저장·종료), `Notifier`(트레이), `UseWindowsForms` | `Services/ScheduledRun.cs`, `Notifier.cs`, `App.xaml.cs`, `MainWindow.xaml.cs`, `ytDownloader.csproj` | 빌드 가능. T9.1~9.3, 큐 끝 풍선, 예약에서 MessageBox 안 뜸 | 1건(5파일) |
| 7 | F4·F10(창 상태) | `DownloadOptionsEditor`(메인 Options), 이번 옵션/기본값 분리(매 변경 저장 폐지), `AppState`·`AppStateStore`(크기·위치·최소·접힘) | `Views/DownloadOptionsEditor.*`, `Models/AppState.cs`, `Services/AppStateStore.cs`, `Models/DownloadOptions.cs`, `MainWindow.*` | 빌드 가능. T4.1·4.2, T10.2·10.3 | 7a 편집기+옵션 분리 / 7b 상태 저장소+창 |
| 8 | F6·F4(T4.3)·F10(메뉴) | `SettingsWindow`(일반·기본값·정보, 도구 탭 자리), `SettingsChanged`→Options 덮기, 테마 System·추종, 메뉴 축소·Ctrl+,, `AboutWindow` 삭제 | `SettingsWindow.*`, `Views/Settings/GeneralTab.*`, `AboutView.*`, `SettingsService.cs`, `App.xaml.cs`, `MainWindow.*` | 빌드 가능. T6.1~6.4, T4.3, T10.1 | 8a 창 틀+기본값 탭+정보 / 8b 일반 탭+테마 System / 8c 메뉴·Ctrl+,·SettingsChanged |
| 9 | F7·F8 | `Tools/*` 분할(확인/설치), `UpdateChecker`(첫 실행 설치·24시간·앱 매 시작), `ToolsTab`, `BannerService`·`BannerHost`·`Banner`, 폴더 배너, 시작 시 자동 업데이트 제거, 종료 확인, `ReleasePageUrl` | `Services/Tools/*`, `UpdateChecker.cs`, `BannerService.cs`, `Views/BannerHost.*`, `Views/Settings/ToolsTab.*`, `AppUpdateService.cs`, `AppServices.cs`, `MainWindow.*` | 빌드 가능. T7.1~7.4, T8.1~8.3 | 9a Tools 분할(순수 분할 먼저) / 9b UpdateChecker+AppUpdateService / 9c ToolsTab / 9d 배너 3종+연결 / 9e 종료 확인 |
| 10 | F10(T10.4) | 기존 서비스 한국어 로그 문구 → `LogEntry` 키 | `AppUpdateService.cs`, `TaskSchedulerService.cs`, `SettingsService.cs`, 언어 2파일 | 빌드 가능. 영어 UI 에서 안내 문구 영어 | 서비스 2개씩 나눠 2건 |

- 3·4 가 가장 위험(프로세스 출력 형식·스레드). 3을 단독 검증하고 4로 간다. 3 의 실측 결과로 D2 의 `[추정]` 을 고친다.
- 6 은 4·5 뒤(큐·기록이 있어야 예약을 큐로 돌릴 수 있음). 6 이전까지 예약 모드는 기존 `AutoExecuteScheduledDownloads` 가 3 의 단발 실행을 순서대로 부른다.
- 7·8 순서를 바꾸지 않는다: 8 의 기본값 탭이 7 의 `DownloadOptionsEditor` 를 재사용.
- 9a(Tools 분할)는 동작 불변 이동이라 언제든 먼저 해도 된다(현재 390줄 예산 초과 해소).

### 5-5. 줄 수 예산 (350) 예측 [추정]
- 넘을 위험: `Views/ScheduleView.xaml.cs` 약 300(이동분 그대로), `Services/QueueRunner.cs` 약 260, `Views/QueueView.*` 각 150. 넘으면 `ScheduleView` 는 삭제 조작을 `ScheduleActions.cs` 로, `QueueRunner` 는 중복·전이 판정을 `QueueRules.cs` 로 선분할.
- 이미 넘은 기존 파일: `ToolUpdateService.cs` 390(9a 에서 해소), `TaskSchedulerService.cs` 380·`ScheduleSettingsWindow.xaml.cs` 473(수정 사유 없음, 5-3).
- 2.5단계 선분할(임시, D9 의 최종 구조 아님): `MainWindow.xaml.cs` 899줄을 같은 `partial class MainWindow` 6파일로 순수 이동 — 파일 경계 = 없어질 단계. `MainWindow.Updates.cs`(→9) · `.Scheduled.cs`(→6) · `.Download.cs`(3에서 고침, →4c) · `.Input.cs`(→4b InputPanel) · `.Options.cs`(→7a) · `.Menu.cs`(8에서 다시 씀, 최종 메뉴로 남음). 본파일엔 필드·생성자·탭 전환·`Window_Closing`·`RelayCommand`(약 180줄).
- 규칙: 필드는 본파일에만, 메서드는 본문·이름·특성·주석째 이동(본문 안 쪼개기 금지), 새 파일엔 본파일 using 12줄을 그대로 복사. 발주 2건(5파일 이하, 순차): 2.5a Updates·Scheduled·Download·Input / 2.5b Options·Menu.

---

## 6. 사용자 결정 (2026-11-30)
| 번호 | 결정 | 반영 위치 |
|---|---|---|
| Q-A | 재생목록·채널 URL = 큐 항목 1개("n/N 영상"), 기록은 영상마다 1개 | D2 `Progress.Index/Count`·`VideoDone`, D3 단위, R4 기각 |
| Q-B | 앱 새 버전은 시작할 때마다 확인(도구만 24시간) | D6-4 |
| Q-C | 기본값 변경 → 메인 Options 즉시 덮기 | D4 `SettingsChanged` |
| Q-D | 기록은 완료만 | D3 |
| Q-E | 첫 실행에만 도구 자동 설치, 이후 없어지면 배너 [설치] | D5 `ToolsInstalledUtc`, D6-1·2 |
| Q-F | 기본 저장 폴더는 일반 탭에만 | D1 `ShowSavePath=false`, D4 |
| Q-G | 알림은 켬/끔 하나(기존 `EnableNotification`) + WinForms 트레이 풍선 | D4, `Notifier`, csproj, R5 기각 |
| Q-H | 예약은 별도 숨은 프로세스 유지, 기록만 공유(Mutex) | D3, D7, R2 기각 |
| Q-I | 새 버전 배너 [업데이트] + [새 기능 보기] | D6 `ReleasePageUrl` |
| 추가 | 최대 N 0=전부 / 전체 중지 '일시 중지됨 · n%' 후 이어받기 / 중복은 URL+포맷 / 종료 확인은 진행·대기·일시 중지됨 / 최소 720×520 | D2-b, D2 StopAll·Resume, D2 Enqueue, D6·F8, D5 |

### 6-1. 추가 결정 (2026-11-30 확정: Q-J 권장안, Q-K 권장안 — 요구사항 S11)
- 빌드 검증: 단계마다 하지 않고 최종 1~2회만 CI(release.yml)로 돌린다(사용자 지시). 단계 끝 "Windows 빌드·실행 확인"은 정적 검증(참조·키·시그니처 대조)으로 대신하고, 5-4 의 Windows 실측 항목은 최종 CI·실행 때 몰아서 확인한다.
- **Q-J ffmpeg 없을 때 진행할 프리셋**(F2 T2.4 "mp4 단일 포맷"이 어느 프리셋인지 명세에 없음): 권장 = 1080p·720p·480p 는 기존 대안 `best[height=N]`(병합 없는 단일 파일, 화질이 낮을 수 있음)으로 진행, 최고화질·mp3·원본 오디오·FLAC 는 실패 / 영상 4종 모두 단일 파일 대안으로 진행 / 영상도 전부 실패(ffmpeg 필수).
- **Q-K 예약 실행 알림 기준**(F9 "알림 켬이면"의 대상): 권장 = 예약마다 있는 기존 `SchedulerSettings.EnableNotification`(예약 편집 창 체크 그대로) / 앱 설정 `EnableNotification` / 둘 다 켬일 때만.

## 7. 열린 문제
- `--print after_move`·`--progress-template`·종료 코드 101·`--ignore-errors` 시 종료 코드·"item n of N" 문구·재개 시 `VideoDone` 재발생은 [추정]. 단계 3 Windows 실측.
- `--max-downloads` 와 재개: 이어받기 재실행에서 이미 받은 영상이 개수에 포함되는지 [모름] → 단계 3 실측, 포함되면 재개 시 남은 수로 조정.
- `UseWindowsForms` 를 켜면 `Application`·`MessageBox` 등 WPF/WinForms 이름 충돌 가능 [추정, ImplicitUsings 설정 미확인] → 단계 6 에서 별칭 using 으로 해결.
- 예약 프로세스는 풍선 표시 직후 종료하면 풍선이 사라질 수 있음 [추정] → `Notifier` 가 표시 후 수 초 대기한 뒤 종료 [제안], 단계 6 실측.
- `Application.TryFindResource` 비 UI 스레드 안전성 [모름] → D8 규칙으로 회피.
- 시스템 테마 레지스트리·`SystemEvents` 동작은 Windows 실측 필요(F6 변경 위험 칸과 같음).
- 기존 예약 로그 저장 위치·파일명은 `ScheduledRun` 이 그대로 따라야 함 — 현 경로는 단계 6 발주 때 implementer 가 코드에서 확인 [모름].
