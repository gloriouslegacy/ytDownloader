using System;
using System.IO;
using System.IO.Compression;
using System.Threading.Tasks;
using System.Windows;
using System.Text;
using System.Diagnostics;

namespace Updater
{
    public partial class App : Application
    {
        private readonly string logFile =
            Path.Combine(Path.GetTempPath(), "ytDownloader_updater.log");

        protected override void OnStartup(StartupEventArgs e)
        {
            base.OnStartup(e);

            string debugLog = Path.Combine(Path.GetTempPath(), "updater_debug.log");
            try
            {
                File.AppendAllText(debugLog, $"[INFO] updater_started time={DateTime.Now:O}\n", Encoding.UTF8);
                File.AppendAllText(debugLog, $"[INFO] args_raw value={Esc(string.Join(" ", e.Args))}\n", Encoding.UTF8);
                File.AppendAllText(debugLog, $"[INFO] args_count value={e.Args.Length}\n", Encoding.UTF8);

                for (int i = 0; i < e.Args.Length; i++)
                {
                    File.AppendAllText(debugLog, $"[INFO] arg index={i} value='{Esc(e.Args[i])}'\n", Encoding.UTF8);
                }
            }
            catch (Exception ex)
            {
                File.AppendAllText(debugLog, $"[ERROR] debug_log_write_failed error={Esc(ex.Message)}\n", Encoding.UTF8);
            }

            // 문구 언어는 창 생성 전에 정한다. 위 디버그 로그 쓰기 실패와 무관하게 실행
            UpdaterText.Load(msg => File.AppendAllText(debugLog, $"[WARN] {Esc(msg)}\n", Encoding.UTF8));

            var window = new UpdateWindow();
            MainWindow = window;
            window.Show();

            if (e.Args.Length < 3)
            {
                File.AppendAllText(debugLog, $"[ERROR] args_invalid expected=3 actual={e.Args.Length}\n", Encoding.UTF8);
                File.AppendAllText(debugLog, "[ERROR] args_usage format=\"<zipPath> <installDir> <targetExe>\"\n", Encoding.UTF8);

                window.UpdateStatus(UpdaterText.Get("BadArgs", e.Args.Length));
                Task.Delay(5000).ContinueWith(_ => Dispatcher.Invoke(() => Shutdown()));
                return;
            }

            string zipPath = e.Args[0];
            string installDir = e.Args[1];
            string targetExe = e.Args[2];

            File.AppendAllText(debugLog, $"[INFO] args_parsed zipPath='{Esc(zipPath)}' installDir='{Esc(installDir)}' targetExe='{Esc(targetExe)}'\n", Encoding.UTF8);

            Task.Run(() => RunUpdaterAsync(zipPath, installDir, targetExe, window));
        }

        // 로그 값의 줄바꿈을 이스케이프해 한 줄로 만든다(줄 위조 방지, 여러 줄 예외 스택 포함)
        private static string Esc(object? value) =>
            (value?.ToString() ?? "").Replace("\r", "\\r").Replace("\n", "\\n");

        private async Task<bool> TryDeleteFileWithRetry(string filePath, int maxRetries = 5)
        {
            for (int i = 0; i < maxRetries; i++)
            {
                try
                {
                    if (File.Exists(filePath))
                    {
                        File.Delete(filePath);
                        File.AppendAllText(logFile, $"[INFO] file_delete_ok attempt={i + 1}/{maxRetries} path={Esc(filePath)}\n", Encoding.UTF8);
                    }
                    return true;
                }
                catch (Exception ex)
                {
                    File.AppendAllText(logFile, $"[WARN] file_delete_failed attempt={i + 1}/{maxRetries} path={Esc(filePath)} error={Esc(ex.Message)}\n", Encoding.UTF8);

                    if (i < maxRetries - 1)
                    {
                        await Task.Delay(1000 * (i + 1)); // 점진적 지연: 1초, 2초, 3초...

                        // 프로세스 종료 대기
                        await WaitForProcessesToClose(filePath);
                    }
                }
            }
            return false;
        }

