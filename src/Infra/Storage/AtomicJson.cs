using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;
using PureCS.Contracts;

namespace PureCS.Infra.Storage
{
    /// <summary>
    /// Atomic JSON file I/O and non-destructive V1.7 -> V2.0 settings migration.
    /// Mirrored from V2 src/infra/storage/atomic_json.py.
    /// </summary>
    public static class AtomicJson
    {
        public const int CURRENT_SETTINGS_SCHEMA_VERSION = 2;

        private const int MOVEFILE_REPLACE_EXISTING = 0x1;
        private const int MOVEFILE_WRITE_THROUGH = 0x8;

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool MoveFileEx(
            string lpExistingFileName,
            string lpNewFileName,
            int dwFlags);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool FlushFileBuffers(SafeFileHandle hFile);

        // V2 Source: src/app/settings_service.py:19-24 (_resolve_backup_path)
        public static string ResolveBackupPath(string settingsPath, string backupPath)
        {
            if (!string.IsNullOrEmpty(backupPath))
            {
                return backupPath;
            }
            if (string.IsNullOrEmpty(settingsPath))
            {
                return null;
            }
            return settingsPath + ".bak";
        }

        // V2 Source: src/infra/storage/atomic_json.py:24-40 (_decode_json_value)
        public static object DecodeJsonValue(byte[] rawBytes)
        {
            if (rawBytes == null)
            {
                throw new ArgumentNullException("rawBytes");
            }

            UTF8Encoding strictUtf8 = new UTF8Encoding(false, true);
            Encoding fallback = null;
            try
            {
                fallback = Encoding.GetEncoding(
                    0,
                    EncoderFallback.ExceptionFallback,
                    DecoderFallback.ExceptionFallback);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning(
                    "AtomicJson: system ANSI encoding unavailable: " + ex.Message);
                fallback = Encoding.Default;
            }

            string text;
            try
            {
                text = strictUtf8.GetString(rawBytes);
            }
            catch (DecoderFallbackException utf8Error)
            {
                try
                {
                    text = fallback.GetString(rawBytes);
                }
                catch (Exception fallbackError)
                {
                    throw new FormatException(
                        "Unable to decode JSON file as UTF-8 or MBCS: " +
                        utf8Error.Message + " / " + fallbackError.Message,
                        fallbackError);
                }
            }

            if (text.Length > 0 && text[0] == '\uFEFF')
            {
                text = text.Substring(1);
            }
            return MiniJson.Parse(text);
        }

        // V2 Source: src/infra/storage/atomic_json.py:42-55 (retry_replace)
        public static void RetryReplace(
            string source,
            string destination,
            int retries,
            double delay)
        {
            int attempts = Math.Max(1, retries);
            IOException lastError = null;
            for (int index = 0; index < attempts; index++)
            {
                if (MoveFileEx(
                    source,
                    destination,
                    MOVEFILE_REPLACE_EXISTING | MOVEFILE_WRITE_THROUGH))
                {
                    return;
                }

                int nativeError = Marshal.GetLastWin32Error();
                lastError = new IOException(
                    "MoveFileEx failed (Win32 error " +
                    nativeError.ToString(CultureInfo.InvariantCulture) + ").");
                if (index + 1 < attempts && delay > 0.0)
                {
                    int sleepMs = (int)Math.Round(delay * 1000.0);
                    if (sleepMs > 0)
                    {
                        Thread.Sleep(sleepMs);
                    }
                }
            }
            throw lastError;
        }

