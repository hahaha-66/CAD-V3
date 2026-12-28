using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using PureCS.Infra.Storage;

namespace PureCS.Jdpaint
{
    // V2 Source: src/jdpaint_samecolor/scheme_store.py:21-22 (SchemeStoreError)
    public class SchemeStoreError : Exception
    {
        public SchemeStoreError(string message)
            : base(message)
        {
        }
    }

    // V2 Source: src/jdpaint_samecolor/scheme_store.py:25-36 (SchemeIssue)
    public sealed class SchemeIssue
    {
        private readonly int _index;
        private readonly string _name;
        private readonly string _message;

        public int Index { get { return _index; } }
        public string Name { get { return _name; } }
        public string Message { get { return _message; } }

        public SchemeIssue(int index, string name, string message)
        {
            _index = index;
            _name = name;
            _message = message;
        }

        // V2 Source: src/jdpaint_samecolor/scheme_store.py:33-36 (SchemeIssue.display)
        public string Display()
        {
            string label = string.IsNullOrEmpty(Name) ? "未命名" : Name;
            return "第" + (Index + 1).ToString(CultureInfo.InvariantCulture) +
                "条“" + label + "”：" + Message;
        }
    }

    /// <summary>
    /// Atomic, corruption-isolating scheme storage for the contour wizard.
    /// Mirrored 1:1 from V2 src/jdpaint_samecolor/scheme_store.py.
    /// </summary>
    // V2 Source: src/jdpaint_samecolor/scheme_store.py:43-270 (SchemeStore)
    public sealed class SchemeStore
    {
        // V2 Source: src/jdpaint_samecolor/scheme_store.py:18
        public const int SCHEMA_VERSION = 1;

        private readonly string _filePath;
        public string FilePath { get { return _filePath; } }

        private List<object> _rawEntries;
        private Dictionary<int, bool> _validIndexes;

        // V2 Source: src/jdpaint_samecolor/scheme_store.py:39-40 (default_store_path)
        public static string DefaultStorePath()
        {
            return System.IO.Path.Combine(ToolLibraryReader.SettingsFolder(), "schemes.json");
        }

        public SchemeStore()
            : this(null)
        {
        }

        // V2 Source: src/jdpaint_samecolor/scheme_store.py:44-47 (SchemeStore.__init__)
        public SchemeStore(string path)
        {
            _filePath = string.IsNullOrEmpty(path) ? DefaultStorePath() : path;
            _rawEntries = new List<object>();
            _validIndexes = new Dictionary<int, bool>();
        }

        // V2 Source: src/jdpaint_samecolor/scheme_store.py:49-68 (SchemeStore.load)
        public List<Scheme> Load(out List<SchemeIssue> issues)
        {
            _rawEntries = new List<object>();
            _validIndexes = new Dictionary<int, bool>();
            if (!File.Exists(FilePath))
            {
                issues = new List<SchemeIssue>();
                return new List<Scheme>();
            }
            byte[] rawBytes;
            try
            {
                rawBytes = ReadAllBytesShared(FilePath);
            }
            catch (IOException error)
            {
                throw new SchemeStoreError("无法读取方案文件：" + error.Message);
            }
            catch (UnauthorizedAccessException error)
            {
                throw new SchemeStoreError("无法读取方案文件：" + error.Message);
            }

            try
            {
                object root = MiniJson.Parse(rawBytes);
                return ParseRoot(root, out issues);
            }
            catch (SchemeStoreError error)
            {
                return RecoverFromBackup(error, out issues);
            }
            catch (FormatException error)
            {
                SchemeStoreError wrapped = new SchemeStoreError(
                    "方案文件不是有效JSON，已停止加载：" + error.Message);
                return RecoverFromBackup(wrapped, out issues);
            }
        }

        private static byte[] ReadAllBytesShared(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buffer = new byte[4096];
                int read;
                while ((read = fs.Read(buffer, 0, buffer.Length)) > 0)
                {
                    ms.Write(buffer, 0, read);
                }
                return ms.ToArray();
            }
        }

        // V2 Source: src/jdpaint_samecolor/scheme_store.py:70-80 (SchemeStore._read_root)
        private object ReadRoot(string path)
        {
            byte[] rawBytes;
            try
            {
                rawBytes = ReadAllBytesShared(path);
            }
            catch (IOException error)
            {
                throw new SchemeStoreError("无法读取方案文件：" + error.Message);
            }
            catch (UnauthorizedAccessException error)
            {
                throw new SchemeStoreError("无法读取方案文件：" + error.Message);
            }

