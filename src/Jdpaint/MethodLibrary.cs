using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;
using PureCS.Infra.Storage;

namespace PureCS.Jdpaint
{
    public delegate string ExpandVarsProvider(string template);

    // V2 Source: src/jdpaint_samecolor/method_library.py:303-336 (iter_mth_methods record)
    public sealed class MthMethodRecord
    {
        private readonly string _groupName;
        private readonly string _methodName;
        private readonly byte[] _rawBytes;

        public string GroupName { get { return _groupName; } }
        public string MethodName { get { return _methodName; } }
        public byte[] RawBytes { get { return _rawBytes; } }

        public MthMethodRecord(string groupName, string methodName, byte[] rawBytes)
        {
            _groupName = groupName;
            _methodName = methodName;
            _rawBytes = rawBytes;
        }
    }

    // V2 Source: src/jdpaint_samecolor/method_library.py:446-455 (choice dict)
    public sealed class MthTemplateChoice
    {
        private readonly string _label;
        private readonly string _group;
        private readonly string _groupPath;
        private readonly string _method;
        private readonly string _methodPath;

        public string Label { get { return _label; } }
        public string Group { get { return _group; } }
        public string GroupPath { get { return _groupPath; } }
        public string Method { get { return _method; } }
        public string MethodPath { get { return _methodPath; } }

