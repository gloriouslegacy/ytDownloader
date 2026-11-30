using System.Diagnostics;
using System.IO;
using Newtonsoft.Json;
using ytDownloader.Models;

namespace ytDownloader.Services
{
    /// <summary>
    /// 기록 저장소 %APPDATA%\ytDownloader\history.json (design D3, F5). 형식 { "version": 1, "items": [...] }, 최신이 앞, 최대 500.
    /// 예약 프로세스와 함께 쓰므로 모든 읽기·쓰기는 이름 있는 Mutex 안에서 한다: 다시 읽기 → 변경 적용 → 500 초과분 자름 → 임시 파일 쓰고 교체.
    /// 쓰기 실패는 예외 대신 false. 그때 변경은 메모리(Items)에 남기고 다음 쓰기 때 다시 적용한다(이번 실행 동안 유지).
    /// 기록 삭제·전체 삭제는 기록만 지우고 다운로드한 파일은 건드리지 않는다.
    /// </summary>
    public sealed class HistoryStore
    {
        public const int MaxItems = 500;
        private const int FormatVersion = 1;
        private const long MaxFileBytes = 10 * 1024 * 1024; // 넘으면 깨진 파일로 본다(500건 ≈ 250KB [추정])
        private const string MutexName = @"Local\ytDownloader.history";
        private static readonly TimeSpan MutexTimeout = TimeSpan.FromSeconds(5);
        private static readonly JsonSerializerSettings JsonSettings = new() { TypeNameHandling = TypeNameHandling.None };

        private readonly string _path;
        private readonly List<Action<List<HistoryRecord>>> _unsaved = new();
        private IReadOnlyList<HistoryRecord> _items = Array.Empty<HistoryRecord>();

        public HistoryStore()
        {
            _path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "ytDownloader", "history.json");
        }

        /// <summary>현재 기록(최신이 앞). 파일 내용 + 아직 저장하지 못한 이번 실행의 변경</summary>
        public IReadOnlyList<HistoryRecord> Items => _items;

        /// <summary>가장 최근 호출(Load·Add·Remove·Clear)의 다시 읽기에서 깨진 파일을 .bak 으로 옮기고 빈 기록으로 시작했으면 true. 화면이 History_CorruptRecovered 경고를 띄우는 데 쓴다</summary>
        public bool LastLoadRecovered { get; private set; }

        /// <summary>파일을 다시 읽어 Items 를 갱신한다(시작 시·기록 탭 열 때, 다른 프로세스 추가분 반영). 저장 못 한 변경이 있으면 이때 다시 저장한다. 읽기·저장 실패면 false(읽기 실패면 Items 는 이전 값)</summary>
        public bool Load() => Run("load", null);

        /// <summary>맨 앞에 추가. 같은 FilePath 가 이미 있으면 넣지 않는다(재개·재시도). 쓰기 실패면 false(Items 에는 남음)</summary>
        public bool Add(HistoryRecord record)
        {
            ArgumentNullException.ThrowIfNull(record);
            if (string.IsNullOrWhiteSpace(record.FilePath))
                throw new ArgumentException("FilePath is required", nameof(record));

            Trace.TraceInformation($"history_add id={record.Id} source={record.Source}");
            return Run("add", list =>
            {
                if (!list.Any(r => string.Equals(r.FilePath, record.FilePath, StringComparison.OrdinalIgnoreCase)))
                    list.Insert(0, record);
            });
        }

        /// <summary>기록 1건 삭제(파일은 남김). 쓰기 실패면 false</summary>
        public bool Remove(string id)
        {
            Trace.TraceInformation($"history_remove id={id}");
            return Run("remove", list => list.RemoveAll(r => r.Id == id));
        }

        /// <summary>기록 전체 삭제(파일은 남김). 쓰기 실패면 false</summary>
        public bool Clear()
        {
            Trace.TraceInformation("history_clear");
            return Run("clear", list => list.Clear());
        }

        /// <summary>
        /// Mutex 안에서 다시 읽기 → 저장 못 한 변경 + 이번 변경 적용 → 자르기 → (변경이 있으면) 쓰기. I/O 경계: 실패는 로그 + false.
        /// 같은 프로세스의 다른 스레드도 Mutex 가 직렬화하므로 _items·_unsaved 는 이 안에서만 바꾼다(잠금 시간 초과 경로 제외).
        /// </summary>
        private bool Run(string op, Action<List<HistoryRecord>>? change)
        {
            var clock = Stopwatch.StartNew();
            LastLoadRecovered = false;
            Mutex mutex;
            try
            {
                mutex = new Mutex(false, MutexName);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or WaitHandleCannotBeOpenedException)
            {
                // 복구: 같은 이름을 다른 권한·다른 종류의 핸들이 쥐고 있음 → 잠금 없이 메모리에만 두고 앱은 계속 돈다
                Trace.TraceWarning($"history_lock_unavailable op={op} {ErrorOf(ex)}");
                return KeepInMemory(change);
            }
            using var mutexScope = mutex;
            try
            {
                if (!mutex.WaitOne(MutexTimeout))
                {
                    Trace.TraceWarning($"history_lock_timeout op={op} timeout_ms={MutexTimeout.TotalMilliseconds}");
                    return KeepInMemory(change);
                }
            }
            catch (AbandonedMutexException)
            {
                // 다른 프로세스가 잡은 채 죽음 → 소유권은 넘어왔다. 파일은 교체 방식이라 반쯤 쓴 상태가 없다
                Trace.TraceWarning($"history_lock_abandoned op={op}");
            }

            try
            {
                if (!TryRead(out var list, out bool idsReissued))
                    return KeepInMemory(change);

                if (change != null)
                    _unsaved.Add(change);
                foreach (var pending in _unsaved)
                    pending(list);
                if (list.Count > MaxItems)
                    list.RemoveRange(MaxItems, list.Count - MaxItems);
                _items = list;

                // 새로 발급한 Id 는 바로 저장해야 다음 다시 읽기(Remove 등)에서도 같은 Id 로 찾는다
                if (_unsaved.Count == 0 && !idsReissued)
                    return true;
                if (!TryWrite(list, op))
                    return false;
                _unsaved.Clear();
                Trace.WriteLine($"history_saved op={op} count={list.Count} elapsed_ms={clock.ElapsedMilliseconds}");
                return true;
            }
            finally
            {
                mutex.ReleaseMutex();
            }
        }