            try
            {
                return MiniJson.Parse(rawBytes);
            }
            catch (FormatException error)
            {
                throw new SchemeStoreError("方案文件不是有效JSON，已停止加载：" + error.Message);
            }
        }

        // V2 Source: src/jdpaint_samecolor/scheme_store.py:82-120 (SchemeStore._parse_root)
        private List<Scheme> ParseRoot(object rootObj, out List<SchemeIssue> issues)
        {
            Dictionary<string, object> root = rootObj as Dictionary<string, object>;
            if (root == null)
            {
                throw new SchemeStoreError("方案文件根结构不正确。");
            }
            object versionObj = JdpaintParameters.GetOrNull(root, "version");
            if (!IsSchemaVersionMatch(versionObj))
            {
                throw new SchemeStoreError(
                    "不支持的方案文件版本：" + JdpaintParameters.ConvertToPyText(versionObj) + "。");
            }
            List<object> entries = JdpaintParameters.GetOrNull(root, "schemes") as List<object>;
            if (entries == null)
            {
                throw new SchemeStoreError("方案列表格式不正确。");
            }

            _rawEntries = new List<object>(entries);
            _validIndexes = new Dictionary<int, bool>();
            List<Scheme> schemes = new List<Scheme>();
            issues = new List<SchemeIssue>();
            Dictionary<string, int> seenNames = new Dictionary<string, int>(StringComparer.Ordinal);

            for (int index = 0; index < entries.Count; index++)
            {
                object raw = entries[index];
                string rawName = null;
                Dictionary<string, object> rawDict = raw as Dictionary<string, object>;
                if (rawDict != null)
                {
                    rawName = JdpaintParameters.GetOrNull(rawDict, "name") as string;
                }
                Scheme scheme;
                try
                {
                    scheme = Scheme.FromDict(raw);
                    int prevIndex;
                    if (seenNames.TryGetValue(scheme.Name, out prevIndex))
                    {
                        throw new SchemeStoreError(
                            "方案名称与第" + (prevIndex + 1).ToString(CultureInfo.InvariantCulture) + "条重复。");
                    }
                    seenNames[scheme.Name] = index;
                }
                catch (ParameterError error)
                {
                    issues.Add(new SchemeIssue(index, rawName, error.Message));
                    continue;
                }
                catch (SchemeStoreError error)
                {
                    issues.Add(new SchemeIssue(index, rawName, error.Message));
                    continue;
                }
                catch (FormatException error)
                {
                    issues.Add(new SchemeIssue(index, rawName, error.Message));
                    continue;
                }
                _validIndexes[index] = true;
                schemes.Add(scheme);
            }
            return schemes;
        }

        // V2 Source: src/jdpaint_samecolor/scheme_store.py:122-138 (SchemeStore._recover_from_backup)
        private List<Scheme> RecoverFromBackup(SchemeStoreError originalError, out List<SchemeIssue> issues)
        {
            string backup = FilePath + ".bak";
            if (!File.Exists(backup))
            {
                throw originalError;
            }
            List<Scheme> schemes;
            try
            {
                object root = ReadRoot(backup);
                schemes = ParseRoot(root, out issues);
            }
            catch (Exception backupError)
            {
                Trace.TraceWarning(
                    "SchemeStore: backup recovery failed for '" + backup + "': " + backupError.Message);
                throw originalError;
            }
            LogRecovery(originalError);
            if (schemes.Count > 0)
            {
                try
                {
                    Write(schemes);
                }
                catch (SchemeStoreError writeError)
                {
                    Trace.TraceWarning(
                        "SchemeStore: failed writing recovered schemes: " + writeError.Message);
                }
            }
            return schemes;
        }

        // V2 Source: src/jdpaint_samecolor/scheme_store.py:140-145 (SchemeStore._log_recovery)
        private void LogRecovery(SchemeStoreError originalError)
        {
            Trace.TraceWarning("主方案文件损坏，已从备份恢复：" + originalError.Message);
        }

        // V2 Source: src/jdpaint_samecolor/scheme_store.py:147-166 (SchemeStore.save)
        public List<Scheme> Save(Scheme scheme, IList<Scheme> schemes)
        {
            if (scheme == null)
            {
                throw new SchemeStoreError("要保存的方案对象无效。");
            }
            List<Scheme> healthy = new List<Scheme>();
            bool replaced = false;
            if (schemes != null)
            {
                for (int i = 0; i < schemes.Count; i++)
                {
                    Scheme candidate = schemes[i];
                    if (candidate == null)
                    {
                        throw new SchemeStoreError("待保存方案列表中有无效对象。");
                    }
                    Scheme validated = Scheme.FromDict(candidate.ToDict());
                    if (validated.Name == scheme.Name)
                    {
                        healthy.Add(scheme);
                        replaced = true;
                    }
                    else
                    {
                        healthy.Add(validated);
                    }
                }
            }
            if (!replaced)
            {
                healthy.Add(scheme);
            }
            Write(healthy);
            return healthy;
        }