        public MthTemplateChoice(string label, string groupName, string groupPath, string method, string methodPath)
        {
            _label = label;
            _group = groupName;
            _groupPath = groupPath;
            _method = method;
            _methodPath = methodPath;
        }

        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.Ordinal);
            dict["label"] = Label;
            dict["group"] = Group;
            dict["group_path"] = GroupPath;
            dict["method"] = Method;
            dict["method_path"] = MethodPath;
            return dict;
        }
    }

    // V2 Source: src/jdpaint_samecolor/method_library.py:66-92 (group tuple: (sec, rows, cols))
    public sealed class TemplateDetailGroup
    {
        private readonly string _section;
        private readonly KeyValuePair<string, string>[] _rows;
        private readonly int _columns;

        public string Section { get { return _section; } }
        public KeyValuePair<string, string>[] Rows { get { return _rows; } }
        public int Columns { get { return _columns; } }

        public TemplateDetailGroup(string section, IList<KeyValuePair<string, string>> rows, int columns)
        {
            _section = section ?? "";
            if (rows == null || rows.Count == 0)
            {
                _rows = new KeyValuePair<string, string>[0];
            }
            else
            {
                _rows = new KeyValuePair<string, string>[rows.Count];
                rows.CopyTo(_rows, 0);
            }
            _columns = columns > 0 ? columns : 2;
        }
    }

    // V2 Source: src/jdpaint_samecolor/method_library.py:416-464 (choices with hit path)
    public sealed class MthChoicesResult
    {
        private readonly List<MthTemplateChoice> _choices;
        private readonly string _hitPath;

        public List<MthTemplateChoice> Choices { get { return _choices; } }
        public string HitPath { get { return _hitPath; } }

        public MthChoicesResult(List<MthTemplateChoice> choices, string hitPath)
        {
            _choices = choices ?? new List<MthTemplateChoice>();
            _hitPath = hitPath ?? "";
        }
    }

    // V2 Source: src/jdpaint_samecolor/method_library.py:157-173 (calibration lookup result)
    public sealed class CalibratedDetailsResult
    {
        private readonly List<TemplateDetailGroup> _groups;
        private readonly string _calibratedAt;

        public List<TemplateDetailGroup> Groups { get { return _groups; } }
        public string CalibratedAt { get { return _calibratedAt; } }

        public CalibratedDetailsResult(List<TemplateDetailGroup> groups, string calibratedAt)
        {
            _groups = groups;
            _calibratedAt = calibratedAt ?? "";
        }
    }

    // V2 Source: src/jdpaint_samecolor/method_library.py:482-972 (details parse result)
    public sealed class TemplateDetailResult
    {
        private readonly List<TemplateDetailGroup> _groups;
        private readonly string _matchedMthPath;
        private readonly double _matchedMthMtime;
        private readonly string _sourceKind;
        private readonly string _calibratedAt;

        public List<TemplateDetailGroup> Groups { get { return _groups; } }
        public string MatchedMthPath { get { return _matchedMthPath; } }
        public double MatchedMthMtime { get { return _matchedMthMtime; } }
        public string SourceKind { get { return _sourceKind; } }
        public string CalibratedAt { get { return _calibratedAt; } }

        public TemplateDetailResult(
            List<TemplateDetailGroup> groups,
            string matchedMthPath,
            double matchedMthMtime,
            string sourceKind,
            string calibratedAt)
        {
            _groups = groups ?? new List<TemplateDetailGroup>();
            _matchedMthPath = matchedMthPath ?? "";
            _matchedMthMtime = matchedMthMtime;
            _sourceKind = sourceKind ?? "";
            _calibratedAt = calibratedAt ?? "";
        }
    }

    /// <summary>
    /// Discovery, caching, validation and binary parsing for JDPaint 5.21 Method.mth.
    /// Mirrored 1:1 from V2 src/jdpaint_samecolor/method_library.py.
    /// </summary>
    public static partial class MethodLibrary
    {
        // V2 Source: src/jdpaint_samecolor/method_library.py:21-35
        public static readonly byte[] MAGIC = Encoding.ASCII.GetBytes("WizardGraphLib");
        public const int MTH_HEADER_SIZE = 24;
        public const int MTH_ROOT_SIZE = 168;
        public const int MTH_DATA_START = 192;
        public const int MTH_GROUP_SIZE = 168;
        public const int MTH_METHOD_SIZE = 1400;

        public static readonly string[] GENERIC_GROUPS = new string[]
        {
            "路径",
            "默认",
            "路径模板",
            "新建组",
            "默认组"
        };

        public const string CALIBRATION_CACHE_FILE_NAME = "精雕模板校准缓存.json";

        private sealed class MthCacheEntry
        {
            public readonly double Mtime;
            public readonly long Size;
            public readonly byte[] Data;
            public List<MthMethodRecord> ParsedMethods;

            public MthCacheEntry(double mtime, long size, byte[] data, List<MthMethodRecord> parsedMethods)
            {
                Mtime = mtime;
                Size = size;
                Data = data;
                ParsedMethods = parsedMethods;
            }
        }

        private sealed class CalibrationStoreCacheEntry
        {
            public readonly string NormalizedPath;
            public readonly double Mtime;
            public readonly long Size;
            public readonly Dictionary<string, object> Store;

            public CalibrationStoreCacheEntry(
                string normalizedPath,
                double mtime,
                long size,
                Dictionary<string, object> store)
            {
                NormalizedPath = normalizedPath;
                Mtime = mtime;
                Size = size;
                Store = store;
            }
        }

        private sealed class IgnoreDecoderFallback : DecoderFallback
        {
            public override int MaxCharCount
            {
                get { return 0; }
            }

            public override DecoderFallbackBuffer CreateFallbackBuffer()
            {
                return new IgnoreDecoderFallbackBuffer();
            }
        }

        private sealed class IgnoreDecoderFallbackBuffer : DecoderFallbackBuffer
        {
            public override int Remaining
            {
                get { return 0; }
            }

            public override bool Fallback(byte[] bytesUnknown, int index)
            {
                return false;
            }

            public override char GetNextChar()
            {
                return '\0';
            }

            public override bool MovePrevious()
            {
                return false;
            }
        }

        private sealed class MthCandidateSortItem : IComparable<MthCandidateSortItem>
        {
            public readonly double NegMtime;
            public readonly int IsNotVirtualStore;
            public readonly int Index;
            public readonly string Path;

            public MthCandidateSortItem(double negMtime, int isNotVirtualStore, int index, string path)
            {
                NegMtime = negMtime;
                IsNotVirtualStore = isNotVirtualStore;
                Index = index;
                Path = path;
            }

            public int CompareTo(MthCandidateSortItem other)
            {
                int cmp = NegMtime.CompareTo(other.NegMtime);
                if (cmp != 0)
                {
                    return cmp;
                }
                cmp = IsNotVirtualStore.CompareTo(other.IsNotVirtualStore);
                if (cmp != 0)
                {
                    return cmp;
                }
                cmp = Index.CompareTo(other.Index);
                if (cmp != 0)
                {
                    return cmp;
                }
                return string.CompareOrdinal(Path, other.Path);
            }
        }

        private static readonly Dictionary<string, MthCacheEntry> MthCache =
            new Dictionary<string, MthCacheEntry>(StringComparer.Ordinal);
        private static readonly object MthCacheLock = new object();
        private static readonly object CalCacheLock = new object();
        private static CalibrationStoreCacheEntry _calStoreCache;
        internal static int MthParseCallCount;
        internal static int CalStoreDiskReadCount;

        private static readonly Encoding GbkIgnore = Encoding.GetEncoding(
            936,
            EncoderFallback.ExceptionFallback,
            new IgnoreDecoderFallback());

        /// <summary>
        /// Optional override hook for offline unit tests (defaults to null).
        /// </summary>
        public static ExpandVarsProvider ExpandVarsOverride;

        // V2 Source: src/jdpaint_samecolor/method_library.py:38-40 (_calibration_cache_path)
        public static string CalibrationCachePath()
        {
            return Path.Combine(ToolLibraryReader.SettingsFolder(), CALIBRATION_CACHE_FILE_NAME);
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:43-55 (get_mth_stamp)
        public static List<object> GetMthStamp(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return null;
            }
            try
            {
                FileInfo info = new FileInfo(path);
                if (!info.Exists)
                {
                    return null;
                }
                DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                double mtime = (info.LastWriteTimeUtc - epoch).TotalSeconds;
                List<object> stamp = new List<object>(3);
                stamp.Add(Path.GetFullPath(path).ToLowerInvariant());
                stamp.Add(mtime);
                stamp.Add((long)info.Length);
                return stamp;
            }
            catch (IOException ex)
            {
                Trace.TraceWarning("MethodLibrary.GetMthStamp failed for '" + path + "': " + ex.Message);
                return null;
            }
            catch (UnauthorizedAccessException ex)
            {
                Trace.TraceWarning("MethodLibrary.GetMthStamp access denied for '" + path + "': " + ex.Message);
                return null;
            }
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:58-70 (_stamp_matches)
        private static bool StampMatches(object savedStampObj, List<object> currentStamp)
        {
            if (currentStamp == null)
            {
                return true;
            }
            List<object> savedStamp = savedStampObj as List<object>;
            if (savedStamp == null || savedStamp.Count != 3)
            {
                return false;
            }
            double savedMtime;
            double savedSize;
            if (!JdpaintParameters.TryGetNumericValue(savedStamp[1], out savedMtime) ||
                !JdpaintParameters.TryGetNumericValue(savedStamp[2], out savedSize))
            {
                return false;
            }
            string savedPath = savedStamp[0] as string;
            string currentPath = (string)currentStamp[0];
            double currentMtime = (double)currentStamp[1];
            long currentSize = (long)currentStamp[2];
            return string.Equals(savedPath, currentPath, StringComparison.Ordinal) &&
                Math.Abs(savedMtime - currentMtime) < 1e-4 &&
                (long)savedSize == currentSize;
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:73-81 (_serialize_groups)
        private static List<object> SerializeGroups(IList<TemplateDetailGroup> groups)
        {
            List<object> output = new List<object>();
            if (groups == null)
            {
                return output;
            }
            for (int i = 0; i < groups.Count; i++)
            {
                TemplateDetailGroup g = groups[i];
                List<object> serializedRows = new List<object>();
                if (g.Rows != null)
                {
                    for (int r = 0; r < g.Rows.Length; r++)
                    {
                        List<object> pair = new List<object>(2);
                        pair.Add(g.Rows[r].Key ?? "");
                        pair.Add(g.Rows[r].Value ?? "");
                        serializedRows.Add(pair);
                    }
                }
                List<object> entry = new List<object>(3);
                entry.Add(g.Section ?? "");
                entry.Add(serializedRows);
                entry.Add((long)(g.Columns != 0 ? g.Columns : 2));
                output.Add(entry);
            }
            return output;
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:84-97 (_deserialize_groups)
        private static List<TemplateDetailGroup> DeserializeGroups(object rawGroupsObj)
        {
            List<TemplateDetailGroup> output = new List<TemplateDetailGroup>();
            List<object> rawGroups = rawGroupsObj as List<object>;
            if (rawGroups == null)
            {
                return output;
            }
            for (int i = 0; i < rawGroups.Count; i++)
            {
                List<object> item = rawGroups[i] as List<object>;
                if (item == null || item.Count < 2)
                {
                    continue;
                }
                string sec = item[0] == null ? "" : JdpaintParameters.ConvertToPyText(item[0]);
                List<KeyValuePair<string, string>> rows = new List<KeyValuePair<string, string>>();
                List<object> rawRows = item[1] as List<object>;
                if (rawRows != null)
                {
                    for (int r = 0; r < rawRows.Count; r++)
                    {
                        List<object> pair = rawRows[r] as List<object>;
                        if (pair != null && pair.Count >= 2)
                        {
                            string k = pair[0] == null ? "" : JdpaintParameters.ConvertToPyText(pair[0]);
                            string v = pair[1] == null ? "" : JdpaintParameters.ConvertToPyText(pair[1]);
                            rows.Add(new KeyValuePair<string, string>(k, v));
                        }
                    }
                }
                int cols = 2;
                if (item.Count >= 3)
                {
                    double colsNum;
                    if (JdpaintParameters.TryGetNumericValue(item[2], out colsNum))
                    {
                        cols = (int)colsNum;
                    }
                }
                output.Add(new TemplateDetailGroup(sec, rows, cols));
            }
            return output;
        }

        private static Dictionary<string, object> CloneJsonDict(Dictionary<string, object> source)
        {
            Dictionary<string, object> copy = new Dictionary<string, object>(source.Count, StringComparer.Ordinal);
            foreach (KeyValuePair<string, object> kv in source)
            {
                copy[kv.Key] = CloneJsonValue(kv.Value);
            }
            return copy;
        }

        private static object CloneJsonValue(object value)
        {
            Dictionary<string, object> dict = value as Dictionary<string, object>;
            if (dict != null)
            {
                return CloneJsonDict(dict);
            }
            List<object> list = value as List<object>;
            if (list != null)
            {
                List<object> copy = new List<object>(list.Count);
                for (int i = 0; i < list.Count; i++)
                {
                    copy.Add(CloneJsonValue(list[i]));
                }
                return copy;
            }
            return value;
        }

        // Caller must hold CalCacheLock.
        private static Dictionary<string, object> ReadCalibrationStoreInternal()
        {
            string path = CalibrationCachePath();
            FileInfo info = new FileInfo(path);
            if (!info.Exists)
            {
                _calStoreCache = null;
                return new Dictionary<string, object>(StringComparer.Ordinal);
            }
            string normPath = Path.GetFullPath(path).ToLowerInvariant();
            DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            double mtime = (info.LastWriteTimeUtc - epoch).TotalSeconds;
            long size = info.Length;
            CalibrationStoreCacheEntry cached = _calStoreCache;
            if (cached != null &&
                string.Equals(cached.NormalizedPath, normPath, StringComparison.Ordinal) &&
                Math.Abs(cached.Mtime - mtime) < 1e-6 &&
                cached.Size == size)
            {
                return cached.Store;
            }
            try
            {
                CalStoreDiskReadCount++;
                string raw = File.ReadAllText(path, Encoding.UTF8);
                object parsed = MiniJson.Parse(raw);
                Dictionary<string, object> dict = parsed as Dictionary<string, object>;
                if (dict == null)
                {
                    Trace.TraceWarning(
                        "MethodLibrary.ReadCalibrationStore: root is not dict (" +
                        (parsed == null ? "null" : parsed.GetType().Name) + ")");
                    _calStoreCache = null;
                    return new Dictionary<string, object>(StringComparer.Ordinal);
                }
                _calStoreCache = new CalibrationStoreCacheEntry(normPath, mtime, size, dict);
                return dict;
            }
            catch (Exception exc)
            {
                Trace.TraceWarning("MethodLibrary.ReadCalibrationStore failed: " + exc.Message);
                _calStoreCache = null;
                return new Dictionary<string, object>(StringComparer.Ordinal);
            }
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:100-116 (_read_calibration_store)
        public static Dictionary<string, object> ReadCalibrationStore()
        {
            lock (CalCacheLock)
            {
                return CloneJsonDict(ReadCalibrationStoreInternal());
            }
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:119-154 (_write_calibration_store)
        public static void WriteCalibrationStore(Dictionary<string, object> data)
        {
            string path = CalibrationCachePath();
            string folder = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
            }
            if (File.Exists(path))
            {
                try
                {
                    string oldText = File.ReadAllText(path, Encoding.UTF8);
                    object oldData = MiniJson.Parse(oldText);
                    if (!(oldData is Dictionary<string, object>))
                    {
                        throw new FormatException("校准缓存根结构不是 dict");
                    }
                }
                catch (Exception exc)
                {
                    Trace.TraceWarning("MethodLibrary.WriteCalibrationStore corrupt existing cache: " + exc.Message);
                    try
                    {
                        byte[] rawOld = File.ReadAllBytes(path);
                        AtomicJson.AtomicWriteBytes(path + ".corrupt", rawOld, 6, 0.05);
                    }
                    catch (Exception bakExc)
                    {
                        Trace.TraceWarning(
                            "MethodLibrary.WriteCalibrationStore corrupt backup failed: " + bakExc.Message);
                    }
                }
            }
            string json = MiniJson.Serialize(data, false, false, 2) + "\n";
            byte[] rawBytes = new UTF8Encoding(false).GetBytes(json);
            AtomicJson.AtomicWriteBytes(path, rawBytes, 6, 0.05);
            lock (CalCacheLock)
            {
                _calStoreCache = null;
            }
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:157-173 (load_calibrated_template_details)
        public static CalibratedDetailsResult LoadCalibratedTemplateDetails(string templateName, string mthPath)
        {
            string key = (templateName ?? "").Trim();
            if (key.Length == 0)
            {
                return new CalibratedDetailsResult(null, "");
            }
            List<object> currentStamp = string.IsNullOrEmpty(mthPath) ? null : GetMthStamp(mthPath);
            object entryObj = null;
            Dictionary<string, object> entry;
            lock (CalCacheLock)
            {
                Dictionary<string, object> store = ReadCalibrationStoreInternal();
                store.TryGetValue(key, out entryObj);
                entry = entryObj as Dictionary<string, object>;
                if (entry == null)
                {
                    return new CalibratedDetailsResult(null, "");
                }
                if (!StampMatches(JdpaintParameters.GetOrNull(entry, "mth_stamp"), currentStamp))
                {
                    return new CalibratedDetailsResult(null, "");
                }
                List<TemplateDetailGroup> groups = DeserializeGroups(JdpaintParameters.GetOrNull(entry, "groups"));
                if (groups.Count == 0)
                {
                    return new CalibratedDetailsResult(null, "");
                }
                object calAtObj = JdpaintParameters.GetOrNull(entry, "calibrated_at");
                string calAt = calAtObj == null ? "" : JdpaintParameters.ConvertToPyText(calAtObj);
                return new CalibratedDetailsResult(groups, calAt);
            }
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:176-191 (save_calibrated_template_details)
        public static bool SaveCalibratedTemplateDetails(
            string templateName,
            IList<TemplateDetailGroup> groups,
            string mthPath)
        {
            string key = (templateName ?? "").Trim();
            if (key.Length == 0 || groups == null || groups.Count == 0)
            {
                return false;
            }
            List<object> stamp = string.IsNullOrEmpty(mthPath) ? null : GetMthStamp(mthPath);
            lock (CalCacheLock)
            {
                Dictionary<string, object> store = ReadCalibrationStore();
                Dictionary<string, object> entry = new Dictionary<string, object>(StringComparer.Ordinal);
                entry["mth_stamp"] = stamp;
                entry["calibrated_at"] = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
                entry["groups"] = SerializeGroups(groups);
                store[key] = entry;
                WriteCalibrationStore(store);
            }
            return true;
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:194-196 (decode_gbk_z)
        public static string DecodeGbkZ(byte[] rawBytes)
        {
            if (rawBytes == null || rawBytes.Length == 0)
            {
                return "";
            }
            return DecodeGbkZ(rawBytes, 0, rawBytes.Length);
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:194-196 (decode_gbk_z slice)
        public static string DecodeGbkZ(byte[] rawBytes, int offset, int count)
        {
            if (rawBytes == null || count <= 0 || offset < 0 || offset >= rawBytes.Length)
            {
                return "";
            }
            int limit = Math.Min(count, rawBytes.Length - offset);
            int end = limit;
            for (int i = 0; i < limit; i++)
            {
                if (rawBytes[offset + i] == 0)
                {
                    end = i;
                    break;
                }
            }
            if (end <= 0)
            {
                return "";
            }
            return GbkIgnore.GetString(rawBytes, offset, end).Trim();
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:202-206 (is_valid_mth_header)
        public static bool IsValidMthHeader(byte[] content)
        {
            if (content == null || content.Length < MTH_DATA_START)
            {
                return false;
            }
            return StartsWithBytes(content, MAGIC, MAGIC.Length);
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:209-217 (validate_mth_file)
        public static bool ValidateMthFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return false;
            }
            try
            {
                byte[] head = new byte[MTH_DATA_START];
                int readTotal = 0;
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    while (readTotal < MTH_DATA_START)
                    {
                        int n = fs.Read(head, readTotal, MTH_DATA_START - readTotal);
                        if (n <= 0)
                        {
                            break;
                        }
                        readTotal += n;
                    }
                }
                if (readTotal < MTH_DATA_START)
                {
                    return false;
                }
                return IsValidMthHeader(head);
            }
            catch (IOException ex)
            {
                Trace.TraceWarning("MethodLibrary.ValidateMthFile IO failed for '" + path + "': " + ex.Message);
                return false;
            }
            catch (UnauthorizedAccessException ex)
            {
                Trace.TraceWarning("MethodLibrary.ValidateMthFile access denied for '" + path + "': " + ex.Message);
                return false;
            }
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:220-247 (_is_mth_truncated)
        public static bool IsMthTruncated(byte[] content)
        {
            int total = content == null ? 0 : content.Length;
            if (total == 0)
            {
                return true;
            }
            if (total < MTH_DATA_START)
            {
                return StartsWithBytes(content, MAGIC, Math.Min(total, MAGIC.Length));
            }
            if (!StartsWithBytes(content, MAGIC, MAGIC.Length))
            {
                return false;
            }
            int nGroups = BitConverter.ToInt32(content, 188);
            if (nGroups < 0 || nGroups > 256)
            {
                return true;
            }
            long off = MTH_DATA_START;
            for (int g = 0; g < nGroups; g++)
            {
                if (off + MTH_GROUP_SIZE > total)
                {
                    return true;
                }
                int nMethods = BitConverter.ToInt32(content, (int)off + 160);
                off += MTH_GROUP_SIZE;
                if (nMethods < 0 || nMethods > 512)
                {
                    return true;
                }
                off += (long)nMethods * MTH_METHOD_SIZE;
                if (off > total)
                {
                    return true;
                }
            }
            return false;
        }

        private static byte[] ReadAllBytesShared(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (MemoryStream ms = new MemoryStream())
            {
                byte[] buffer = new byte[8192];
                int read;
                while ((read = fs.Read(buffer, 0, buffer.Length)) > 0)
                {
                    ms.Write(buffer, 0, read);
                }
                return ms.ToArray();
            }
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:250-291 (read_mth_cached)
        public static byte[] ReadMthCached(string path)
        {
            string key = Path.GetFullPath(path).ToLowerInvariant();
            byte[] lastGood = null;
            DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            lock (MthCacheLock)
            {
                FileInfo infoCheck = new FileInfo(path);
                if (!infoCheck.Exists)
                {
                    throw new FileNotFoundException("Method.mth not found: " + path, path);
                }
                double mtimeCheck = (infoCheck.LastWriteTimeUtc - epoch).TotalSeconds;
                long sizeCheck = infoCheck.Length;
                MthCacheEntry cached;
                if (MthCache.TryGetValue(key, out cached))
                {
                    if (cached.Mtime == mtimeCheck && cached.Size == sizeCheck)
                    {
                        return cached.Data;
                    }
                    lastGood = cached.Data;
                }
            }

            byte[] data = new byte[0];
            bool hasFinalStamp = false;
            double finalMtime = 0.0;
            long finalSize = 0;

            for (int attempt = 0; attempt < 3; attempt++)
            {
                FileInfo before = new FileInfo(path);
                double beforeMtime = (before.LastWriteTimeUtc - epoch).TotalSeconds;
                long beforeSize = before.Length;
                data = ReadAllBytesShared(path);
                FileInfo after = new FileInfo(path);
                double afterMtime = (after.LastWriteTimeUtc - epoch).TotalSeconds;
                long afterSize = after.Length;

                finalMtime = afterMtime;
                finalSize = afterSize;
                hasFinalStamp = true;

                if (beforeMtime == afterMtime && beforeSize == afterSize && !IsMthTruncated(data))
                {
                    break;
                }
                if (attempt < 2)
                {
                    Thread.Sleep(50);
                }
            }

            if (hasFinalStamp && IsValidMthHeader(data) && !IsMthTruncated(data))
            {
                lock (MthCacheLock)
                {
                    MthCache[key] = new MthCacheEntry(finalMtime, finalSize, data, null);
                }
                return data;
            }

            if (lastGood != null)
            {
                return lastGood;
            }
            throw new IOException("读取 Method.mth 多次仍截断或损坏：" + path);
        }

        public static List<MthMethodRecord> ReadMthMethodsCached(string path)
        {
            string key = Path.GetFullPath(path).ToLowerInvariant();
            DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            lock (MthCacheLock)
            {
                FileInfo infoCheck = new FileInfo(path);
                if (!infoCheck.Exists)
                {
                    throw new FileNotFoundException("Method.mth not found: " + path, path);
                }
                double mtimeCheck = (infoCheck.LastWriteTimeUtc - epoch).TotalSeconds;
                long sizeCheck = infoCheck.Length;
                MthCacheEntry cached;
                if (MthCache.TryGetValue(key, out cached) &&
                    cached.Mtime == mtimeCheck &&
                    cached.Size == sizeCheck &&
                    cached.ParsedMethods != null)
                {
                    return new List<MthMethodRecord>(cached.ParsedMethods);
                }
            }

            byte[] data = ReadMthCached(path);
            MthParseCallCount++;
            List<MthMethodRecord> parsed = IterMthMethods(data);
            lock (MthCacheLock)
            {
                MthCacheEntry cached;
                if (MthCache.TryGetValue(key, out cached) &&
                    ReferenceEquals(cached.Data, data) &&
                    cached.ParsedMethods == null)
                {
                    cached.ParsedMethods = parsed;
                }
            }
            return new List<MthMethodRecord>(parsed);
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:297-339 (iter_mth_methods)
        public static List<MthMethodRecord> IterMthMethods(byte[] content)
        {
            List<MthMethodRecord> results = new List<MthMethodRecord>();
            int total = content == null ? 0 : content.Length;
            if (total < MTH_DATA_START || !StartsWithBytes(content, MAGIC, MAGIC.Length))
            {
                return results;
            }
            int nGroups = BitConverter.ToInt32(content, 188);
            if (nGroups <= 0 || nGroups > 256)
            {
                return results;
            }

            int off = MTH_DATA_START;
            for (int g = 0; g < nGroups; g++)
            {
                if (off + MTH_GROUP_SIZE > total)
                {
                    return new List<MthMethodRecord>();
                }
                string gname = DecodeGbkZ(content, off, 60);
                int nMethods = BitConverter.ToInt32(content, off + 160);
                off += MTH_GROUP_SIZE;
                if (nMethods < 0 || nMethods > 512)
                {
                    return new List<MthMethodRecord>();
                }
                for (int m = 0; m < nMethods; m++)
                {
                    if ((long)off + MTH_METHOD_SIZE > total)
                    {
                        return new List<MthMethodRecord>();
                    }
                    byte[] mrec = new byte[MTH_METHOD_SIZE];
                    Array.Copy(content, off, mrec, 0, MTH_METHOD_SIZE);
                    off += MTH_METHOD_SIZE;
                    string mname = DecodeGbkZ(mrec, 0, 60);
                    results.Add(new MthMethodRecord(gname, mname, mrec));
                }
            }
            return results;
        }

        // V2 Source: src/jdpaint_samecolor/method_library.py:345-427 (get_mth_candidates)
        public static List<string> GetMthCandidates(ToolLibrary library)
        {
            return GetMthCandidates(library, false, false);
        }

        public static List<string> GetMthCandidates(ToolLibrary library, bool allowShallowDiskScan)
        {
            return GetMthCandidates(library, allowShallowDiskScan, false);
        }

        public static List<string> GetMthCandidates(ToolLibrary library, bool allowShallowDiskScan, bool ignoreSavedMth)
        {
            List<string> explicitList = new List<string>();
            if (!ignoreSavedMth)
            {
                try
                {
                    string saved = ToolLibraryReader.LoadSavedMthPath();
                    if (!string.IsNullOrEmpty(saved) && File.Exists(saved))
                    {
                        explicitList.Add(saved);
                    }
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("MethodLibrary.GetMthCandidates failed reading saved path: " + ex.Message);
                }
            }

            bool skipSystemDiscovery = ExpandVarsOverride != null &&
                !JdpaintPathDiscovery.HasAnyTestProvider() &&
                string.IsNullOrEmpty(JdpaintPathDiscovery.ActiveRunningExePath);
            List<string> runningRaw = new List<string>();
            List<string> autoRaw = new List<string>();
            if (!skipSystemDiscovery)
            {
                runningRaw.AddRange(JdpaintPathDiscovery.DiscoverRunningResourcePaths(JdpaintPathDiscovery.METHOD_FILE_NAME));
            }
            string[] vsTemplates = new string[]
            {
                @"%LOCALAPPDATA%\VirtualStore\Program Files (x86)\JDPaint\JDPaint 5.21 Ultimate\tool\Method.mth",
                @"%LOCALAPPDATA%\VirtualStore\Program Files\JDPaint\JDPaint 5.21 Ultimate\tool\Method.mth"
            };
            for (int i = 0; i < vsTemplates.Length; i++)
            {
                try
                {
                    string vsPath = ExpandVarsOverride != null
                        ? ExpandVarsOverride(vsTemplates[i])
                        : Environment.ExpandEnvironmentVariables(vsTemplates[i]);
                    if (!string.IsNullOrEmpty(vsPath) && vsPath.IndexOf('%') < 0)
                    {
                        autoRaw.Add(vsPath);
                    }
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("MethodLibrary.GetMthCandidates expandvars failed: " + ex.Message);
                }
            }

            string localAppData = "";
            try
            {
                localAppData = ToolLibraryReader.LocalAppDataFolder();
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("MethodLibrary.GetMthCandidates LocalAppData failed: " + ex.Message);
            }
            if (!string.IsNullOrEmpty(localAppData))
            {
                string[] pfNames = new string[] { "Program Files (x86)", "Program Files" };
                for (int i = 0; i < pfNames.Length; i++)
                {
                    autoRaw.Add(Path.Combine(
                        Path.Combine(Path.Combine(localAppData, "VirtualStore"), pfNames[i]),
                        @"JDPaint\JDPaint 5.21 Ultimate\tool\Method.mth"));
                }
            }

            if (library != null && !string.IsNullOrEmpty(library.Path))
            {
                string libDir = Path.GetDirectoryName(library.Path);
                if (!string.IsNullOrEmpty(libDir))
                {
                    autoRaw.Add(Path.Combine(libDir, "Method.mth"));
                }
            }

            List<string> pfRoots = new List<string>();
            string[] envKeys = new string[] { "ProgramFiles(x86)", "ProgramFiles", "ProgramW6432" };
            for (int i = 0; i < envKeys.Length; i++)
            {
                string val = (Environment.GetEnvironmentVariable(envKeys[i]) ?? "").Trim();
                if (val.Length > 0)
                {
                    pfRoots.Add(val);
                }
            }
            string sysDrive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").Trim();
            pfRoots.Add(Path.Combine(sysDrive + Path.DirectorySeparatorChar, "Program Files"));
            pfRoots.Add(Path.Combine(sysDrive + Path.DirectorySeparatorChar, "Program Files (x86)"));
            pfRoots.Add(@"C:\Program Files");
            pfRoots.Add(@"C:\Program Files (x86)");

            for (int i = 0; i < pfRoots.Count; i++)
            {
                autoRaw.Add(Path.Combine(pfRoots[i], @"JDPaint\JDPaint 5.21 Ultimate\tool\Method.mth"));
            }
            if (!skipSystemDiscovery)
            {
                autoRaw.AddRange(JdpaintPathDiscovery.DiscoverAutoResourcePaths(
                    JdpaintPathDiscovery.METHOD_FILE_NAME,
                    allowShallowDiskScan));
            }

            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);
            List<string> res = DedupPaths(explicitList, seen);
            res.AddRange(DedupPaths(runningRaw, seen));
            List<string> autoDedup = DedupPaths(autoRaw, seen);

            List<MthCandidateSortItem> existing = new List<MthCandidateSortItem>();
            List<string> missing = new List<string>();
            for (int idx = 0; idx < autoDedup.Count; idx++)
            {
                string p = autoDedup[idx];
                if (File.Exists(p))
                {
                    double mtime = ToolLibraryReader.GetFileMtimeUnix(p);
                    int isNotVs = p.ToLowerInvariant().IndexOf("virtualstore", StringComparison.Ordinal) >= 0 ? 0 : 1;
                    existing.Add(new MthCandidateSortItem(-mtime, isNotVs, idx, p));
                }
                else
                {
                    missing.Add(p);
                }
            }
            existing.Sort();
            for (int i = 0; i < existing.Count; i++)
            {
                res.Add(existing[i].Path);
            }
            res.AddRange(missing);
            return res;
        }

        private static List<string> DedupPaths(IList<string> paths, Dictionary<string, bool> seen)
        {
            List<string> outList = new List<string>();
            for (int i = 0; i < paths.Count; i++)
            {
                string p = paths[i];
                if (string.IsNullOrEmpty(p))
                {
                    continue;
                }
                string norm;
                try
                {
                    norm = Path.GetFullPath(p).ToLowerInvariant();
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("MethodLibrary.DedupPaths invalid path '" + p + "': " + ex.Message);
                    norm = p.ToLowerInvariant();
                }
                if (!seen.ContainsKey(norm))
                {
                    seen[norm] = true;
                    outList.Add(p);
                }
            }
            return outList;
        }

        private static bool StartsWithBytes(byte[] data, byte[] prefix, int count)
        {
            if (data == null || prefix == null || data.Length < count || prefix.Length < count)
            {
                return false;
            }
            for (int i = 0; i < count; i++)
            {
                if (data[i] != prefix[i])
                {
                    return false;
                }
            }
            return true;
        }

        /// <summary>
        /// Clears the in-memory Method.mth byte cache (helper for deterministic tests).
        /// </summary>
        public static void ClearMthCache()
        {
            lock (MthCacheLock)
            {
                MthCache.Clear();
            }
        }

        public static void ClearCalibrationCache()
        {
            lock (CalCacheLock)
            {
                _calStoreCache = null;
            }
        }
    }
}
