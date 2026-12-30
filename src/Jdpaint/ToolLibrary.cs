using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using PureCS.Contracts;
using PureCS.Infra.Storage;

namespace PureCS.Jdpaint
{
    // V2 Source: src/jdpaint_samecolor/tool_library.py:42-43 (ToolLibraryError)
    public class ToolLibraryError : Exception
    {
        public ToolLibraryError(string message)
            : base(message)
        {
        }
    }

    // V2 Source: src/jdpaint_samecolor/tool_library.py:32-40 (TOOL_DOUBLE_FIELDS)
    public struct ToolDoubleField
    {
        public readonly string Name;
        public readonly int Offset;

        public ToolDoubleField(string name, int offset)
        {
            Name = name;
            Offset = offset;
        }
    }

    // V2 Source: src/jdpaint_samecolor/tool_library.py:46-83 (Tool)
    public sealed class Tool
    {
        private readonly string _group;
        private readonly string _name;
        private readonly double _shankDiameter;
        private readonly double _cuttingDiameter;
        private readonly double _tipDiameter;
        private readonly double _taperAngle;
        private readonly double _cornerRadius;
        private readonly double _defaultSpindleSpeed;
        private readonly double _defaultFeedSpeed;

        public string Group { get { return _group; } }
        public string Name { get { return _name; } }
        public double ShankDiameter { get { return _shankDiameter; } }
        public double CuttingDiameter { get { return _cuttingDiameter; } }
        public double TipDiameter { get { return _tipDiameter; } }
        public double TaperAngle { get { return _taperAngle; } }
        public double CornerRadius { get { return _cornerRadius; } }
        public double DefaultSpindleSpeed { get { return _defaultSpindleSpeed; } }
        public double DefaultFeedSpeed { get { return _defaultFeedSpeed; } }

        public string ToolType
        {
            get { return _group; }
        }

        public Tool(string group, string name, Dictionary<string, double> values)
        {
            _group = group;
            _name = name;
            _shankDiameter = values["shank_diameter"];
            _cuttingDiameter = values["cutting_diameter"];
            _tipDiameter = values["tip_diameter"];
            _taperAngle = values["taper_angle"];
            _cornerRadius = values["corner_radius"];
            _defaultSpindleSpeed = values["default_spindle_speed"];
            _defaultFeedSpeed = values["default_feed_speed"];
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:72-83 (Tool.display_values)
        public KeyValuePair<string, string>[] DisplayValues()
        {
            return new KeyValuePair<string, string>[]
            {
                new KeyValuePair<string, string>("刀具类型", Group),
                new KeyValuePair<string, string>("名义直径", ToolLibraryReader.FormatNumber(ShankDiameter)),
                new KeyValuePair<string, string>("切削直径", ToolLibraryReader.FormatNumber(CuttingDiameter)),
                new KeyValuePair<string, string>("刀尖直径", ToolLibraryReader.FormatNumber(TipDiameter)),
                new KeyValuePair<string, string>("锥度角", ToolLibraryReader.FormatNumber(TaperAngle)),
                new KeyValuePair<string, string>("圆角半径", ToolLibraryReader.FormatNumber(CornerRadius)),
                new KeyValuePair<string, string>("默认主轴转速", ToolLibraryReader.FormatNumber(DefaultSpindleSpeed)),
                new KeyValuePair<string, string>("默认进给速度", ToolLibraryReader.FormatNumber(DefaultFeedSpeed))
            };
        }
    }

    // V2 Source: src/jdpaint_samecolor/tool_library.py:86-93 (ToolGroup)
    public sealed class ToolGroup
    {
        private readonly string _name;
        private readonly string _description;
        private readonly int _offset;
        private readonly Tool[] _tools;

        public string Name { get { return _name; } }
        public string Description { get { return _description; } }
        public int Offset { get { return _offset; } }
        public Tool[] Tools { get { return _tools; } }

        public ToolGroup(string name, string description, int offset, IList<Tool> tools)
        {
            _name = name;
            _description = description;
            _offset = offset;
            if (tools == null || tools.Count == 0)
            {
                _tools = new Tool[0];
            }
            else
            {
                _tools = new Tool[tools.Count];
                tools.CopyTo(_tools, 0);
            }
        }
    }