        // V2 Source: src/jdpaint_samecolor/scheme_store.py:168-176 (SchemeStore.delete)
        public List<Scheme> Delete(string name, IList<Scheme> schemes)
        {
            string target = name ?? "";
            List<Scheme> remaining = new List<Scheme>();
            int sourceCount = schemes == null ? 0 : schemes.Count;
            if (schemes != null)
            {
                for (int i = 0; i < schemes.Count; i++)
                {
                    if (schemes[i].Name != target)
                    {
                        remaining.Add(schemes[i]);
                    }
                }
            }
            if (remaining.Count == sourceCount)
            {
                throw new SchemeStoreError("没有找到方案“" + target + "”。");
            }
            Write(remaining);
            return remaining;
        }

        // V2 Source: src/jdpaint_samecolor/scheme_store.py:178-221 (SchemeStore._write)
        private void Write(IList<Scheme> schemes)
        {
            List<object> allEntries = new List<object>();
            if (schemes != null)
            {
                for (int i = 0; i < schemes.Count; i++)
                {
                    Scheme validated = Scheme.FromDict(schemes[i].ToDict());
                    allEntries.Add(validated.ToDict());
                }
            }
            for (int index = 0; index < _rawEntries.Count; index++)
            {
                if (!_validIndexes.ContainsKey(index))
                {
                    allEntries.Add(_rawEntries[index]);
                }
            }
            Dictionary<string, object> payload = new Dictionary<string, object>(StringComparer.Ordinal);
            payload["version"] = (long)SCHEMA_VERSION;
            payload["schemes"] = allEntries;

            string text = MiniJson.Serialize(payload, false, true, 2) + "\n";
            BackupMainIfValid();
            byte[] rawBytes = new UTF8Encoding(false).GetBytes(text);
            try
            {
                AtomicJson.AtomicWriteBytes(FilePath, rawBytes, 6, 0.05);
            }
            catch (Exception error)
            {
                throw new SchemeStoreError("保存方案文件失败：" + error.Message);
            }
        }

        // V2 Source: src/jdpaint_samecolor/scheme_store.py:223-243 (SchemeStore._backup_main_if_valid)
        private void BackupMainIfValid()
        {
            if (!File.Exists(FilePath))
            {
                return;
            }
            byte[] raw;
            try
            {
                raw = ReadAllBytesShared(FilePath);
                Dictionary<string, object> root = MiniJson.Parse(raw) as Dictionary<string, object>;
                if (root == null)
                {
                    return;
                }
                if (!IsSchemaVersionMatch(JdpaintParameters.GetOrNull(root, "version")))
                {
                    return;
                }
                if (!(JdpaintParameters.GetOrNull(root, "schemes") is List<object>))
                {
                    return;
                }
            }
            catch (Exception exc)
            {
                Trace.TraceWarning("SchemeStore.BackupMainIfValid read failed: " + exc.Message);
                return;
            }
            try
            {
                AtomicJson.AtomicWriteBytes(FilePath + ".bak", raw, 6, 0.05);
            }
            catch (Exception exc)
            {
                Trace.TraceWarning("SchemeStore.BackupMainIfValid write failed: " + exc.Message);
            }
        }

        // V2 Source: src/jdpaint_samecolor/scheme_store.py:273-281 (require_exact_tool)
        public static Tool RequireExactTool(ToolLibrary library, Scheme scheme)
        {
            if (scheme == null)
            {
                throw new SchemeStoreError("方案对象无效。");
            }
            try
            {
                return library.GetTool(scheme.Tool.GroupName, scheme.Tool.ToolName);
            }
            catch (ToolLibraryError error)
            {
                throw new SchemeStoreError(error.Message);
            }
        }

        private static bool IsSchemaVersionMatch(object versionObj)
        {
            if (versionObj == null || versionObj is bool)
            {
                return false;
            }
            double num;
            if (JdpaintParameters.TryGetNumericValue(versionObj, out num))
            {
                return num == (double)SCHEMA_VERSION;
            }
            return false;
        }
    }
}