        // V2 Source: src/infra/storage/atomic_json.py:57-90 (atomic_write_bytes)
        public static void AtomicWriteBytes(
            string path,
            byte[] rawBytes,
            int retries,
            double delay)
        {
            if (string.IsNullOrEmpty(path))
            {
                throw new ArgumentNullException("path");
            }
            if (rawBytes == null)
            {
                throw new ArgumentNullException("rawBytes");
            }

            string fullPath = Path.GetFullPath(path);
            string directory = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrEmpty(directory))
            {
                directory = ".";
            }
            if (!Directory.Exists(directory))
            {
                try
                {
                    Directory.CreateDirectory(directory);
                }
                catch (IOException)
                {
                    if (!Directory.Exists(directory))
                    {
                        throw;
                    }
                }
                catch (UnauthorizedAccessException)
                {
                    if (!Directory.Exists(directory))
                    {
                        throw;
                    }
                }
            }

            string tempPath = Path.Combine(
                directory,
                ".atomic-" + Guid.NewGuid().ToString("N") + ".tmp");
            bool tempCreated = false;
            try
            {
                using (FileStream stream = new FileStream(
                    tempPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None))
                {
                    tempCreated = true;
                    stream.Write(rawBytes, 0, rawBytes.Length);
                    stream.Flush();
                    if (!FlushFileBuffers(stream.SafeFileHandle))
                    {
                        int nativeError = Marshal.GetLastWin32Error();
                        throw new IOException(
                            "FlushFileBuffers failed (Win32 error " +
                            nativeError.ToString(CultureInfo.InvariantCulture) + ").");
                    }
                }

                RetryReplace(tempPath, fullPath, retries, delay);
                tempPath = null;
            }
            finally
            {
                if (tempPath != null && tempCreated && File.Exists(tempPath))
                {
                    try
                    {
                        File.Delete(tempPath);
                    }
                    catch (Exception cleanupError)
                    {
                        Trace.TraceError(
                            "AtomicJson: failed to clean temporary file '" +
                            tempPath + "': " + cleanupError.Message);
                    }
                }
            }
        }

        // V2 Source: src/infra/storage/atomic_json.py:92-100 (copy_file_atomically)
        public static void CopyFileAtomically(
            string source,
            string destination,
            int retries,
            double delay)
        {
            byte[] rawBytes;
            using (FileStream stream = new FileStream(
                source,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite))
            {
                rawBytes = new byte[stream.Length];
                int offset = 0;
                while (offset < rawBytes.Length)
                {
                    int read = stream.Read(
                        rawBytes,
                        offset,
                        rawBytes.Length - offset);
                    if (read <= 0)
                    {
                        break;
                    }
                    offset += read;
                }
                if (offset != rawBytes.Length)
                {
                    byte[] shortened = new byte[offset];
                    Array.Copy(rawBytes, shortened, offset);
                    rawBytes = shortened;
                }
            }
            AtomicWriteBytes(destination, rawBytes, retries, delay);
        }

        // V2 Source: src/infra/storage/atomic_json.py:102-113 (read_json_dict)
        public static Dictionary<string, object> ReadJsonDict(string path)
        {
            byte[] rawBytes;
            using (FileStream stream = new FileStream(
                path,
                FileMode.Open,
                FileAccess.Read,
                FileShare.ReadWrite))
            {
                rawBytes = new byte[stream.Length];
                int offset = 0;
                while (offset < rawBytes.Length)
                {
                    int read = stream.Read(
                        rawBytes,
                        offset,
                        rawBytes.Length - offset);
                    if (read <= 0)
                    {
                        break;
                    }
                    offset += read;
                }
                if (offset != rawBytes.Length)
                {
                    byte[] shortened = new byte[offset];
                    Array.Copy(rawBytes, shortened, offset);
                    rawBytes = shortened;
                }
            }

            object loaded = DecodeJsonValue(rawBytes);
            Dictionary<string, object> dictionary =
                loaded as Dictionary<string, object>;
            if (dictionary == null)
            {
                throw new FormatException("JSON file root must be an object.");
            }
            return dictionary;
        }

