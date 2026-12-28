using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.EditorInput;

namespace PureCS.Infra.Cad
{
    /// <summary>
    /// Thread-safe pure-C# logging to %LOCALAPPDATA%\AutoCutCADPlugin\logs\purecs.log
    /// with explicit CadMessage helper for minimal AutoCAD command-line output.
    /// </summary>
    public static class PluginLog
    {
        private const long MaxLogFileBytes = 2L * 1024L * 1024L;
        private const int MaxLogBackups = 7;
        private static readonly UTF8Encoding Utf8NoBom = new UTF8Encoding(false);
        private static readonly object SyncRoot = new object();
        private static readonly Stopwatch _runTimer = new Stopwatch();
        private static bool _runTimerStarted = false;

        public static bool HasRunTimer
        {
            get { return _runTimerStarted; }
        }

        public static void ResetRunTimer()
        {
            _runTimer.Reset();
            _runTimerStarted = false;
        }

        public static void StartRunTimer()
        {
            _runTimerStarted = true;
            if (!_runTimer.IsRunning)
            {
                _runTimer.Start();
            }
        }

        public static void StopRunTimer()
        {
            if (_runTimer.IsRunning)
            {
                _runTimer.Stop();
            }
        }

        public static string FormatRunElapsed()
        {
            double sec = _runTimer.Elapsed.TotalSeconds;
            if (sec < 0.0)
            {
                sec = 0.0;
            }
            if (sec < 60.0)
            {
                return sec.ToString("0.00", CultureInfo.InvariantCulture) + " 秒";
            }
            int m = (int)(sec / 60.0);
            double rem = sec - m * 60.0;
            return m.ToString(CultureInfo.InvariantCulture) + " 分 " +
                rem.ToString("0.0", CultureInfo.InvariantCulture) + " 秒";
        }

        public static string AppendRunElapsed(string message)
        {
            StopRunTimer();
            if (!_runTimerStarted || string.IsNullOrEmpty(message))
            {
                return message;
            }
            if (message.IndexOf("耗时", StringComparison.Ordinal) >= 0)
            {
                return message;
            }
            string elapsed = FormatRunElapsed();
            if (message.EndsWith("。", StringComparison.Ordinal))
            {
                return message.Substring(0, message.Length - 1) +
                    "（耗时 " + elapsed + "）。";
            }
            return message + "（耗时 " + elapsed + "）";
        }

        public static void CadRunning()
        {
            StartRunTimer();
            CadMessage("正在运行中，请稍等...");
        }

        public static string LogPath
        {
            get
            {
                string baseDir = Environment.GetFolderPath(
                    Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(baseDir))
                {
                    baseDir = Environment.GetFolderPath(
                        Environment.SpecialFolder.ApplicationData);
                }
                if (string.IsNullOrEmpty(baseDir))
                {
                    baseDir = Path.GetTempPath();
                }
                return Path.Combine(
                    Path.Combine(
                        Path.Combine(baseDir, "AutoCutCADPlugin"),
                        "logs"),
                    "purecs.log");
            }
        }

        // V2 Source: src/app_logging.py:86-99 (get_logger)
        public static void Info(string message)
        {
            Write("INFO", message);
        }

        // V2 Source: src/app_logging.py:86-99 (get_logger)
        public static void Warn(string message)
        {
            Write("WARN", message);
        }

        // V2 Source: src/app_logging.py:86-99 (get_logger)
        public static void Error(string message)
        {
            Write("ERROR", message);
        }

        // V2 Source: src/app_logging.py:186-200 (log_exception)
        public static void Exception(string context, Exception exception)
        {
            string detail = exception == null ? "(null)" : exception.ToString();
            Write("ERROR", context + ": " + detail);
        }

        private static string FormatLine(string level, string text)
        {
            return "[" +
                DateTime.Now.ToString(
                    "yyyy-MM-dd HH:mm:ss.fff",
                    CultureInfo.InvariantCulture) +
                "] [" + level + "] " + (text ?? "");
        }

