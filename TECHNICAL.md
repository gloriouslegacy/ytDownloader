# ytDownloader - 기술 문서

이 문서는 ytDownloader 의 구조, 동작 규칙, 빌드·배포 방법을 다룬다. 사용 방법은 [README.md](README.md) 를 본다.
설계 근거는 `docs/design/ui-revamp.md`, 요구 명세는 `docs/spec/ui-revamp.md` 에 있다.

---

## 목차

- [기술 스택](#기술-스택)
- [프로젝트 구조](#프로젝트-구조)
- [아키텍처](#아키텍처)
- [주요 컴포넌트](#주요-컴포넌트)
- [외부 의존성](#외부-의존성)
- [빌드 및 배포](#빌드-및-배포)
- [업데이트 시스템](#업데이트-시스템)
- [설정 및 상태 파일](#설정-및-상태-파일)
- [다국어 지원](#다국어-지원)
- [테마 시스템](#테마-시스템)
- [개발 가이드](#개발-가이드)
- [보안 고려사항](#보안-고려사항)
- [알려진 제한사항](#알려진-제한사항)
- [참고 자료](#참고-자료)

---

## 기술 스택

- **.NET 8.0**, **WPF**, **C# 12** (`net8.0-windows`, Nullable·ImplicitUsings 켬)
- **외부 도구**: yt-dlp(다운로드), ffmpeg(병합·변환). 실행 폴더의 `tools\` 에 둔다
- **NuGet**: `Ookii.Dialogs.Wpf` 5.0.1(폴더 선택 대화상자), `Newtonsoft.Json` 13.0.3(JSON)
- **작업 스케줄러**: `schtasks.exe` 호출로 예약 작업을 등록·수정·삭제한다
- **트레이 알림**: WinForms `NotifyIcon`(풍선 알림)

---

## 프로젝트 구조

솔루션은 `ytDownloader.sln` 하나에 앱 본체(`ytDownloader/`)와 업데이트 실행기(`Updater/`) 두 프로젝트가 있다. 두 프로젝트는 서로 참조하지 않는다.

```
ytDownloader/
├── ytDownloader/                    # WPF 앱 본체 (ytDownloader.exe)
│   ├── App.xaml(.cs)                # 시작 분기(--scheduled), 테마·언어 적용
│   ├── MainWindow.xaml(.cs)         # 메인 창 틀 (+ MainWindow.Options·Menu·Updates.cs)
│   ├── SettingsWindow.xaml(.cs)     # 설정 창 (일반·다운로드 기본값·도구·정보 탭)
│   ├── ScheduleSettingsWindow.xaml(.cs)  # 예약 등록·편집 창
│   ├── DefenderWarningWindow.xaml(.cs)   # 예약 등록 시 Defender 경고
│   ├── Models/                      # 데이터 모델 (AppSettings, DownloadOptions, FormatPreset,
│   │                                #   QueueItem, HistoryRecord, AppState, LogEntry, ...)
│   ├── Services/                    # 비즈니스 로직 (아래 주요 컴포넌트)
│   │   └── Tools/                   # yt-dlp·ffmpeg 확인·설치 (ToolPaths, YtDlpTool, FfmpegTool, ToolIo)
│   ├── Views/                       # UserControl (InputPanel, QueueView, LogPanel, HistoryView,
│   │   │                            #   ScheduleView, DownloadOptionsEditor, BannerHost)
│   │   └── Settings/                # GeneralTab, ToolsTab, AboutView
│   ├── Localization/Loc.cs          # 문구 조회
│   ├── Resources/                   # Korean.xaml, English.xaml (키 동일)
│   └── Themes/                      # DarkTheme, LightTheme, Controls.Inputs, Controls.Lists
│
├── Updater/                         # 포터블 업데이트 실행기 (Updater.exe)
│   ├── App.xaml(.cs)                # 인자 해석, 압축 해제·복사, 재시작, 디버그 로그
│   └── UpdateWindow.xaml(.cs)       # 진행 상태 창
│
├── .github/workflows/release.yml    # CI 빌드·릴리스
├── build.ps1, build-setup.ps1       # 로컬 빌드 스크립트
└── docs/                            # 명세·설계·로드맵
```

런타임에 앱 옆에 생기는 폴더: `tools\`(yt-dlp.exe, ffmpeg.exe 와 DLL). 배포 zip 에는 `tools\` 가 들어 있지 않다.

---

## 아키텍처

### 코드비하인드 + UserControl

- 화면은 `MainWindow` 와 `SettingsWindow` 두 창 + `Views/` 의 UserControl 조각으로 나눈다.
- 실시간으로 바뀌는 목록(큐 항목, 기록, 배너)만 `INotifyPropertyChanged` 와 `ObservableCollection` 으로 바인딩한다. 나머지는 이벤트 핸들러로 처리한다.
- 서비스 생성과 이벤트 연결은 합성 루트 `Services/AppServices.cs` 한 곳에서 한다.

### 의존 방향

```
App ─▶ AppServices ─▶ MainWindow · SettingsWindow ─▶ Views/* ─▶ Services/* ─▶ Models/*
```

- `Models/` 는 다른 계층을 참조하지 않는다.
- `Services/` 는 `Models/` 만 참조한다. 화면·창·`Loc`·`MessageBox` 를 쓰지 않고, 사용자에게 보일 문구는 `LogEntry`(리소스 키 + 인자)로 내보낸다. 예외는 `Notifier`(트레이)와 `AppLog`(UI 스레드에서 문구 변환)이다.
- `Views/` 끼리는 서로 참조하지 않는다. 서비스는 부모가 `Initialize(AppServices)` 로 넘긴다.
- `Updater/` 는 본 앱 코드를 참조하지 않는다.

### 두 프로세스

일반 실행(창 있음)과 예약 실행(`--scheduled <작업 이름>`, 창 없음)은 서로 다른 프로세스다. 각자 자기 큐를 갖고, 기록(`history.json`)과 상태(`state.json`)만 이름 있는 Mutex 로 보호해 공유한다.

---

## 주요 컴포넌트

### 큐: `QueueRunner` · `QueueItem` · `UrlInput`
`Services/QueueRunner.cs`, `Models/QueueItem.cs`, `Services/UrlInput.cs`

- 여러 URL 을 한 번에 넣으면 줄마다 검사(`UrlInput`)해서 http(s) 가 아닌 줄은 건너뛴다. 재생목록·채널 URL 도 큐 항목 하나로 들어간다("n/N 영상").
- 항목 상태는 대기·진행·일시 중지됨·완료·실패·건너뜀. 순서대로 하나씩 실행하고, 실패해도 다음 항목으로 넘어간다.
- 중복 판단: 대기·진행·일시 중지됨 항목 중 URL 과 포맷이 같으면 넣지 않는다. 다시 넣기·예약도 같은 진입점(`Enqueue`)을 쓴다.
- 조작: 건너뛰기·삭제·재시도·전체 중지·재개·완료 항목 정리. 전체 중지는 진행 항목을 '일시 중지됨'으로 두고 큐를 멈추며, 재개하면 이어받는다.
- `Hold()`/`Release()`: 도구 설치 중에는 새 항목을 시작하지 않는다.
- 이벤트(`VideoCompleted`·`ItemFinished`·`QueueDrained`)로 기록·알림·배너 연결을 `AppServices` 가 구독한다.

### 다운로드: `DownloadService` · `YtDlpArguments` · `YtDlpOutputParser` · `FolderProbe`
`Services/`

- `IDownloader` 구현체 `DownloadService` 는 yt-dlp 를 한 번에 하나만 실행한다. 인자는 `ProcessStartInfo.ArgumentList` 토큰으로만 넘긴다(문자열 이어붙이기 없음).
- 실행 전 사전 검사: yt-dlp 없음, ffmpeg 가 필요한 포맷인데 없음, 저장 폴더 쓰기 불가(`FolderProbe` 가 임시 파일을 써서 확인).
- `YtDlpArguments` 가 옵션을 인자로 바꾸고, `YtDlpOutputParser` 가 출력 줄에서 진행률·속도·남은 시간·영상 완료·오류를 읽는다. 영상이 끝날 때마다 `VideoDone` 이벤트가 나간다.
- 출력 판정(종료 코드·`--print` 출력·"item n of N" 문구)은 yt-dlp 출력 형식에 의존한다. Windows 실측이 끝나지 않은 부분은 설계 문서 `docs/design/ui-revamp.md` 의 `[추정]` 표시를 따른다.
- 중지: 프로세스 트리를 끝내고 최대 5초 기다린다. 끝나지 않으면 항목을 실패 처리하고 큐를 멈춘다.
- 포맷 프리셋은 `Models/FormatPreset.cs` 한 곳에 표로 둔다. `VideoFormat` 값은 설정·예약·기록 파일에 정수로 저장되므로 순서를 바꾸거나 삭제하지 않고 끝에만 추가한다.

### 기록: `HistoryStore`
`Services/HistoryStore.cs`, `Views/HistoryView`

- `%APPDATA%\ytDownloader\history.json`. 형식은 `{ "version": 1, "items": [...] }`, 최신이 앞, 최대 500건.
- 영상마다 1건씩, 완료된 것만 기록한다. 항목에는 URL·제목·파일 경로·크기·완료 시각·포맷·옵션 스냅샷·출처(수동/예약)가 있다.
- 쓸 때마다 Mutex(`Local\ytDownloader.history`, 대기 5초) 안에서 다시 읽기 → 변경 → 500건 초과분 자르기 → 임시 파일 쓰고 교체. 일반 실행과 예약 실행이 동시에 써도 서로의 기록이 사라지지 않는다.
- 파일이 깨졌으면 `history.json.bak` 으로 옮기고 빈 목록으로 시작하며 경고를 보인다. 쓰기 실패는 상태 문구로 알리고 이번 실행 동안 메모리 목록을 유지한다.
- 기록 탭에서 탐색기로 보기·다시 큐에 넣기·삭제·전체 삭제(목록만 지우고 파일은 남김)를 한다.

### 상태: `AppStateStore`
`Services/AppStateStore.cs`, `Models/AppState.cs`

사용자 선호가 아닌 런타임 상태를 `state.json` 에 둔다: 창 위치·크기·최대화, Options·로그 패널 펼침, 도구 마지막 확인 시각, 알려진 최신 도구 버전, 첫 실행 도구 설치 기록. Mutex(`Local\ytDownloader.state`, 대기 2초) 안에서 다시 읽고 임시 파일로 교체한다. 예약 프로세스는 창 필드를 쓰지 않는다.

### 업데이트 정책: `UpdateChecker`
`Services/UpdateChecker.cs`, `Services/BannerService.cs`, `Views/BannerHost`

시작할 때(예약 실행 제외) 한 번 다음 순서로 돈다. 자동으로 업데이트하지는 않는다.

1. 첫 실행 도구 설치: `state.json` 에 설치 기록이 없을 때만. 없는 도구만 큐를 보류한 채 설치하고, 모두 성공하면 기록한다. 이미 도구가 있으면 기록만 남긴다.
2. 도구 새 버전 확인: 마지막 성공 확인이 24시간 안이면 네트워크 없이 캐시로 도구 탭만 채운다. 설정 창 도구 탭의 [지금 확인] 은 24시간과 무관하게 확인한다.
3. 앱 새 버전 확인: 매 시작.

배너는 세 종류(도구 미설치·앱 새 버전·저장 폴더 쓰기 불가)이며 종류마다 하나만 뜬다. 닫아도 원인이 다시 생기면 다시 뜨고, 다음 실행에서 새로 계산한다. 첫 실행 이후 도구가 없어지면 배너의 [설치] 로 직접 설치한다.

### 도구 설치: `Services/Tools/`
`ToolPaths`(경로·존재 확인), `YtDlpTool`, `FfmpegTool`, `ToolIo`(HTTP·실행·체크섬 공통)

- yt-dlp: 현재 버전은 `yt-dlp --version`, 최신 버전은 GitHub `releases/latest` 태그. 설치는 `yt-dlp.exe` 를 `tools\` 의 임시 파일에 받고 릴리스의 `SHA2-256SUMS` 와 SHA-256 을 맞춘 뒤 교체한다.
- ffmpeg: BtbN 빌드(`ffmpeg-master-latest-win64-gpl-shared.zip`)를 받아 `checksums.sha256` 과 SHA-256 을 맞춘 뒤 zip 의 `bin` 실행 파일·DLL 을 `tools\` 로 복사한다. 교체 도중 실패하면 `.bak` 으로 되돌린다.
- 체크섬을 찾지 못하거나 형식이 깨졌거나 맞지 않으면 설치하지 않는다(실패로 닫힘). 기존 파일은 그대로 남는다.
- 시간 제한: GitHub API·체크섬 파일 10초, 파일 내려받기 5분, 도구 실행(`--version`) 30초. 재시도는 없다(다음 시작이나 사용자가 다시 누름).
- 도구 탭 [업데이트] 는 큐에 끝나지 않은 항목이 있는 동안 비활성이다.

### 예약 실행: `TaskSchedulerService` · `ScheduledRun`
`Services/TaskSchedulerService.cs`, `Services/ScheduledRun.cs`, `Views/ScheduleView`

- 예약 등록은 `schtasks.exe` 로 작업을 만든다. 작업이 실행하는 명령은 `ytDownloader.exe --scheduled "<작업 이름>"` 이다. 등록·수정·삭제에 관리자 권한이 필요할 수 있다.
- 예약 하나의 설정은 `%APPDATA%\ytDownloader\ytSchedule\<작업 이름>.json` 에 저장한다(`SchedulerSettings`: 채널 URL·저장 경로·포맷·자막·썸네일·폴더 구조·단일 영상·최대 개수·알림).
- `--scheduled` 로 시작하면 창 없이 `ScheduledRun` 이 돈다: 예약 설정 읽기 → 첫 실행 도구 설치만 수행 → 옵션으로 바꿔 큐에 넣기 → 큐가 빌 때까지 대기 → 알림(예약의 알림 설정이 켬이면 트레이 풍선, 약 5초 표시) → 예약 로그 저장 → 종료. 업데이트 확인·종료 확인·`MessageBox` 는 하지 않는다.
- 예약 로그: `ytDownloader_scheduled_log_<yyyyMMdd_HHmmss>.txt`. 폴더는 예약 저장 폴더, 기본 저장 폴더 순으로 로컬 절대 경로인 첫 곳이고, 없으면 `%APPDATA%\ytDownloader\logs`.
- 열린 앱과 예약 프로세스는 큐가 따로라 동시에 받으면 다운로드가 2건 동시에 돈다.

### 알림: `Notifier`
`Services/Notifier.cs`

WinForms `NotifyIcon` 풍선으로 큐가 모두 끝났을 때(일반 실행, 설정의 알림이 켬일 때)와 예약 실행이 끝났을 때 알린다. 아이콘은 첫 알림 때 트레이에 나타나 정리 때 사라진다.

### 설정: `SettingsService`
`Services/SettingsService.cs`

앱 설정(`settings.json`)과 예약 설정을 키 단위로 읽고 쓴다. 없는 키는 기본값이라 새 키를 더해도 이전 파일과 호환된다. 설정 창은 바꾸는 즉시 저장하고, `SettingsChanged` 로 메인 창 Options 를 새 기본값으로 갱신한다.

### 앱 업데이트: `AppUpdateService`
`Services/AppUpdateService.cs`

[업데이트 시스템](#업데이트-시스템) 참고.

---

## 외부 의존성

### yt-dlp
- 역할: 동영상 다운로드·정보 추출. 저장소: https://github.com/yt-dlp/yt-dlp
- 설치 위치: `tools\yt-dlp.exe`. 첫 실행 때 자동 설치, 이후엔 도구 탭·배너에서 직접 업데이트한다.

### ffmpeg
- 역할: 영상·음성 병합, MP3·FLAC 변환, 썸네일·메타데이터 삽입. 저장소: https://github.com/BtbN/FFmpeg-Builds
- 설치 위치: `tools\ffmpeg.exe` 와 DLL. 포맷에 따라 필요 여부가 다르다(`FormatPreset` 의 필요 여부 칸). ffmpeg 가 없을 때의 동작은 `docs/design/ui-revamp.md` Q-J 를 따른다.

---

## 빌드 및 배포

### 로컬 빌드

필요: .NET 8.0 SDK, Windows.

```bash
dotnet build ytDownloader.sln                 # Debug
dotnet build ytDownloader.sln -c Release
```

배포용 포터블 zip(앱 + `updater\` 하위 폴더)은 PowerShell 스크립트로 만든다.

```powershell
./build.ps1 -Version 1.0.0          # ytdownloader.zip 생성 (기본 버전 0.0.0-manual)
./build-setup.ps1 -Version 1.0.0    # 설치 파일 생성 (Inno Setup 6 필요)
```

### GitHub Actions (`.github/workflows/release.yml`)

| 트리거 | 버전 | 결과 |
|---|---|---|
| 수동 실행(`workflow_dispatch`) | `0.0.0-dev-<날짜>` | 태그 `v0.0.0-dev` 의 **프리릴리스** |
| `v*` 태그 푸시 (예: `v1.0.0`) | 태그에서 `v` 를 뺀 값 | 정식 릴리스 |

순서: .NET 8 설정 → 버전 결정 → 앱 게시(`dotnet publish -c Release -r win-x64 --self-contained false -p:Version=…`) → Updater 빌드 → 패키징 → Inno Setup 스크립트 생성·컴파일 → 릴리스 생성. 버전은 `-p:Version` 으로 주입되어 어셈블리 정보 버전이 된다.

릴리스 자산:

| 파일 | 내용 |
|---|---|
| `ytDownloader-setup.exe` | 설치형. `%APPDATA%\ytDownloader\app` 에 설치(관리자 권한 불필요) |
| `ytdownloader.zip` | 포터블. 앱 + `updater\`(Updater.exe) |
| `ytupdater.zip` | 업데이트 실행기만(수동 교체용) |
| `ytDownloaderDefenderFileExclusion.zip` | Defender 제외 스크립트 |

두 zip 에서 `tools\` 와 `*.pdb` 는 빼고 만든다. Linux 개발 환경에는 dotnet 이 없으므로 빌드 확인은 CI 로 한다.

---

## 업데이트 시스템

### 앱 업데이트

1. 시작할 때마다 `AppUpdateService` 가 GitHub Releases API 를 호출한다(타임아웃 10초, 재시도 없음). 실패하면 배너 없이 로그만 남긴다.
2. 가장 최근 릴리스의 태그 버전과 현재 어셈블리 정보 버전을 비교한다.
3. 새 버전이면 메인 창에 배너가 뜬다: [업데이트] 와 [새 기능 보기](릴리스 페이지).
4. [업데이트] 를 누르면 설치 방식에 따라 갈린다. 다운로드가 진행 중이면 중단해도 되는지 먼저 묻는다.

| 설치 방식 | 판별 | 받는 자산 | 동작 |
|---|---|---|---|
| 설치형 | 실행 폴더가 `%APPDATA%\ytDownloader\app` 아래 | `ytDownloader-setup.exe` | 임시 폴더에 받아 설치 프로그램 실행 후 앱 종료 |
| 포터블 | 그 밖 | `ytdownloader.zip` | `Updater.exe` 실행 후 앱 종료 |

### 업데이트 실행기 (`Updater/`)

포터블 설치에서만 쓴다. 본 앱은 `<앱 폴더>\updater\Updater.exe` 를 찾고, 없으면 `<앱 폴더>\Updater.exe` 를 쓴다.

- 실행 인자 3개(공개 진입점, 바꾸지 않는다): `Updater.exe "<zip 경로>" "<설치 폴더>" "<대상 exe>"`
- 하는 일: zip 을 풀어 설치 폴더에 복사하고 본 앱을 다시 실행한다.
- 언어: `%AppData%\ytDownloader\settings.json` 의 `Language` 를 읽기만 한다. `"en"` 이면 영어, 그 밖의 값·파일 없음·1MB 초과·읽기·파싱 실패는 한국어다. 창 제목·상태 문구·오류 메시지가 고른 언어로 나온다. 문구는 Updater 안 문구 표 한 곳에 ko·en 같은 키로 둔다. 설정 읽기 실패는 로그 한 줄(`settings_read_failed`)만 남기고 한국어로 계속하며 업데이트는 막지 않는다.
- 로그(`%TEMP%\updater_debug.log`, `%TEMP%\ytDownloader_updater.log`): 영문 이벤트 형식 `[LEVEL] event key=value`.
- 명세: `docs/spec/updater-docs.md` F1.

---

## 설정 및 상태 파일

모두 `%APPDATA%\ytDownloader\` 아래에 있다.

| 파일 | 내용 | 쓰는 곳 |
|---|---|---|
| `settings.json` | 사용자 설정(다운로드 기본값·테마·언어·알림) | `SettingsService` |
| `ytSchedule\<작업 이름>.json` | 예약 하나의 설정 | `SettingsService` |
| `state.json` | 창 위치·크기, 접힘 상태, 도구 확인 시각·캐시, 첫 실행 설치 기록 | `AppStateStore` |
| `history.json` | 다운로드 기록(최대 500건) | `HistoryStore` |
| `logs\` | 예약 로그 폴백 폴더 | `ScheduledRun` |

### settings.json

```json
{
  "SavePath": "C:\\Users\\Username\\Downloads",
  "SingleVideoOnly": false,
  "DownloadSubtitle": true,
  "SubtitleLang": "ko",
  "SubtitleFormat": "srt",
  "SaveThumbnail": false,
  "UseStructuredFolder": false,
  "Format": 0,
  "MaxDownloads": 5,
  "Theme": "System",
  "Language": "ko",
  "EnableNotification": true,
  "DontShowDefenderWarning": false
}
```

- `Format`: `VideoFormat` 정수. 0 최고화질, 1 1080p, 2 720p, 3 480p, 4 MP3, 5 원본 오디오, 6 FLAC.
- `MaxDownloads`: 0 은 전부(yt-dlp 에 개수 제한을 넘기지 않는다).
- `Theme`: `System`·`Light`·`Dark`. `Language`: `ko`·`en`.
- 이 값들은 "기본값"이다. 메인 창 Options 는 시작할 때 기본값에서 복사한 이번 옵션이고, 바꿔도 저장하지 않는다. 큐에 넣는 순간 옵션이 항목에 복사된다.
- 기본 저장 폴더는 설정 창 일반 탭에서만 바꾼다.

### 예약 설정 (`ytSchedule\<작업 이름>.json`)

`SchedulerSettings` 필드: `TaskName`, `ChannelUrl`, `SavePath`, `Format`, `DownloadSubtitle`, `SubtitleLang`, `SubtitleFormat`, `EnableNotification`, `MaxDownloads`, `SaveThumbnail`, `UseStructuredFolder`, `SingleVideoOnly`. 실행 주기·시간은 작업 스케줄러 쪽에 있다.

### state.json · history.json

`state.json` 은 `AppState` 객체를 통째로 직렬화한 것이고 없는 필드는 기본값이다(창 기본 900×640, 최소 720×520). `history.json` 형식은 [기록](#기록-historystore) 참고. 필드를 추가해도 `version` 은 유지하고, 의미가 바뀔 때만 올린다.

---

## 다국어 지원

### 앱 본체

- 언어 사전: `Resources/Korean.xaml`, `Resources/English.xaml`. 두 파일은 키가 같아야 한다.
- 사용: XAML 에서는 `{DynamicResource Settings_Language}`, 코드에서는 `Loc.T("키", 인자…)`(UI 스레드에서만).
- 서비스는 `Loc` 를 부르지 않는다. 사용자에게 보일 안내는 `LogEntry(키, 인자)` 로 내보내고 `AppLog` 가 UI 스레드에서 문구로 바꾼다. yt-dlp 가 낸 원문 줄은 그대로 보인다.
- 언어 변경은 설정 창 일반 탭에서 하며 바로 적용된다(`App.ApplyLanguage` 가 사전을 교체).

### 업데이트 실행기

본 앱이 저장한 `settings.json` 의 `Language` 를 따라간다([업데이트 실행기](#업데이트-실행기-updater) 참고).

### 설치 프로그램

Inno Setup 설치 마법사는 한국어·영어를 제공한다.

---

## 테마 시스템

- 설정값: `System`(Windows 앱 모드 추종), `Light`, `Dark`.
- 새 설치(설정 파일 없음)만 기본 `System`이다. 설정 파일은 있는데 `Theme` 키가 없으면 `Dark` 를 유지한다.
- `System` 은 `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize` 의 `AppsUseLightTheme` 를 읽어 라이트·다크로 푼다. 값을 읽지 못하면 라이트로 두고 로그를 남긴다. 창이 떠 있는 동안 `SystemEvents.UserPreferenceChanged` 로 Windows 설정 변경을 따라간다(예약 실행은 따라가지 않음). Windows 에서의 동작 확인은 아직 끝나지 않았다.
- 파일: `Themes/DarkTheme.xaml`·`LightTheme.xaml`(색 브러시), `Controls.Inputs.xaml`·`Controls.Lists.xaml`(컨트롤 스타일). 색은 키로 정의하고 `DynamicResource` 로 쓴다.
- 이전 버전은 `System` 값을 모르고 다크로 읽으므로 다운그레이드해도 앱이 깨지지 않는다.

---

## 개발 가이드

### 규칙

- 네이밍: PascalCase(클래스·메서드·속성), camelCase(지역 변수·매개변수), `_camelCase`(private 필드).
- 사용자 문구는 리소스 키로만 쓰고 한국어·영어 사전에 같은 키로 넣는다.
- yt-dlp 인자는 `ArgumentList` 토큰으로만 만든다. 기록·설정 파일에서 읽은 경로 값은 검사한 뒤 쓴다.
- 파일 하나는 수정 사유 하나. 코드 파일은 350줄 안팎을 넘기지 않는다.
- I/O 는 `async/await`. 진단 정보는 `Trace` 로 `이벤트 key=value` 형식으로 남긴다.

### 새 기능을 더할 때

| 하고 싶은 일 | 고칠 곳 |
|---|---|
| 새 포맷 프리셋 | `Models/VideoFormat.cs`(값은 끝에 추가), `Models/FormatPreset.cs`, 언어 사전 2개 |
| 새 큐 상태 | `Models/QueueItem.cs`, `Services/QueueRunner.cs`, `Views/QueueView.xaml`, 언어 사전 2개 |
| 새 설정 | `Models/AppSettings.cs`, `Services/SettingsService.cs`(읽기·쓰기), 설정 창 탭, 언어 사전 2개 |
| 새 배너 종류 | `Models/Banner.cs`, `Services/BannerService.cs`, `Views/BannerHost`, 언어 사전 2개 |

### 디버깅

- 앱 안내와 yt-dlp 출력은 메인 창 하단 로그 패널에 나온다(복사·저장 가능, 메뉴 Ctrl+S 로 저장).
- 내부 진단은 `Trace` 출력(디버거 출력 창)으로 본다.
- 예약 실행은 화면이 없으므로 예약 로그 파일을 본다.
- 단축키: Ctrl+, 설정 창, Ctrl+S 로그 저장.

### 수동 테스트 체크리스트

- [ ] 여러 URL 을 넣어 큐가 순서대로 처리되는지
- [ ] 재생목록 URL 이 항목 하나로 들어가 "n/N 영상" 으로 표시되는지
- [ ] 전체 중지 → 재개로 이어받기
- [ ] 완료한 영상이 기록 탭에 쌓이고 다시 큐에 넣을 수 있는지
- [ ] 같은 URL·포맷 중복이 거부되는지
- [ ] 자막·썸네일 옵션
- [ ] 예약 등록 → 작업 스케줄러에서 실행 → 트레이 알림·예약 로그
- [ ] 테마(시스템·라이트·다크)·언어(한국어·영어) 변경
- [ ] 도구 미설치 배너, 도구 탭 설치·업데이트, 앱 새 버전 배너
- [ ] 다운로드 중 창 닫기 시 종료 확인
- [ ] 포터블·설치형 앱 업데이트(Updater 언어 포함)

---

## 보안 고려사항

- 모든 네트워크 호출은 HTTPS 이며 비인증 GitHub API 의 호출 제한(시간당 60회)을 고려해 시작 때와 24시간마다만 확인한다.
- 도구 설치는 SHA-256 을 확인하고, 확인할 수 없으면 설치하지 않는다.
- URL 은 http(s) 만 받고 사용자 정보·제어 문자·과도한 길이는 거부한다. yt-dlp 에는 인자 토큰으로만 넘긴다.
- 예약 로그에 남기는 URL 은 사용자 정보·쿼리·조각을 뺀 형태다. 예약 로그 폴더는 UNC·장치 경로를 쓰지 않는다.
- `app.manifest` 는 `requireAdministrator` 로 설정되어 실행 시 UAC 승격을 요청한다(예약 작업 등록·수정에 필요).

---

## 알려진 제한사항

1. **Windows 전용**: WPF 와 작업 스케줄러에 의존한다.
2. **yt-dlp 의존**: yt-dlp 의 기능·제약을 그대로 따른다. 출력 형식이 바뀌면 진행 표시·완료 판정이 영향을 받을 수 있다.
3. **YouTube 정책**: 다운로드 정책 변경에 영향을 받을 수 있다.
4. **네트워크 필요**: 다운로드·업데이트에 인터넷이 필요하다.
5. **큐는 저장되지 않는다**: 종료하면 대기·일시 중지됨 항목은 사라지고 다음 실행에서 복원되지 않는다.
6. **프록시·속도 제한·사용자 정의 yt-dlp 인자 입력**은 아직 지원하지 않는다.

---

## 참고 자료

- [yt-dlp 공식 문서](https://github.com/yt-dlp/yt-dlp)
- [ffmpeg 공식 문서](https://ffmpeg.org/documentation.html)
- [WPF 가이드](https://learn.microsoft.com/dotnet/desktop/wpf/)
- [Task Scheduler schtasks 명령](https://learn.microsoft.com/windows-server/administration/windows-commands/schtasks)

### 라이선스

오픈소스이며 yt-dlp 와 ffmpeg 의 라이선스를 따른다: yt-dlp Unlicense, ffmpeg LGPL/GPL(빌드 옵션에 따름).