        // V2 Source: src/infra/storage/atomic_json.py:115-142 (write_json_atomically)
        public static void WriteJsonAtomically(
            string path,
            object payload,
            string backupPath,
            int indent,
            bool sortKeys,
            bool ensureAscii,
            int retries,
            double delay)
        {
            string json = MiniJson.Serialize(
                payload,
                ensureAscii,
                sortKeys,
                indent);
            byte[] rawBytes = new UTF8Encoding(false).GetBytes(json);

            if (!string.IsNullOrEmpty(backupPath) && File.Exists(path))
            {
                try
                {
                    byte[] oldRawBytes;
                    using (FileStream stream = new FileStream(
                        path,
                        FileMode.Open,
                        FileAccess.Read,
                        FileShare.ReadWrite))
                    {
                        oldRawBytes = new byte[stream.Length];
                        int offset = 0;
                        while (offset < oldRawBytes.Length)
                        {
                            int read = stream.Read(
                                oldRawBytes,
                                offset,
                                oldRawBytes.Length - offset);
                            if (read <= 0)
                            {
                                break;
                            }
                            offset += read;
                        }
                    }
                    DecodeJsonValue(oldRawBytes);
                    AtomicWriteBytes(backupPath, oldRawBytes, retries, delay);
                }
                catch (Exception backupError)
                {
                    Trace.TraceWarning(
                        "AtomicJson: existing file is not valid JSON; " +
                        "valid backup preserved. " + backupError.Message);
                }
            }

            AtomicWriteBytes(path, rawBytes, retries, delay);
        }

        // V2 Source: src/infra/storage/atomic_json.py:144-166 (migrate_gui_settings_payload)
        public static Dictionary<string, object> MigrateGuiSettingsPayload(
            object payload)
        {
            Dictionary<string, object> source =
                payload as Dictionary<string, object>;
            Dictionary<string, object> migrated =
                new Dictionary<string, object>(StringComparer.Ordinal);
            if (source == null)
            {
                return migrated;
            }
            foreach (KeyValuePair<string, object> entry in source)
            {
                migrated[entry.Key] = entry.Value;
            }

            object hotkeyValue;
            if (migrated.TryGetValue("clean_impurity_hotkey", out hotkeyValue) &&
                hotkeyValue is string)
            {
                string hotkey = ((string)hotkeyValue).Trim().ToLowerInvariant();
                bool legacy = false;
                string[] legacyHotkeys =
                    Defaults.CLEAN_IMPURITY_LEGACY_HOTKEYS;
                for (int index = 0;
                    index < legacyHotkeys.Length;
                    index++)
                {
                    string candidate =
                        (legacyHotkeys[index] ?? "")
                        .Trim()
                        .ToLowerInvariant();
                    if (hotkey == candidate)
                    {
                        legacy = true;
                        break;
                    }
                }
                if (legacy)
                {
                    migrated["clean_impurity_hotkey"] =
                        Defaults.CLEAN_IMPURITY_DEFAULT_HOTKEY;
                }
            }

            object schemaValue;
            bool needsMigration = true;
            if (migrated.TryGetValue("schema_version", out schemaValue) &&
                schemaValue != null &&
                !(schemaValue is bool))
            {
                long schemaVersion;
                if (TryGetInteger(schemaValue, out schemaVersion))
                {
                    needsMigration =
                        schemaVersion < CURRENT_SETTINGS_SCHEMA_VERSION;
                }
            }
            if (needsMigration)
            {
                migrated["schema_version"] =
                    (long)CURRENT_SETTINGS_SCHEMA_VERSION;
            }
            return migrated;
        }