    // V2 Source: src/jdpaint_samecolor/tool_library.py:96-131 (ToolLibrary)
    public sealed class ToolLibrary
    {
        private readonly Dictionary<string, ToolGroup> _byGroup;
        private readonly string _path;
        private readonly ToolGroup[] _groups;

        public string Path { get { return _path; } }
        public ToolGroup[] Groups { get { return _groups; } }

        public ToolLibrary(string path, IList<ToolGroup> groups)
        {
            _path = path;
            if (groups == null || groups.Count == 0)
            {
                _groups = new ToolGroup[0];
            }
            else
            {
                _groups = new ToolGroup[groups.Count];
                groups.CopyTo(_groups, 0);
            }
            _byGroup = new Dictionary<string, ToolGroup>(StringComparer.Ordinal);
            for (int i = 0; i < _groups.Length; i++)
            {
                _byGroup[_groups[i].Name] = _groups[i];
            }
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:103-105 (ToolLibrary.tool_count)
        public int ToolCount
        {
            get
            {
                int total = 0;
                for (int i = 0; i < Groups.Length; i++)
                {
                    total += Groups[i].Tools.Length;
                }
                return total;
            }
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:107-108 (ToolLibrary.group_names)
        public List<string> GroupNames()
        {
            List<string> names = new List<string>(Groups.Length);
            for (int i = 0; i < Groups.Length; i++)
            {
                names.Add(Groups[i].Name);
            }
            return names;
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:110-114 (ToolLibrary.tools_for_group)
        public List<Tool> ToolsForGroup(string groupName)
        {
            ToolGroup group;
            if (groupName == null || !_byGroup.TryGetValue(groupName, out group))
            {
                return new List<Tool>();
            }
            return new List<Tool>(group.Tools);
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:116-131 (ToolLibrary.get_tool)
        public Tool GetTool(string groupName, string toolName)
        {
            ToolGroup group;
            if (groupName == null || !_byGroup.TryGetValue(groupName, out group))
            {
                throw new ToolLibraryError("刀具库中没有刀具组“" + (groupName ?? "") + "”。");
            }
            List<Tool> matches = new List<Tool>();
            for (int i = 0; i < group.Tools.Length; i++)
            {
                if (group.Tools[i].Name == toolName)
                {
                    matches.Add(group.Tools[i]);
                }
            }
            if (matches.Count == 0)
            {
                throw new ToolLibraryError(
                    "刀具组“" + groupName + "”中没有刀具“" + (toolName ?? "") + "”。");
            }
            if (matches.Count != 1)
            {
                throw new ToolLibraryError(
                    "刀具组“" + groupName + "”中的刀具“" + (toolName ?? "") + "”不唯一。");
            }
            return matches[0];
        }
    }

    public delegate void JdpaintLogCallback(string message);
    public delegate string SettingsFolderProvider();

    /// <summary>
    /// Strict reader for JDPaint 5.21 WizardToolLib.tst and config path persistence.
    /// Mirrored 1:1 from V2 src/jdpaint_samecolor/tool_library.py.
    /// </summary>
    public static class ToolLibraryReader
    {
        // V2 Source: src/jdpaint_samecolor/tool_library.py:16-30
        public static readonly byte[] MAGIC = Encoding.ASCII.GetBytes("WizardToolLib");
        public const int GROUP_COUNT_OFFSET = 0xBC;
        public const int FIRST_GROUP_OFFSET = 0xC0;
        public const int GROUP_NAME_LIMIT = 0x3C;
        public const int GROUP_DESCRIPTION_OFFSET = 0x3C;
        public const int GROUP_DESCRIPTION_LIMIT = 0x64;
        public const int GROUP_TOOL_COUNT_OFFSET = 0xA0;
        public const int FIRST_TOOL_OFFSET = 0x110;
        public const int TOOL_RECORD_SIZE = 0x198;
        public const int TOOL_NAME_LIMIT = 0x48;
        public const int TOOL_DATA_SIZE = 0x80;
        public const int MAX_GROUPS = 512;
        public const int MAX_TOOLS_PER_GROUP = 4096;

        public const int SETTINGS_VERSION = 1;
        public const string SETTINGS_FILE_NAME = "tool_library_path.json";
        public const string METHOD_SETTINGS_FILE_NAME = "method_mth_path.json";

        // V2 Source: src/jdpaint_samecolor/tool_library.py:32-40
        public static readonly ToolDoubleField[] TOOL_DOUBLE_FIELDS = new ToolDoubleField[]
        {
            new ToolDoubleField("shank_diameter", 0x48),
            new ToolDoubleField("cutting_diameter", 0x50),
            new ToolDoubleField("tip_diameter", 0x58),
            new ToolDoubleField("taper_angle", 0x60),
            new ToolDoubleField("corner_radius", 0x68),
            new ToolDoubleField("default_spindle_speed", 0x70),
            new ToolDoubleField("default_feed_speed", 0x78)
        };

        private static readonly Regex InvalidFolderCharsRegex = new Regex(
            @"[<>:""/\\|?*\x00-\x1f]");

        private static readonly Encoding StrictGbk = Encoding.GetEncoding(
            936,
            EncoderFallback.ExceptionFallback,
            DecoderFallback.ExceptionFallback);

        /// <summary>
        /// Optional override hook for offline unit tests (defaults to null).
        /// </summary>
        public static SettingsFolderProvider SettingsFolderOverride;

        /// <summary>
        /// Optional override hook for offline unit tests (defaults to null).
        /// </summary>
        public static SettingsFolderProvider SavedMthPathOverride;

        /// <summary>
        /// Optional override hook for offline unit tests (defaults to null).
        /// </summary>
        public static SettingsFolderProvider SavedToolLibraryPathOverride;

        private sealed class CandidateSortItem : IComparable<CandidateSortItem>
        {
            public readonly double NegMtime;
            public readonly int IsNotVirtualStore;
            public readonly int Index;
            public readonly string Path;

            public CandidateSortItem(double negMtime, int isNotVirtualStore, int index, string path)
            {
                NegMtime = negMtime;
                IsNotVirtualStore = isNotVirtualStore;
                Index = index;
                Path = path;
            }

            public int CompareTo(CandidateSortItem other)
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

        // V2 Source: src/jdpaint_samecolor/tool_library.py:134-156 (find_tool_in_library)
        public static Tool FindToolInLibrary(
            ToolLibrary library,
            string toolGroup,
            string toolClean,
            JdpaintLogCallback logger,
            out string resolvedGroup)
        {
            resolvedGroup = toolGroup;
            if (library == null || string.IsNullOrEmpty(toolClean))
            {
                return null;
            }
            try
            {
                return library.GetTool(toolGroup, toolClean);
            }
            catch (Exception lookupError)
            {
                Trace.TraceInformation(
                    "ToolLibraryReader.FindToolInLibrary direct lookup missed (" +
                    (toolGroup ?? "") + "/" + toolClean + "): " + lookupError.Message);
                try
                {
                    for (int g = 0; g < library.Groups.Length; g++)
                    {
                        ToolGroup grp = library.Groups[g];
                        for (int t = 0; t < grp.Tools.Length; t++)
                        {
                            if (grp.Tools[t].Name == toolClean)
                            {
                                resolvedGroup = grp.Name;
                                return grp.Tools[t];
                            }
                        }
                    }
                }
                catch (Exception err)
                {
                    if (logger != null)
                    {
                        try
                        {
                            logger("回退查找刀具库失败（" + toolClean + "）：" + err.Message);
                        }
                        catch (Exception logErr)
                        {
                            Trace.TraceWarning(
                                "ToolLibraryReader.FindToolInLibrary logger failed: " + logErr.Message);
                        }
                    }
                }
            }
            return null;
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:159-162 (_format_number)
        public static string FormatNumber(double value)
        {
            double rounded = Math.Round(value);
            if (Math.Abs(value - rounded) < 1e-9)
            {
                return ((long)rounded).ToString(CultureInfo.InvariantCulture);
            }
            string formatted = value.ToString("0.000000", CultureInfo.InvariantCulture);
            formatted = formatted.TrimEnd('0').TrimEnd('.');
            if (value < 0.0 && formatted == "0")
            {
                return "-0";
            }
            return formatted;
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:165-168 (_require_range)
        private static void RequireRange(byte[] data, int offset, int size, string label)
        {
            if (offset < 0 || size < 0 || offset > data.Length || size > data.Length - offset)
            {
                throw new ToolLibraryError("刀具库在" + label + "处超出文件边界。");
            }
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:171-173 (_read_u32)
        private static uint ReadU32(byte[] data, int offset, string label)
        {
            RequireRange(data, offset, 4, label);
            return BitConverter.ToUInt32(data, offset);
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:176-178 (_read_double)
        private static double ReadDouble(byte[] data, int offset, string label)
        {
            RequireRange(data, offset, 8, label);
            return BitConverter.ToDouble(data, offset);
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:181-196 (_read_gbk_string)
        private static string ReadGbkString(byte[] data, int offset, int limit, string label, bool allowEmpty)
        {
            RequireRange(data, offset, limit, label);
            int end = -1;
            for (int i = 0; i < limit; i++)
            {
                if (data[offset + i] == 0)
                {
                    end = i;
                    break;
                }
            }
            if (end < 0)
            {
                throw new ToolLibraryError(label + "缺少NUL终止符。");
            }
            if (end == 0)
            {
                if (allowEmpty)
                {
                    return "";
                }
                throw new ToolLibraryError(label + "为空。");
            }
            try
            {
                return StrictGbk.GetString(data, offset, end);
            }
            catch (DecoderFallbackException)
            {
                throw new ToolLibraryError(label + "不是有效的GBK文本。");
            }
        }

        private static bool StartsWithBytes(byte[] data, byte[] prefix)
        {
            if (data == null || prefix == null || data.Length < prefix.Length)
            {
                return false;
            }
            for (int i = 0; i < prefix.Length; i++)
            {
                if (data[i] != prefix[i])
                {
                    return false;
                }
            }
            return true;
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

        // V2 Source: src/jdpaint_samecolor/tool_library.py:199-297 (parse_tool_library)
        public static ToolLibrary ParseToolLibrary(string path)
        {
            byte[] data;
            try
            {
                data = ReadAllBytesShared(path);
            }
            catch (IOException error)
            {
                throw new ToolLibraryError("无法读取刀具库：" + error.Message);
            }
            catch (UnauthorizedAccessException error)
            {
                throw new ToolLibraryError("无法读取刀具库：" + error.Message);
            }
            catch (ArgumentException error)
            {
                throw new ToolLibraryError("无法读取刀具库：" + error.Message);
            }

            if (data.Length < FIRST_GROUP_OFFSET)
            {
                throw new ToolLibraryError("刀具库文件过短。");
            }
            if (!StartsWithBytes(data, MAGIC))
            {
                throw new ToolLibraryError("刀具库文件标识不正确。");
            }

            uint groupCountU = ReadU32(data, GROUP_COUNT_OFFSET, "刀具组数量");
            if (groupCountU == 0 || groupCountU > (uint)MAX_GROUPS)
            {
                throw new ToolLibraryError("刀具组数量无效：" + groupCountU.ToString(CultureInfo.InvariantCulture) + "。");
            }
            int groupCount = (int)groupCountU;

            List<ToolGroup> groups = new List<ToolGroup>();
            int groupOffset = FIRST_GROUP_OFFSET;
            Dictionary<string, bool> groupNames = new Dictionary<string, bool>(StringComparer.Ordinal);
            bool anyTools = false;

            for (int groupIndex = 0; groupIndex < groupCount; groupIndex++)
            {
                string groupLabel = "第" + (groupIndex + 1).ToString(CultureInfo.InvariantCulture) + "个刀具组";
                RequireRange(data, groupOffset, GROUP_TOOL_COUNT_OFFSET + 4, groupLabel);
                string name = ReadGbkString(
                    data,
                    groupOffset,
                    GROUP_NAME_LIMIT,
                    groupLabel + "名称",
                    false);
                string description = ReadGbkString(
                    data,
                    groupOffset + GROUP_DESCRIPTION_OFFSET,
                    GROUP_DESCRIPTION_LIMIT,
                    "刀具组“" + name + "”的说明",
                    true);
                if (groupNames.ContainsKey(name))
                {
                    throw new ToolLibraryError("刀具组名称重复：" + name + "。");
                }
                groupNames[name] = true;

                uint toolCountU = ReadU32(
                    data,
                    groupOffset + GROUP_TOOL_COUNT_OFFSET,
                    "刀具组“" + name + "”的刀具数量");
                if (toolCountU > (uint)MAX_TOOLS_PER_GROUP)
                {
                    throw new ToolLibraryError(
                        "刀具组“" + name + "”的刀具数量无效：" +
                        toolCountU.ToString(CultureInfo.InvariantCulture) + "。");
                }
                int toolCount = (int)toolCountU;

                if (toolCount == 0)
                {
                    groups.Add(new ToolGroup(name, description, groupOffset, new Tool[0]));
                    groupOffset = groupOffset + (0x240 - TOOL_RECORD_SIZE);
                    if (groupOffset > data.Length)
                    {
                        throw new ToolLibraryError("刀具库下一组偏移超出文件边界。");
                    }
                    continue;
                }

                RequireRange(data, groupOffset, FIRST_TOOL_OFFSET, groupLabel);
                int toolBase = groupOffset + FIRST_TOOL_OFFSET;
                List<Tool> tools = new List<Tool>(toolCount);
                Dictionary<string, bool> toolNames = new Dictionary<string, bool>(StringComparer.Ordinal);

                for (int toolIndex = 0; toolIndex < toolCount; toolIndex++)
                {
                    long recordOffsetLong = (long)toolBase + (long)toolIndex * (long)TOOL_RECORD_SIZE;
                    if (recordOffsetLong > int.MaxValue)
                    {
                        throw new ToolLibraryError(
                            "刀具库在刀具组“" + name + "”的第" +
                            (toolIndex + 1).ToString(CultureInfo.InvariantCulture) +
                            "把刀具处超出文件边界。");
                    }
                    int recordOffset = (int)recordOffsetLong;
                    string toolLabel = "刀具组“" + name + "”的第" +
                        (toolIndex + 1).ToString(CultureInfo.InvariantCulture) + "把刀具";
                    RequireRange(data, recordOffset, TOOL_DATA_SIZE, toolLabel);
                    string toolName = ReadGbkString(
                        data,
                        recordOffset,
                        TOOL_NAME_LIMIT,
                        toolLabel + "名称",
                        false);
                    if (toolNames.ContainsKey(toolName))
                    {
                        throw new ToolLibraryError(
                            "刀具组“" + name + "”中的刀具名称重复：" + toolName + "。");
                    }
                    toolNames[toolName] = true;

                    Dictionary<string, double> values = new Dictionary<string, double>(StringComparer.Ordinal);
                    for (int f = 0; f < TOOL_DOUBLE_FIELDS.Length; f++)
                    {
                        ToolDoubleField field = TOOL_DOUBLE_FIELDS[f];
                        double value = ReadDouble(
                            data,
                            recordOffset + field.Offset,
                            "刀具“" + toolName + "”的" + field.Name);
                        if (double.IsNaN(value) || double.IsInfinity(value))
                        {
                            throw new ToolLibraryError(
                                "刀具“" + toolName + "”的" + field.Name + "不是有限数值。");
                        }
                        values[field.Name] = value;
                    }
                    tools.Add(new Tool(name, toolName, values));
                }

                anyTools = true;
                groups.Add(new ToolGroup(name, description, groupOffset, tools));
                long nextGroupOffset = (long)groupOffset + 0x240 + (long)(toolCount - 1) * (long)TOOL_RECORD_SIZE;
                if (nextGroupOffset > data.Length)
                {
                    throw new ToolLibraryError("刀具库下一组偏移超出文件边界。");
                }
                groupOffset = (int)nextGroupOffset;
            }

            if (groups.Count == 0 || !anyTools)
            {
                throw new ToolLibraryError("刀具库没有可用刀具。");
            }
            return new ToolLibrary(path, groups);
        }

        private static void AppendUniqueCandidate(
            List<string> target,
            Dictionary<string, bool> seen,
            string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return;
            }
            string normalized;
            try
            {
                normalized = Path.GetFullPath(path);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning(
                    "ToolLibraryReader: invalid candidate path '" + path + "': " + ex.Message);
                normalized = path;
            }
            string key = normalized.ToLowerInvariant();
            if (seen.ContainsKey(key))
            {
                return;
            }
            seen[key] = true;
            target.Add(normalized);
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:300-358 (tool_library_candidates)
        public static List<string> ToolLibraryCandidates()
        {
            return ToolLibraryCandidates(false);
        }

        public static List<string> ToolLibraryCandidates(bool allowShallowDiskScan)
        {
            List<string> explicitList = new List<string>();
            List<string> runningList = new List<string>();
            List<string> autoCandidates = new List<string>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.Ordinal);

            string overridePath = (Environment.GetEnvironmentVariable("ACUT_JD_TOOL_LIBRARY") ?? "").Trim();
            AppendUniqueCandidate(explicitList, seen, overridePath);
            AppendUniqueCandidate(explicitList, seen, LoadSavedPath());

            bool skipSystemDiscovery = SavedToolLibraryPathOverride != null &&
                !JdpaintPathDiscovery.HasAnyTestProvider() &&
                string.IsNullOrEmpty(JdpaintPathDiscovery.ActiveRunningExePath);
            if (!skipSystemDiscovery)
            {
                List<string> runningRaw = JdpaintPathDiscovery.DiscoverRunningResourcePaths(
                    JdpaintPathDiscovery.TOOL_LIB_FILE_NAME);
                for (int i = 0; i < runningRaw.Count; i++)
                {
                    AppendUniqueCandidate(runningList, seen, runningRaw[i]);
                }
            }

            string localAppData = LocalAppDataFolder();
            string systemDrive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").Trim();
            List<string> programFilesRoots = new List<string>();
            string[] pfKeys = new string[] { "ProgramW6432", "ProgramFiles", "ProgramFiles(x86)" };
            for (int i = 0; i < pfKeys.Length; i++)
            {
                string val = (Environment.GetEnvironmentVariable(pfKeys[i]) ?? "").Trim();
                if (val.Length > 0)
                {
                    programFilesRoots.Add(val);
                }
            }
            string[] pfNames = new string[] { "Program Files", "Program Files (x86)" };
            for (int i = 0; i < pfNames.Length; i++)
            {
                programFilesRoots.Add(Path.Combine(systemDrive + Path.DirectorySeparatorChar, pfNames[i]));
            }

            if (!string.IsNullOrEmpty(localAppData))
            {
                string[] vsPfNames = new string[] { "Program Files (x86)", "Program Files" };
                for (int i = 0; i < vsPfNames.Length; i++)
                {
                    string candidate = Path.Combine(
                        Path.Combine(
                            Path.Combine(localAppData, "VirtualStore"),
                            vsPfNames[i]),
                        @"JDPaint\JDPaint 5.21 Ultimate\tool\ToolLib.tst");
                    AppendUniqueCandidate(autoCandidates, seen, candidate);
                }
            }

            for (int i = 0; i < programFilesRoots.Count; i++)
            {
                string candidate = Path.Combine(
                    programFilesRoots[i],
                    @"JDPaint\JDPaint 5.21 Ultimate\tool\ToolLib.tst");
                AppendUniqueCandidate(autoCandidates, seen, candidate);
            }
            if (!skipSystemDiscovery)
            {
                List<string> autoDiscovered = JdpaintPathDiscovery.DiscoverAutoResourcePaths(
                    JdpaintPathDiscovery.TOOL_LIB_FILE_NAME,
                    allowShallowDiskScan);
                for (int i = 0; i < autoDiscovered.Count; i++)
                {
                    AppendUniqueCandidate(autoCandidates, seen, autoDiscovered[i]);
                }
            }

            List<CandidateSortItem> existing = new List<CandidateSortItem>();
            List<string> missing = new List<string>();
            for (int idx = 0; idx < autoCandidates.Count; idx++)
            {
                string p = autoCandidates[idx];
                if (File.Exists(p))
                {
                    double mtime = GetFileMtimeUnix(p);
                    int isNotVs = p.ToLowerInvariant().IndexOf("virtualstore", StringComparison.Ordinal) >= 0 ? 0 : 1;
                    existing.Add(new CandidateSortItem(-mtime, isNotVs, idx, p));
                }
                else
                {
                    missing.Add(p);
                }
            }
            existing.Sort();

            List<string> result = new List<string>(explicitList.Count + runningList.Count + existing.Count + missing.Count);
            result.AddRange(explicitList);
            result.AddRange(runningList);
            for (int i = 0; i < existing.Count; i++)
            {
                result.Add(existing[i].Path);
            }
            result.AddRange(missing);
            return result;
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:361-367 (discover_tool_library_path)
        public static string DiscoverToolLibraryPath()
        {
            List<string> candidates = ToolLibraryCandidates();
            for (int i = 0; i < candidates.Count; i++)
            {
                if (File.Exists(candidates[i]))
                {
                    return Path.GetFullPath(candidates[i]);
                }
            }
            throw new ToolLibraryError(
                "没有找到 JDPaint 5.21 的真实刀具库 ToolLib.tst。" +
                "请在参数设置中手动选择实际的 ToolLib.tst。");
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:370-392 (load_tool_library)
        public static ToolLibrary LoadToolLibrary()
        {
            return LoadToolLibrary(null);
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:370-392 (load_tool_library)
        public static ToolLibrary LoadToolLibrary(string path)
        {
            if (!string.IsNullOrEmpty(path))
            {
                string target = Path.GetFullPath(path);
                if (!File.Exists(target))
                {
                    throw new ToolLibraryError("指定的刀具库文件不存在：" + target);
                }
                return ParseToolLibrary(target);
            }

            List<KeyValuePair<string, ToolLibraryError>> failures =
                new List<KeyValuePair<string, ToolLibraryError>>();
            List<string> candidates = ToolLibraryCandidates();
            for (int i = 0; i < candidates.Count; i++)
            {
                string candidate = candidates[i];
                if (!File.Exists(candidate))
                {
                    continue;
                }
                try
                {
                    return ParseToolLibrary(candidate);
                }
                catch (ToolLibraryError error)
                {
                    failures.Add(new KeyValuePair<string, ToolLibraryError>(candidate, error));
                }
            }
            if (failures.Count > 0)
            {
                List<string> lines = new List<string>();
                lines.Add("找到刀具库文件，但无法读取：");
                for (int i = 0; i < failures.Count; i++)
                {
                    lines.Add(failures[i].Key + "：" + failures[i].Value.Message);
                }
                throw new ToolLibraryError(string.Join("\n", lines.ToArray()));
            }
            throw new ToolLibraryError(
                "没有找到 JDPaint 5.21 的真实刀具库 ToolLib.tst。" +
                "请在参数设置中手动选择实际的 ToolLib.tst。");
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:395-405 (_local_app_data_folder)
        public static string LocalAppDataFolder()
        {
            string baseDir = (Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "").Trim();
            if (baseDir.Length > 0)
            {
                return baseDir;
            }
            string home = (Environment.GetEnvironmentVariable("USERPROFILE") ?? "").Trim();
            if (home.Length == 0)
            {
                string hd = Environment.GetEnvironmentVariable("HOMEDRIVE") ?? "";
                string hp = Environment.GetEnvironmentVariable("HOMEPATH") ?? "";
                home = (hd + hp).Trim();
            }
            if (home.Length == 0)
            {
                return Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            }
            string xpBase = Path.Combine(home, @"Local Settings\Application Data");
            if (Directory.Exists(xpBase))
            {
                return xpBase;
            }
            return Path.Combine(home, @"AppData\Local");
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:408-423 (_version_folder_name)
        public static string VersionFolderName()
        {
            string value = VersionInfo.VERSION;
            if (value == null)
            {
                value = "default";
            }
            value = InvalidFolderCharsRegex.Replace(value, "_").Trim();
            return value.Length > 0 ? value : "default";
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:426-428 (settings_folder)
        public static string SettingsFolder()
        {
            if (SettingsFolderOverride != null)
            {
                return SettingsFolderOverride();
            }
            return Path.Combine(
                Path.Combine(LocalAppDataFolder(), "JDPaint同色选图"),
                VersionFolderName());
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:431-432 (settings_path)
        public static string SettingsPath()
        {
            return Path.Combine(SettingsFolder(), SETTINGS_FILE_NAME);
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:435-455 (load_saved_path)
        public static string LoadSavedPath()
        {
            if (SavedToolLibraryPathOverride != null)
            {
                return SavedToolLibraryPathOverride() ?? "";
            }
            return LoadSavedPathFromFile(SettingsPath(), "tool_library_path");
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:458-506 (save_library_path)
        public static string SaveLibraryPath(string path)
        {
            return SavePathToFile(
                path,
                SettingsPath(),
                "tool_library_path",
                "刀具库文件不存在：",
                "刀具库路径无法序列化：",
                "无法保存刀具库路径：");
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:509-524 (clear_saved_path)
        public static bool ClearSavedPath()
        {
            return ClearSavedPathFile(SettingsPath(), "清除已保存刀具库路径失败：");
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:527-528 (method_settings_path)
        public static string MethodSettingsPath()
        {
            return Path.Combine(SettingsFolder(), METHOD_SETTINGS_FILE_NAME);
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:531-551 (load_saved_mth_path)
        public static string LoadSavedMthPath()
        {
            if (SavedMthPathOverride != null)
            {
                return SavedMthPathOverride() ?? "";
            }
            return LoadSavedPathFromFile(MethodSettingsPath(), "method_mth_path");
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:554-602 (save_mth_path)
        public static string SaveMthPath(string path)
        {
            return SavePathToFile(
                path,
                MethodSettingsPath(),
                "method_mth_path",
                "精雕模板库文件不存在：",
                "模板库路径无法序列化：",
                "无法保存精雕模板库路径：");
        }

        // V2 Source: src/jdpaint_samecolor/tool_library.py:605-620 (clear_saved_mth_path)
        public static bool ClearSavedMthPath()
        {
            return ClearSavedPathFile(MethodSettingsPath(), "清除已保存精雕模板库路径失败：");
        }

        private static string LoadSavedPathFromFile(string target, string jsonKey)
        {
            if (!File.Exists(target))
            {
                return "";
            }
            Dictionary<string, object> root;
            try
            {
                string raw = File.ReadAllText(target, Encoding.UTF8);
                root = MiniJson.Parse(raw) as Dictionary<string, object>;
            }
            catch (IOException ex)
            {
                Trace.TraceWarning("ToolLibraryReader: failed reading '" + target + "': " + ex.Message);
                return "";
            }
            catch (UnauthorizedAccessException ex)
            {
                Trace.TraceWarning("ToolLibraryReader: access denied reading '" + target + "': " + ex.Message);
                return "";
            }
            catch (FormatException ex)
            {
                Trace.TraceWarning("ToolLibraryReader: invalid JSON in '" + target + "': " + ex.Message);
                return "";
            }
            if (root == null)
            {
                return "";
            }
            object valueObj;
            if (!root.TryGetValue(jsonKey, out valueObj))
            {
                return "";
            }
            string value = valueObj as string;
            if (value == null)
            {
                return "";
            }
            value = value.Trim();
            if (value.Length == 0)
            {
                return "";
            }
            try
            {
                value = Path.GetFullPath(value);
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("ToolLibraryReader: invalid saved path '" + value + "': " + ex.Message);
                return "";
            }
            if (!File.Exists(value))
            {
                return "";
            }
            return value;
        }

        private static string SavePathToFile(
            string path,
            string targetSettingsPath,
            string jsonKey,
            string missingMessagePrefix,
            string serializeMessagePrefix,
            string saveErrorPrefix)
        {
            string target = Path.GetFullPath(path);
            if (!File.Exists(target))
            {
                throw new ToolLibraryError(missingMessagePrefix + target);
            }
            Dictionary<string, object> payload = new Dictionary<string, object>(StringComparer.Ordinal);
            payload["version"] = (long)SETTINGS_VERSION;
            payload[jsonKey] = target;
            string text;
            try
            {
                text = MiniJson.Serialize(payload, false, true, 2);
            }
            catch (Exception error)
            {
                throw new ToolLibraryError(serializeMessagePrefix + error.Message);
            }
            byte[] rawBytes = new UTF8Encoding(false).GetBytes(text);
            try
            {
                AtomicJson.AtomicWriteBytes(targetSettingsPath, rawBytes, 6, 0.05);
            }
            catch (Exception error)
            {
                throw new ToolLibraryError(saveErrorPrefix + error.Message);
            }
            return target;
        }

        private static bool ClearSavedPathFile(string target, string warnPrefix)
        {
            if (!File.Exists(target))
            {
                return true;
            }
            try
            {
                File.Delete(target);
                return true;
            }
            catch (Exception error)
            {
                Trace.TraceWarning(warnPrefix + target + " (" + error.Message + ")");
                return false;
            }
        }

        internal static double GetFileMtimeUnix(string path)
        {
            try
            {
                DateTime epoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);
                return (File.GetLastWriteTimeUtc(path) - epoch).TotalSeconds;
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("ToolLibraryReader.GetFileMtimeUnix failed for '" + path + "': " + ex.Message);
                return 0.0;
            }
        }
    }
}
