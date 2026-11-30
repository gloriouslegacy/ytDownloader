using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Text;
using ytDownloader.Models;

namespace ytDownloader.Services
{
    /// <summary>
    /// yt-dlp 1회 실행 (design D2, IDownloader 구현): 사전 검사 → 실행 → 출력 해석 → 종료 판정.
    /// 인스턴스에 실행 상태가 없어 호출마다 독립이다.
    /// </summary>
    public class DownloadService : IDownloader
    {
        /// <summary>취소 때 프로세스 트리 종료 후 기다리는 시간(F3, design D2)</summary>
        private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(5);

        private readonly string _ytdlpPath;
        private readonly string _ffmpegPath;

        public DownloadService()
        {
            string toolsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "tools");
            _ytdlpPath = Path.Combine(toolsPath, "yt-dlp.exe");
            _ffmpegPath = Path.Combine(toolsPath, "ffmpeg.exe");
        }

        /// <summary>사전 검사(File.Exists·FolderProbe)·프로세스 시작이 호출 스레드(UI)를 막지 않게 스레드 풀에서 돈다(Task.Yield 는 UI 문맥으로 돌아와 쓰지 않음)</summary>
        public Task<DownloadResult> RunAsync(DownloadOptions options, string correlationId, IProgress<DownloadEvent> events, CancellationToken ct) =>
            Task.Run(() => RunCoreAsync(options, correlationId, events, ct));