        // V2 Source: src/infra/storage/atomic_json.py:144-166 (migrate_gui_settings_payload)
        private static bool TryGetInteger(object raw, out long value)
        {
            value = 0;
            if (raw == null || raw is bool)
            {
                return false;
            }
            TypeCode typeCode = Type.GetTypeCode(raw.GetType());
            switch (typeCode)
            {
                case TypeCode.SByte:
                case TypeCode.Byte:
                case TypeCode.Int16:
                case TypeCode.UInt16:
                case TypeCode.Int32:
                case TypeCode.UInt32:
                case TypeCode.Int64:
                    value = Convert.ToInt64(
                        raw,
                        CultureInfo.InvariantCulture);
                    return true;
                case TypeCode.UInt64:
                    ulong unsignedValue = (ulong)raw;
                    if (unsignedValue <= (ulong)long.MaxValue)
                    {
                        value = (long)unsignedValue;
                        return true;
                    }
                    return false;
                default:
                    return false;
            }
        }

        // V2 Source: src/app/settings_service.py:69-135 (load_gui_settings_payload)
        public static Dictionary<string, object> LoadJsonWithBackup(
            string settingsPath,
            string backupPath,
            List<string> warningsOut,
            bool resetWarnings,
            bool migrate)
        {
            string resolvedBackup = ResolveBackupPath(settingsPath, backupPath);
            List<string> warnings = warningsOut ?? new List<string>();
            if (warningsOut != null && resetWarnings)
            {
                warningsOut.Clear();
            }

            string[] candidatePaths = new string[2];
            string[] candidateLabels = new string[2];
            candidatePaths[0] = settingsPath;
            candidateLabels[0] = "参数文件";
            candidatePaths[1] = resolvedBackup;
            candidateLabels[1] = "参数备份";

            Dictionary<string, object> loaded = null;
            for (int index = 0; index < candidatePaths.Length; index++)
            {
                string path = candidatePaths[index];
                string label = candidateLabels[index];
                if (string.IsNullOrEmpty(path) || !File.Exists(path))
                {
                    continue;
                }
                try
                {
                    loaded = ReadJsonDict(path);
                }
                catch (Exception ex)
                {
                    warnings.Add(
                        "  !! " + label + "读取失败，已忽略：" + ex.Message);
                    Trace.TraceWarning(
                        "AtomicJson: " + label + " load failed: " + ex.Message);
                    loaded = null;
                    continue;
                }

                if (!string.IsNullOrEmpty(resolvedBackup) &&
                    string.Equals(path, resolvedBackup, StringComparison.Ordinal))
                {
                    warnings.Add("  !! 主参数文件不可用，已从备份恢复参数。");
                    try
                    {
                        WriteJsonAtomically(
                            settingsPath,
                            loaded,
                            null,
                            1,
                            true,
                            false,
                            6,
                            0.05);
                    }
                    catch (Exception ex)
                    {
                        warnings.Add(
                            "  !! 备份回写失败，本次会话使用备份参数：" +
                            ex.Message);
                        Trace.TraceWarning(
                            "AtomicJson: backup self-heal failed: " +
                            ex.Message);
                    }
                }
                break;
            }

            if (loaded != null && migrate)
            {
                return MigrateGuiSettingsPayload(loaded);
            }
            return loaded;
        }

        // V2 Source: src/app/settings_service.py:69-135 (load_gui_settings_payload)
        public static Dictionary<string, object> LoadJsonWithBackup(
            string settingsPath,
            string backupPath)
        {
            return LoadJsonWithBackup(
                settingsPath,
                backupPath,
                null,
                true,
                true);
        }

        // V2 Source: src/app/settings_service.py:138-177 (save_gui_settings_payload)
        public static bool SaveJsonWithBackup(
            string settingsPath,
            Dictionary<string, object> data,
            string backupPath,
            out Exception error)
        {
            error = null;
            try
            {
                string resolvedBackup =
                    ResolveBackupPath(settingsPath, backupPath);
                WriteJsonAtomically(
                    settingsPath,
                    data,
                    resolvedBackup,
                    1,
                    true,
                    false,
                    6,
                    0.05);
                return true;
            }
            catch (Exception ex)
            {
                error = ex;
                Trace.TraceWarning(
                    "AtomicJson: settings save failed: " + ex.Message);
                return false;
            }
        }
    }
}