        // V2 Source: src/app_logging.py:51-83 (_ensure_initialized)
        private static void Write(string level, string message)
        {
            string line = FormatLine(level, message);

            lock (SyncRoot)
            {
                WriteFile(line);
                WriteConsole(line);
            }
        }

        // V2 Source: src/autocut.py:332-345 (cad_message)
        public static void CadMessage(string message)
        {
            if (string.IsNullOrEmpty(message))
            {
                return;
            }
            Editor editor = null;
            try
            {
                Document document =
                    Application.DocumentManager.MdiActiveDocument;
                if (document != null)
                {
                    editor = document.Editor;
                }
            }
            catch (Exception ex)
            {
                string line = FormatLine(
                    "WARN",
                    "PluginLog.CadMessage failed to get editor: " + ex.Message);
                lock (SyncRoot)
                {
                    WriteFile(line);
                }
                return;
            }
            CadMessage(editor, message);
        }

        // V2 Source: src/autocut.py:332-345 (cad_message with explicit editor)
        public static void CadMessage(Editor editor, string message)
        {
            if (editor == null || string.IsNullOrEmpty(message))
            {
                return;
            }
            string formatted = message.StartsWith("\n", StringComparison.Ordinal)
                ? message
                : "\n" + message;
            try
            {
                editor.WriteMessage(formatted);
            }
            catch (Exception ex)
            {
                string line = FormatLine(
                    "WARN",
                    "PluginLog.CadMessage failed: " + ex.Message);
                lock (SyncRoot)
                {
                    WriteFile(line);
                }
            }
        }

        private static void RotateLogIfNeeded(string path)
        {
            try
            {
                if (!File.Exists(path))
                {
                    return;
                }
                FileInfo info = new FileInfo(path);
                if (info.Length < MaxLogFileBytes)
                {
                    return;
                }
                string oldest = path + "." +
                    MaxLogBackups.ToString(CultureInfo.InvariantCulture);
                if (File.Exists(oldest))
                {
                    File.Delete(oldest);
                }
                for (int i = MaxLogBackups - 1; i >= 1; i--)
                {
                    string src = path + "." +
                        i.ToString(CultureInfo.InvariantCulture);
                    if (File.Exists(src))
                    {
                        string dst = path + "." +
                            (i + 1).ToString(CultureInfo.InvariantCulture);
                        if (File.Exists(dst))
                        {
                            File.Delete(dst);
                        }
                        File.Move(src, dst);
                    }
                }
                string firstBackup = path + ".1";
                if (File.Exists(firstBackup))
                {
                    File.Delete(firstBackup);
                }
                File.Move(path, firstBackup);
            }
            catch (Exception ex)
            {
                try
                {
                    Console.Error.WriteLine(
                        "PluginLog: log rotation failed ('" + path + "'): " +
                        ex.Message);
                }
                catch (Exception stderrEx)
                {
                    Trace.TraceError(
                        "PluginLog: rotation error reporting failed: " +
                        stderrEx.Message + " (original: " + ex.Message + ")");
                }
            }
        }

        // V2 Source: src/app_logging.py:51-83 (_ensure_initialized)
        private static void WriteFile(string line)
        {
            string path = LogPath;
            try
            {
                string directory = Path.GetDirectoryName(path);
                if (!Directory.Exists(directory))
                {
                    Directory.CreateDirectory(directory);
                }
                RotateLogIfNeeded(path);
                using (FileStream stream = new FileStream(
                    path,
                    FileMode.Append,
                    FileAccess.Write,
                    FileShare.ReadWrite))
                {
                    byte[] bytes = Utf8NoBom.GetBytes(
                        line + Environment.NewLine);
                    stream.Write(bytes, 0, bytes.Length);
                    stream.Flush();
                }
            }
            catch (Exception ex)
            {
                Trace.TraceError(
                    "PluginLog: file write failed ('" + path + "'): " +
                    ex.Message);
            }
        }

        // V2 Source: src/autocut.py:314-329 (log)
        private static void WriteConsole(string line)
        {
            try
            {
                Console.WriteLine(line);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning(
                    "PluginLog: console write failed: " + ex.Message);
            }
        }
    }
}