        private async Task<DownloadResult> RunCoreAsync(DownloadOptions options, string correlationId, IProgress<DownloadEvent> events, CancellationToken ct)
        {
            var clock = Stopwatch.StartNew();
            bool ffmpegAvailable = File.Exists(_ffmpegPath);
            DownloadFailureReason precheck = Precheck(options, correlationId, ffmpegAvailable, events);
            if (precheck != DownloadFailureReason.None)
            {
                Trace.TraceWarning($"download_precheck_failed id={correlationId} reason={precheck}");
                return new DownloadResult(DownloadOutcome.Failed, precheck, null, null, 0, 0);
            }

            // 채널 버튼(IsChannelMode)도 재생목록으로 판정한다
            bool isPlaylist = options.IsChannelMode || !options.SingleVideoOnly;
            Trace.TraceInformation($"download_start id={correlationId} format={options.Format} playlist={isPlaylist} ffmpeg={ffmpegAvailable}");
            events.Report(new DownloadEvent.Progress(DownloadStage.Download, 0, null, null, null, null));
            // 허용 문자가 아닌 자막 언어 → YtDlpArguments 가 자막 옵션을 빼고 진행
            if (options.DownloadSubtitle && !YtDlpArguments.IsSafeSubtitleLang(options.SubtitleLang))
            {
                Trace.TraceWarning($"download_subtitle_lang_rejected id={correlationId}");
                events.Report(new DownloadEvent.Log(new LogEntry("Message_SubtitleLangInvalid", Array.Empty<object?>(), null)));
            }

            var psi = new ProcessStartInfo
            {
                FileName = _ytdlpPath,
                RedirectStandardError = true,
                RedirectStandardOutput = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            // 토큰마다 따로 넘겨 값 안의 따옴표·공백이 인자 경계를 바꾸지 못하게 한다(Arguments 문자열 조립 금지)
            foreach (string arg in YtDlpArguments.Build(options, DateTime.Now, ffmpegAvailable))
                psi.ArgumentList.Add(arg);
            // 환경 변수 설정으로 UTF-8 출력 강제
            psi.EnvironmentVariables["PYTHONIOENCODING"] = "utf-8";
            psi.EnvironmentVariables["PYTHONUTF8"] = "1";

            using var proc = new Process { StartInfo = psi };
            try
            {
                proc.Start();
            }
            catch (Win32Exception ex)
            {
                Trace.TraceError($"download_process_start_failed id={correlationId} error={ex}");
                return new DownloadResult(DownloadOutcome.Failed, DownloadFailureReason.ProcessError, null, null, 0, 0);
            }

            // 파서는 스레드 비안전 → stdout·stderr 두 줄 읽기의 Parse·Report 를 gate 로 직렬화
            var parser = new YtDlpOutputParser();
            var gate = new object();
            // StopFailed 로 반환한 뒤에는 Report 하지 않는다(gate 안에서만 읽고 쓴다)
            bool stopped = false;
            void OnLine(string line)
            {
                lock (gate)
                {
                    if (stopped)
                        return;
                    foreach (DownloadEvent ev in parser.Parse(line))
                        events.Report(ev is DownloadEvent.VideoDone done ? done with { SizeBytes = FileSize(done.FilePath, options.SavePath, correlationId) } : ev);
                }
            }
            Task pumps = Task.WhenAll(PumpAsync(proc.StandardOutput, OnLine, correlationId), PumpAsync(proc.StandardError, OnLine, correlationId));

            bool cancelled = false;
            try
            {
                await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                cancelled = true;
                if (!await StopAsync(proc, correlationId).ConfigureAwait(false))
                {
                    Trace.TraceError($"download_stop_failed id={correlationId} elapsed_ms={clock.ElapsedMilliseconds}");
                    // 프로세스가 살아 있어 읽기는 반환 뒤에도 돈다 → 그 뒤 읽기 예외는 여기서 관찰(미관찰 예외 방지)
                    _ = pumps.ContinueWith(t => Trace.TraceWarning($"download_pump_failed id={correlationId} error={t.Exception}"), TaskContinuationOptions.OnlyOnFaulted);
                    lock (gate)
                    {
                        stopped = true;
                        return new DownloadResult(DownloadOutcome.Failed, DownloadFailureReason.StopFailed, null, parser.LastErrorLine, parser.DoneCount, 0);
                    }
                }
            }
            await pumps.ConfigureAwait(false);

            DownloadResult result = YtDlpOutputParser.Judge(proc.ExitCode, cancelled, isPlaylist, parser.DoneCount, parser.ErrorCount, parser.LastErrorLine);
            Trace.TraceInformation($"download_end id={correlationId} outcome={result.Outcome} reason={result.Reason} exit={result.ExitCode} done={result.DoneCount} failed={result.FailedVideoCount} elapsed_ms={clock.ElapsedMilliseconds}");
            return result;
        }

        /// <summary>사전 검사(F1·F2): http·https URL 아님 → yt-dlp 없음 → 표에 없는 포맷 → ffmpeg 필요 프리셋인데 ffmpeg·대안 인자 없음 → 저장 폴더 쓰기 불가 순. 통과면 None</summary>
        private DownloadFailureReason Precheck(DownloadOptions options, string correlationId, bool ffmpegAvailable, IProgress<DownloadEvent> events)
        {
            // shortcut: 맞는 사유 값이 없어 URL·포맷 거부는 ProcessError + LogEntry 키로 구분, DownloadFailureReason 에 사유 값이 생기면 교체
            if (options.Url is null
                || (!options.Url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                    && !options.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)))
            {
                Trace.TraceWarning($"download_url_rejected id={correlationId}");
                events.Report(new DownloadEvent.Log(new LogEntry("Message_DownloadUrlRejected", Array.Empty<object?>(), null)));
                return DownloadFailureReason.ProcessError;
            }

            if (!File.Exists(_ytdlpPath))
                return DownloadFailureReason.YtDlpMissing;

            // 표에 없는 포맷(손상된 설정 파일)은 -P·-o 없이 작업 폴더에 저장되므로 실행하지 않는다
            FormatPreset? preset = FormatPreset.All.FirstOrDefault(p => p.Id == options.Format);
            if (preset is null)
            {
                Trace.TraceWarning($"download_format_unknown id={correlationId} format={options.Format}");
                events.Report(new DownloadEvent.Log(new LogEntry("Message_UnknownFormat", Array.Empty<object?>(), null)));
                return DownloadFailureReason.ProcessError;
            }
            if (!ffmpegAvailable && preset is { RequiresFfmpeg: true, ArgsWithoutFfmpeg: null })
                return DownloadFailureReason.FfmpegMissing;

            return FolderProbe.CanWrite(options.SavePath, correlationId) ? DownloadFailureReason.None : DownloadFailureReason.FolderNotWritable;
        }

