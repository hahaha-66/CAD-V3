using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using PureCS.Infra.Storage;

namespace PureCS.App
{
    /// <summary>
    /// GUI settings persistence and migration service (L4).
    /// Zero UI, zero AutoCAD, zero Infra.Cad dependencies.
    /// Delegates low-level atomic I/O and V1.7 -> V2.0 migration to AtomicJson.
    /// Mirrored 1:1 from V2 src/app/settings_service.py.
    /// </summary>
    public sealed class SettingsService
    {
        private readonly string _settingsPath;
        private readonly string _backupPath;
        private readonly object _lock;
        private readonly List<string> _warnings;
        private Exception _lastSaveError;

        // V2 Source: src/app/settings_service.py:183-188 (__init__)
        public SettingsService(string settingsPath)
            : this(settingsPath, null, null)
        {
        }

        // V2 Source: src/app/settings_service.py:183-188 (__init__)
        public SettingsService(string settingsPath, string backupPath)
            : this(settingsPath, backupPath, null)
        {
        }

        // V2 Source: src/app/settings_service.py:183-188 (__init__)
        public SettingsService(string settingsPath, string backupPath, object syncLock)
        {
            _settingsPath = settingsPath;
            _backupPath = ResolveBackupPath(settingsPath, backupPath);
            _lock = syncLock != null ? syncLock : new object();
            _warnings = new List<string>();
            _lastSaveError = null;
        }

        public string SettingsPath
        {
            get { return _settingsPath; }
        }

        public string BackupPath
        {
            get { return _backupPath; }
        }

        public object SyncLock
        {
            get { return _lock; }
        }

        public List<string> Warnings
        {
            get { return _warnings; }
        }

        public Exception LastSaveError
        {
            get { return _lastSaveError; }
        }

        // V2 Source: src/app/settings_service.py:19-24 (_resolve_backup_path)
        public static string ResolveBackupPath(string settingsPath, string backupPath)
        {
            return AtomicJson.ResolveBackupPath(settingsPath, backupPath);
        }

        // V2 Source: src/app/settings_service.py:27-29 (read_settings_json)
        public static Dictionary<string, object> ReadSettingsJson(string path)
        {
            return AtomicJson.ReadJsonDict(path);
        }

        // V2 Source: src/app/settings_service.py:32-34 (retry_replace)
        public static void RetryReplace(string source, string destination)
        {
            RetryReplace(source, destination, 5, 0.05);
        }

        // V2 Source: src/app/settings_service.py:32-34 (retry_replace)
        public static void RetryReplace(string source, string destination, int attempts, double delay)
        {
            AtomicJson.RetryReplace(source, destination, attempts, delay);
        }

        // V2 Source: src/app/settings_service.py:37-39 (write_settings_atomically)
        public static void WriteSettingsAtomically(string path, byte[] payload)
        {
            AtomicJson.AtomicWriteBytes(path, payload, 5, 0.05);
        }

        // V2 Source: src/app/settings_service.py:42-56 (copy_settings_backup)
        public static bool CopySettingsBackup(string settingsFile, string backupFile)
        {
            try
            {
                if (string.IsNullOrEmpty(settingsFile) || !File.Exists(settingsFile))
                {
                    return false;
                }
                Dictionary<string, object> loaded = AtomicJson.ReadJsonDict(settingsFile);
                string json = MiniJson.Serialize(loaded, false, true, 1);
                byte[] payload = new UTF8Encoding(false).GetBytes(json);
                AtomicJson.AtomicWriteBytes(backupFile, payload, 5, 0.05);
                return true;
            }
            catch (IOException ex)
            {
                Trace.TraceWarning("SettingsService.CopySettingsBackup failed: " + ex.Message);
                return false;
            }
            catch (UnauthorizedAccessException ex)
            {
                Trace.TraceWarning("SettingsService.CopySettingsBackup access denied: " + ex.Message);
                return false;
            }
            catch (FormatException ex)
            {
                Trace.TraceWarning("SettingsService.CopySettingsBackup invalid JSON: " + ex.Message);
                return false;
            }
            catch (ArgumentException ex)
            {
                Trace.TraceWarning("SettingsService.CopySettingsBackup invalid argument: " + ex.Message);
                return false;
            }
        }

        // V2 Source: src/app/settings_service.py:59-66 (acquire_lock)
        public static bool AcquireLock(object syncLock)
        {
            return AcquireLock(syncLock, 3.0);
        }

        // V2 Source: src/app/settings_service.py:59-66 (acquire_lock)
        public static bool AcquireLock(object syncLock, double timeoutSeconds)
        {
            if (syncLock == null)
            {
                throw new ArgumentNullException("syncLock");
            }
            int timeoutMs = timeoutSeconds <= 0.0 ? 0 : (int)Math.Round(timeoutSeconds * 1000.0);
            return Monitor.TryEnter(syncLock, timeoutMs);
        }

        // V2 Source: src/app/settings_service.py:69-135 (load_gui_settings_payload)
        public static Dictionary<string, object> LoadGuiSettingsPayload(
            string settingsPath,
            string backupPath,
            List<string> warningsOut,
            bool resetWarnings,
            bool migrate)
        {
            return AtomicJson.LoadJsonWithBackup(
                settingsPath,
                backupPath,
                warningsOut,
                resetWarnings,
                migrate);
        }

        // V2 Source: src/app/settings_service.py:138-177 (save_gui_settings_payload)
        public static bool SaveGuiSettingsPayload(
            string settingsPath,
            Dictionary<string, object> data,
            string backupPath,
            object syncLock,
            out Exception error)
        {
            error = null;
            bool acquired = false;
            if (syncLock != null)
            {
                if (!AcquireLock(syncLock, 3.0))
                {
                    error = new TimeoutException("设置写入锁超时");
                    Trace.TraceWarning("SettingsService.SaveGuiSettingsPayload: " + error.Message);
                    return false;
                }
                acquired = true;
            }

            try
            {
                return AtomicJson.SaveJsonWithBackup(settingsPath, data, backupPath, out error);
            }
            finally
            {
                if (acquired)
                {
                    Monitor.Exit(syncLock);
                }
            }
        }

        // V2 Source: src/app/settings_service.py:190-198 (load)
        public Dictionary<string, object> Load()
        {
            return Load(true, true);
        }

        // V2 Source: src/app/settings_service.py:190-198 (load)
        public Dictionary<string, object> Load(bool resetWarnings, bool migrate)
        {
            return LoadGuiSettingsPayload(
                _settingsPath,
                _backupPath,
                _warnings,
                resetWarnings,
                migrate);
        }

        // V2 Source: src/app/settings_service.py:200-211 (save)
        public bool Save(Dictionary<string, object> data)
        {
            Exception error;
            bool ok = SaveGuiSettingsPayload(
                _settingsPath,
                data,
                _backupPath,
                _lock,
                out error);
            _lastSaveError = error;
            return ok;
        }

        // V2 Source: src/app/settings_service.py:213-215 (backup)
        public bool Backup()
        {
            return CopySettingsBackup(_settingsPath, _backupPath);
        }

        // V2 Source: src/app/settings_service.py:217-219 (read_raw)
        public Dictionary<string, object> ReadRaw()
        {
            return ReadRaw(null);
        }

        // V2 Source: src/app/settings_service.py:217-219 (read_raw)
        public Dictionary<string, object> ReadRaw(string path)
        {
            return ReadSettingsJson(string.IsNullOrEmpty(path) ? _settingsPath : path);
        }
    }
}