        private async Task WaitForProcessesToClose(string filePath)
        {
            try
            {
                string fileName = Path.GetFileNameWithoutExtension(filePath);
                var processes = Process.GetProcessesByName(fileName);

                foreach (var proc in processes)
                {
                    try
                    {
                        File.AppendAllText(logFile, $"[INFO] process_wait name={proc.ProcessName} pid={proc.Id}\n", Encoding.UTF8);

                        if (!await Task.Run(() => proc.WaitForExit(4000))) // 4초 대기
                        {
                            File.AppendAllText(logFile, $"[WARN] process_not_exited name={proc.ProcessName}\n", Encoding.UTF8);
                        }
                    }
                    catch (Exception ex)
                    {
                        File.AppendAllText(logFile, $"[WARN] process_wait_failed error={Esc(ex.Message)}\n", Encoding.UTF8);
                    }
                    finally
                    {
                        proc.Dispose();
                    }
                }
            }
            catch (Exception ex)
            {
                File.AppendAllText(logFile, $"[WARN] process_check_failed error={Esc(ex.Message)}\n", Encoding.UTF8);
            }
        }

        private async Task RunUpdaterAsync(string zipPath, string installDir, string targetExe, UpdateWindow window)
        {
            try
            {
                File.AppendAllText(logFile, $"[INFO] updater_run_started time={DateTime.Now:O}\n", Encoding.UTF8);
                File.AppendAllText(logFile, $"[INFO] run_args zipPath={Esc(zipPath)} installDir={Esc(installDir)} targetExe={Esc(targetExe)}\n", Encoding.UTF8);

                if (!File.Exists(zipPath))
                {
                    window.Dispatcher.Invoke(() => window.UpdateStatus(UpdaterText.Get("ZipMissing")));
                    File.AppendAllText(logFile, $"[ERROR] zip_missing path={Esc(zipPath)}\n", Encoding.UTF8);
                    return;
                }

                window.Dispatcher.Invoke(() => window.UpdateStatus(UpdaterText.Get("Extracting")));

                using (var archive = ZipFile.OpenRead(zipPath))
                {
                    if (archive.Entries.Count == 0)
                    {
                        window.Dispatcher.Invoke(() => window.UpdateStatus(UpdaterText.Get("ZipEmpty")));
                        File.AppendAllText(logFile, $"[ERROR] zip_empty path={Esc(zipPath)}\n", Encoding.UTF8);
                        return;
                    }

                    File.AppendAllText(logFile, $"[INFO] zip_entries count={archive.Entries.Count}\n", Encoding.UTF8);

                    // zip slip 방지 기준: 설치 폴더 전체 경로 + 구분자
                    string installRoot = Path.GetFullPath(installDir)
                        .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + Path.DirectorySeparatorChar;

                    int processedCount = 0;
                    foreach (var entry in archive.Entries)
                    {
                        try
                        {
                            string full = entry.FullName.Replace('\\', '/');

                            // 제외 규칙: tools/, updater/, Updater.exe
                            if (full.StartsWith("tools/", StringComparison.OrdinalIgnoreCase) ||
                                full.StartsWith("updater/", StringComparison.OrdinalIgnoreCase) ||
                                string.Equals(Path.GetFileName(full), "Updater.exe", StringComparison.OrdinalIgnoreCase))
                            {
                                File.AppendAllText(logFile, $"[INFO] entry_skipped entry={Esc(entry.FullName)}\n", Encoding.UTF8);
                                continue;
                            }

                            string destinationPath = Path.GetFullPath(Path.Combine(installDir, entry.FullName));
                            if (!destinationPath.StartsWith(installRoot, StringComparison.OrdinalIgnoreCase))
                            {
                                File.AppendAllText(logFile, $"[WARN] entry_outside_install_dir entry={Esc(entry.FullName)} dest={Esc(destinationPath)}\n", Encoding.UTF8);
                                continue;
                            }
                            File.AppendAllText(logFile, $"[INFO] entry_processing entry={Esc(entry.FullName)} dest={Esc(destinationPath)}\n", Encoding.UTF8);

                            // 폴더인 경우
                            if (string.IsNullOrEmpty(entry.Name))
                            {
                                if (!Directory.Exists(destinationPath))
                                {
                                    Directory.CreateDirectory(destinationPath);
                                    File.AppendAllText(logFile, $"[INFO] dir_created path={Esc(destinationPath)}\n", Encoding.UTF8);
                                }
                                continue;
                            }

                            // 파일인 경우
                            string? directoryPath = Path.GetDirectoryName(destinationPath);
                            if (!string.IsNullOrEmpty(directoryPath) && !Directory.Exists(directoryPath))
                            {
                                Directory.CreateDirectory(directoryPath);
                                File.AppendAllText(logFile, $"[INFO] parent_dir_created path={Esc(directoryPath)}\n", Encoding.UTF8);
                            }

                            // 기존 파일 삭제 (재시도 로직 적용)
                            if (File.Exists(destinationPath))
                            {
                                bool deleted = await TryDeleteFileWithRetry(destinationPath);
                                if (!deleted)
                                {
                                    File.AppendAllText(logFile, $"[ERROR] file_delete_gave_up action=skip path={Esc(destinationPath)}\n", Encoding.UTF8);
                                    continue;
                                }
                            }

                            // 파일 압축 해제
                            entry.ExtractToFile(destinationPath, true);
                            File.AppendAllText(logFile, $"[INFO] entry_extracted entry={Esc(entry.FullName)}\n", Encoding.UTF8);
                            processedCount++;

                            // UI 업데이트
                            window.Dispatcher.Invoke(() =>
                                window.UpdateStatus(UpdaterText.Get("Processing", processedCount, archive.Entries.Count)));
                        }
                        catch (Exception entryEx)
                        {
                            File.AppendAllText(logFile, $"[ERROR] entry_failed entry={Esc(entry.FullName)} error={Esc(entryEx)}\n", Encoding.UTF8);
                        }
                    }
                }

                window.Dispatcher.Invoke(() => window.UpdateStatus(UpdaterText.Get("Done")));
                File.AppendAllText(logFile, "[INFO] update_succeeded\n", Encoding.UTF8);

                // 잠시 대기 후 원래 실행파일 다시 실행
                await Task.Delay(2000);

                if (File.Exists(targetExe))
                {
                    var startInfo = new ProcessStartInfo
                    {
                        FileName = targetExe,
                        UseShellExecute = true,
                        WorkingDirectory = Path.GetDirectoryName(targetExe)
                    };

                    Process.Start(startInfo);
                    File.AppendAllText(logFile, $"[INFO] app_restarted path={Esc(targetExe)}\n", Encoding.UTF8);
                }
                else
                {
                    File.AppendAllText(logFile, $"[ERROR] target_exe_missing path={Esc(targetExe)}\n", Encoding.UTF8);
                }
            }
            catch (Exception ex)
            {
                window.Dispatcher.Invoke(() => window.UpdateStatus(UpdaterText.Get("Error", ex.Message)));
                File.AppendAllText(logFile, $"[ERROR] update_failed error={Esc(ex)}\n", Encoding.UTF8);
                File.AppendAllText(logFile, $"[ERROR] update_failed_stack trace={Esc(ex.StackTrace)}\n", Encoding.UTF8);
            }
            finally
            {
                // ZIP 파일 정리
                try
                {
                    if (File.Exists(zipPath))
                    {
                        File.Delete(zipPath);
                        File.AppendAllText(logFile, "[INFO] zip_deleted\n", Encoding.UTF8);
                    }
                }
                catch (Exception deleteEx)
                {
                    File.AppendAllText(logFile, $"[WARN] zip_delete_failed path={Esc(zipPath)} error={Esc(deleteEx.Message)}\n", Encoding.UTF8);
                }

                await Task.Delay(5000);
                Dispatcher.Invoke(() => Shutdown());
            }
        }
    }
}