        /// <summary>줄 단위 읽기. ReadLineAsync 는 \r·\n·\r\n 모두에서 끊어 \r 진행 줄도 한 줄씩 넘긴다.
        /// 한 줄 처리 예외는 기록하고 다음 줄을 읽는다 — 읽기가 멈추면 yt-dlp 가 가득 찬 파이프에 막힌다</summary>
        private static async Task PumpAsync(StreamReader reader, Action<string> onLine, string correlationId)
        {
            string? line;
            while ((line = await reader.ReadLineAsync().ConfigureAwait(false)) != null)
            {
                try
                {
                    onLine(line);
                }
                catch (Exception ex)
                {
                    // 작업 단위(한 줄) 경계: 해석·보고 결함으로 다운로드를 멈추지 않는다. 줄 원문은 경로가 들어 있어 남기지 않는다
                    Trace.TraceError($"download_line_failed id={correlationId} error={ex}");
                }
            }
        }

        /// <summary>완료 파일 크기(F5). 경로가 잘못됐거나 접근할 수 없으면 null(크기 모름).
        /// 경로는 yt-dlp 출력(원격 제목이 섞임)이라 장치 경로(\\?\·\\.\)·저장 폴더 밖이면 조회하지 않는다 — 다른 호스트 SMB 조회 방지.
        /// UNC 는 저장 폴더 자체가 UNC 이고 그 아래일 때만 통과(사용자가 고른 호스트)</summary>
        private static long? FileSize(string path, string savePath, string correlationId)
        {
            try
            {
                string root = Path.GetFullPath(savePath);
                if (!Path.EndsInDirectorySeparator(root))
                    root += Path.DirectorySeparatorChar;
                // 상대 경로는 저장 폴더 기준으로 푼다. \\?\·\??\ 는 GetFullPath 가 .. 를 풀지 않아 접두 비교를 우회하므로 먼저 거부
                string full = Path.GetFullPath(path, root);
                string? rejected = full.StartsWith(@"\\?\", StringComparison.Ordinal) || full.StartsWith(@"\\.\", StringComparison.Ordinal) || full.StartsWith(@"\??\", StringComparison.Ordinal) ? "device_path"
                    : !full.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? "outside_save_path"
                    : null;
                if (rejected != null)
                {
                    Trace.TraceWarning($"download_file_size_rejected id={correlationId} reason={rejected}");
                    return null;
                }
                var file = new FileInfo(full);
                return file.Exists ? file.Length : null;
            }
            // PathTooLongException·FileNotFoundException(Exists 뒤 삭제)은 IOException 에 포함
            catch (Exception ex) when (ex is IOException or ArgumentException or NotSupportedException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"download_file_size_failed id={correlationId} error={ex}");
                return null;
            }
        }

        /// <summary>프로세스 트리를 끝내고 최대 StopTimeout 기다린다(F3). 끝났으면 true</summary>
        private static async Task<bool> StopAsync(Process proc, string correlationId)
        {
            try
            {
                proc.Kill(entireProcessTree: true);
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException or AggregateException)
            {
                // 이미 끝났으면 InvalidOperationException — 아래 대기가 바로 끝난다. 못 끝냈으면 대기 시간 초과로 판정
                Trace.TraceWarning($"download_kill_failed id={correlationId} error={ex}");
            }

            using var timeout = new CancellationTokenSource(StopTimeout);
            try
            {
                await proc.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
        }

        // ── 호환(임시) ──
        // shortcut: 기존 호출 형태 유지 — MainWindow 생성자의 이벤트 구독, MainWindow.Scheduled.cs 의 await StartDownloadAsync. 6단계(ScheduledRun)에서 이 구역 삭제

        /// <summary>호환: yt-dlp 원문 로그 줄</summary>
        public event Action<string>? LogMessage;

        /// <summary>호환: 로그 외 실행 이벤트(Progress·VideoDone)</summary>
        public event EventHandler<DownloadEvent>? ProgressChanged;

        /// <summary>호환: 실행이 끝나면 결과와 함께 1회(결과 무관)</summary>
        public event EventHandler<DownloadResult>? DownloadCompleted;

        /// <summary>호환: 취소 없이 RunAsync 1회. UI 스레드에서 부른다(Progress 가 이벤트를 그 스레드로 보낸다)</summary>
        public async Task StartDownloadAsync(DownloadOptions options)
        {
            var events = new Progress<DownloadEvent>(ev =>
            {
                if (ev is DownloadEvent.Log { Entry.Text: string text })
                    LogMessage?.Invoke(text);
                else
                    ProgressChanged?.Invoke(this, ev);
            });
            DownloadResult result = await RunAsync(options, Guid.NewGuid().ToString("N")[..8], events, CancellationToken.None);
            DownloadCompleted?.Invoke(this, result);
        }
    }
}