        /// <summary>잠금을 못 잡았거나 파일을 못 읽었을 때: 이번 변경을 메모리 목록에만 적용하고 다음 쓰기 때 다시 적용하도록 남긴다. 항상 false</summary>
        private bool KeepInMemory(Action<List<HistoryRecord>>? change)
        {
            if (change == null)
                return false;
            // shortcut: 잠금 시간 초과 경로는 Mutex 밖이라 같은 프로세스 다른 스레드와 동시에 오면 직렬화되지 않음, 기록을 UI 스레드 밖에서 부르게 되면 lock 추가
            _unsaved.Add(change);
            var memory = new List<HistoryRecord>(_items);
            change(memory);
            if (memory.Count > MaxItems)
                memory.RemoveRange(MaxItems, memory.Count - MaxItems);
            _items = memory;
            return false;
        }

        /// <summary>파일 → 목록. 없으면 빈 목록. 깨짐(크기 초과·JSON 오류·형식 아님)은 .bak 으로 옮기고 빈 목록(LastLoadRecovered). 빈·중복 Id 는 새로 발급(idsReissued). 그 밖의 I/O 실패는 false</summary>
        private bool TryRead(out List<HistoryRecord> list, out bool idsReissued)
        {
            list = new List<HistoryRecord>();
            idsReissued = false;
            try
            {
                var info = new FileInfo(_path);
                if (!info.Exists)
                    return true;

                HistoryFile? file = null;
                string reason = "too_large";
                if (info.Length <= MaxFileBytes)
                {
                    try
                    {
                        file = JsonConvert.DeserializeObject<HistoryFile>(File.ReadAllText(_path), JsonSettings);
                        reason = "not_history_format";
                    }
                    catch (JsonException ex)
                    {
                        // 메시지에는 파일 내용·경로가 들어갈 수 있어 타입명과 줄 번호만 남긴다
                        int? line = ex switch { JsonReaderException r => r.LineNumber, JsonSerializationException s => s.LineNumber, _ => null };
                        reason = $"json_error {ErrorOf(ex)} line={line}";
                    }
                }

                if (file?.Items == null)
                {
                    File.Move(_path, _path + ".bak", overwrite: true);
                    LastLoadRecovered = true;
                    Trace.TraceWarning($"history_corrupt_recovered reason={reason} size={info.Length} backup=history.json.bak");
                    return true;
                }

                // 외부 입력 경계: 빈 원소·필수 값 없는 원소는 버리고, 빈·중복 Id 는 새로 발급한다(Remove 가 Id 로 찾으므로)
                list = file.Items.Where(r => r != null && !string.IsNullOrWhiteSpace(r.FilePath) && r.Options != null).ToList();
                var seenIds = new HashSet<string>();
                foreach (var record in list.Where(r => string.IsNullOrWhiteSpace(r.Id) || !seenIds.Add(r.Id)))
                {
                    record.Id = Guid.NewGuid().ToString("N");
                    idsReissued = true;
                }
                if (idsReissued)
                    Trace.TraceWarning("history_ids_reissued");
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"history_read_failed {ErrorOf(ex)}");
                return false;
            }
        }

        /// <summary>임시 파일에 다 쓴 뒤 교체(부분 상태를 남기지 않음). 실패하면 임시 파일을 지우고 false</summary>
        private bool TryWrite(List<HistoryRecord> list, string op)
        {
            string temp = _path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                File.WriteAllText(temp, JsonConvert.SerializeObject(new HistoryFile { Version = FormatVersion, Items = list }, Formatting.Indented, JsonSettings));
                if (File.Exists(_path))
                    File.Replace(temp, _path, null);
                else
                    File.Move(temp, _path);
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Trace.TraceWarning($"history_write_failed op={op} count={list.Count} {ErrorOf(ex)}");
                TryDeleteTemp(temp);
                return false;
            }
        }

        private static void TryDeleteTemp(string temp)
        {
            try
            {
                File.Delete(temp);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 복구: 남은 임시 파일은 다음 쓰기가 덮어쓴다
                Trace.TraceWarning($"history_temp_delete_failed {ErrorOf(ex)}");
            }
        }

        /// <summary>로그용 예외 요약: 타입명 + HResult(16진, 원인 구분용 — 공유 위반 0x80070020 등). 메시지·경로는 사용자 폴더명이 들어갈 수 있어 넣지 않는다</summary>
        private static string ErrorOf(Exception ex) => $"error={ex.GetType().Name} hresult=0x{ex.HResult:X8}";

        private sealed class HistoryFile
        {
            [JsonProperty("version")]
            public int Version { get; set; }

            [JsonProperty("items")]
            public List<HistoryRecord>? Items { get; set; }
        }
    }
}
