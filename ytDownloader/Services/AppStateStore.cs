using System.Diagnostics;
using System.IO;
using Newtonsoft.Json;
using ytDownloader.Models;

namespace ytDownloader.Services
{
    /// <summary>
    /// 창·런타임 상태 저장소 %APPDATA%\ytDownloader\state.json (design D5, F4·F10). AppState 를 JsonConvert 로 통째 읽고 쓴다.
    /// 쓰기는 Mutex 안에서 다시 읽기 → 변경 → 임시 파일 교체라 다른 프로세스(예약)가 쓴 필드를 덮지 않는다.
    /// 없음·깨짐 → 기본값. 실패는 경고 로그만 남기고 앱은 계속 돈다(다음 실행은 기본값, F10).
    /// </summary>
    public sealed class AppStateStore
    {
        private const string MutexName = @"Local\ytDownloader.state";
        private const long MaxFileBytes = 64 * 1024; // 넘으면 깨진 파일로 본다(정상 ≈ 1KB [추정])
        private static readonly TimeSpan MutexTimeout = TimeSpan.FromSeconds(2);
        private static readonly JsonSerializerSettings JsonSettings = new() { TypeNameHandling = TypeNameHandling.None };

        private readonly string _path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ytDownloader", "state.json");

        /// <summary>현재 상태. 없음·깨짐·읽기 실패 → 기본값</summary>
        public AppState Load() => TryRead(out var state) ? state : new AppState();

        /// <summary>Mutex 안에서 다시 읽기 → change → 임시 파일 교체. I/O 경계: 실패는 경고 로그만(파일을 못 읽으면 덮지 않고 건너뜀)</summary>
        public void Update(Action<AppState> change)
        {
            var clock = Stopwatch.StartNew();
            try
            {
                using var mutex = new Mutex(false, MutexName);
                try
                {
                    if (!mutex.WaitOne(MutexTimeout))
                    {
                        Trace.TraceWarning($"state_lock_timeout timeout_ms={MutexTimeout.TotalMilliseconds}");
                        return;
                    }
                }
                catch (AbandonedMutexException)
                {
                    // 다른 프로세스가 잡은 채 죽음 → 소유권은 넘어왔다. 파일은 교체 방식이라 반쯤 쓴 상태가 없다
                    Trace.TraceWarning("state_lock_abandoned");
                }
                try
                {
                    if (!TryRead(out var state))
                        return;
                    change(state);
                    // 실패 때 남은 .tmp 는 다음 쓰기가 덮어쓴다
                    string temp = _path + ".tmp";
                    Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                    File.WriteAllText(temp, JsonConvert.SerializeObject(state, Formatting.Indented, JsonSettings));
                    if (File.Exists(_path))
                        File.Replace(temp, _path, null);
                    else
                        File.Move(temp, _path);
                    Trace.WriteLine($"state_saved elapsed_ms={clock.ElapsedMilliseconds}");
                }
                finally
                {
                    mutex.ReleaseMutex();
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
            {
                Trace.TraceWarning($"state_save_failed {ErrorOf(ex)} elapsed_ms={clock.ElapsedMilliseconds}");
            }
        }

        /// <summary>파일 → 상태. 없음 → 기본값. 깨짐(크기 초과·JSON 오류) → 기본값 + 경고(파일은 다음 쓰기가 덮음). 그 밖의 I/O 실패는 false</summary>
        private bool TryRead(out AppState state)
        {
            state = new AppState();
            try
            {
                var info = new FileInfo(_path);
                if (!info.Exists)
                    return true;
                if (info.Length > MaxFileBytes)
                {
                    Trace.TraceWarning($"state_corrupt_default reason=too_large size={info.Length}");
                    return true;
                }
                state = JsonConvert.DeserializeObject<AppState>(File.ReadAllText(_path), JsonSettings) ?? new AppState();
                return true;
            }
            catch (JsonException ex)
            {
                // 메시지에는 파일 내용이 들어갈 수 있어 타입명만 남긴다
                Trace.TraceWarning($"state_corrupt_default reason=json_error {ErrorOf(ex)}");
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"state_read_failed {ErrorOf(ex)}");
                return false;
            }
        }

        /// <summary>로그용 예외 요약: 타입명 + HResult. 메시지·경로는 사용자 폴더명이 들어갈 수 있어 넣지 않는다</summary>
        private static string ErrorOf(Exception ex) => $"error={ex.GetType().Name} hresult=0x{ex.HResult:X8}";
    }
}
