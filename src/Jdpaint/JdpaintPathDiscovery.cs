using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;

namespace PureCS.Jdpaint
{
    public delegate List<string> StringListProvider();
    public delegate string PidExePathProvider(int pid);

    public sealed class RunningJdpaintFollowDecision
    {
        public readonly bool ShouldSwitchMth;
        public readonly bool ShouldSwitchToolLib;
        public readonly bool ClearManualPin;
        public readonly string NextManualPinnedExePath;
        public readonly string Reason;

        public RunningJdpaintFollowDecision(
            bool shouldSwitchMth,
            bool shouldSwitchToolLib,
            bool clearManualPin,
            string nextManualPinnedExePath,
            string reason)
        {
            ShouldSwitchMth = shouldSwitchMth;
            ShouldSwitchToolLib = shouldSwitchToolLib;
            ClearManualPin = clearManualPin;
            NextManualPinnedExePath = nextManualPinnedExePath ?? "";
            Reason = reason ?? "";
        }
    }

    public static partial class JdpaintPathDiscovery
    {
        public const string METHOD_FILE_NAME = "Method.mth";
        public const string TOOL_LIB_FILE_NAME = "ToolLib.tst";

        private const int CACHE_TTL_SECONDS = 30;
        private const int SHALLOW_MAX_DEPTH = 3;
        private const long SHALLOW_TIMEOUT_MS = 600;
        private const int SHALLOW_DIR_BUDGET = 4000;
        private const int MAX_LNK_BYTES = 2 * 1024 * 1024;

        private delegate void HintCollector(List<string> hints, Dictionary<string, bool> seen);

        private sealed class CacheEntry
        {
            public readonly DateTime TimestampUtc;
            public readonly bool IncludesShallowScan;
            public readonly List<string> Paths;

            public CacheEntry(DateTime timestampUtc, bool includesShallowScan, List<string> paths)
            {
                TimestampUtc = timestampUtc;
                IncludesShallowScan = includesShallowScan;
                Paths = paths;
            }
        }

        private sealed class SortItem : IComparable<SortItem>
        {
            public readonly int RunningRank;
            public readonly double NegMtime;
            public readonly int IsNotVs;
            public readonly int Index;
            public readonly string Path;

            public SortItem(int runningRank, double negMtime, int isNotVs, int index, string path)
            {
                RunningRank = runningRank;
                NegMtime = negMtime;
                IsNotVs = isNotVs;
                Index = index;
                Path = path;
            }

            public int CompareTo(SortItem other)
            {
                int cmp = RunningRank.CompareTo(other.RunningRank);
                if (cmp != 0)
                {
                    return cmp;
                }
                cmp = NegMtime.CompareTo(other.NegMtime);
                if (cmp != 0)
                {
                    return cmp;
                }
                cmp = IsNotVs.CompareTo(other.IsNotVs);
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

        private struct DirNode
        {
            public readonly string Path;
            public readonly int Depth;
            public readonly bool FilterChildren;

            public DirNode(string path, int depth, bool filterChildren)
            {
                Path = path;
                Depth = depth;
                FilterChildren = filterChildren;
            }
        }

        public static StringListProvider RunningExePathsProvider;
        public static StringListProvider RegistryHintPathsProvider;
        public static StringListProvider ShortcutHintPathsProvider;
        public static StringListProvider FixedDriveRootsProvider;
        public static PidExePathProvider PidExePathProvider;

        private static readonly object ActiveExeLock = new object();
        private static readonly object CacheLock = new object();
        private static readonly Dictionary<string, CacheEntry> AutoCache =
            new Dictionary<string, CacheEntry>(StringComparer.OrdinalIgnoreCase);
        private static string _activeRunningExePath = "";

        public static string ActiveRunningExePath
        {
            get
            {
                lock (ActiveExeLock)
                {
                    return _activeRunningExePath;
                }
            }
            set
            {
                lock (ActiveExeLock)
                {
                    _activeRunningExePath = value ?? "";
                }
            }
        }

        internal static bool HasAnyTestProvider()
        {
            return RunningExePathsProvider != null ||
                RegistryHintPathsProvider != null ||
                ShortcutHintPathsProvider != null ||
                FixedDriveRootsProvider != null ||
                PidExePathProvider != null;
        }

        public static void InvalidateCache()
        {
            lock (CacheLock)
            {
                AutoCache.Clear();
            }
        }

        public static string NormalizeFullPathSafe(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return "";
            }
            string trimmed = path.Trim();
            if (trimmed.Length == 0)
            {
                return "";
            }
            string full;
            try
            {
                full = Path.GetFullPath(trimmed);
            }
            catch (Exception ex)
            {
                Trace.TraceInformation("JdpaintPathDiscovery.NormalizeFullPathSafe invalid '" + trimmed + "': " + ex.Message);
                return "";
            }
            while (full.Length > 3 && (full[full.Length - 1] == '\\' || full[full.Length - 1] == '/'))
            {
                full = full.Substring(0, full.Length - 1);
            }
            return full;
        }

        public static bool PathsEqual(string a, string b)
        {
            string na = NormalizeFullPathSafe(a);
            string nb = NormalizeFullPathSafe(b);
            if (na.Length == 0 || nb.Length == 0)
            {
                return false;
            }
            return string.Equals(na, nb, StringComparison.OrdinalIgnoreCase);
        }

        public static string TryGetProcessExePath(int pid)
        {
            if (PidExePathProvider != null)
            {
                return PidExePathProvider(pid) ?? "";
            }
            if (pid <= 0)
            {
                return "";
            }
            try
            {
                using (Process proc = Process.GetProcessById(pid))
                {
                    return (proc.MainModule != null ? proc.MainModule.FileName : "") ?? "";
                }
            }
            catch (Exception ex)
            {
                Trace.TraceInformation("JdpaintPathDiscovery.TryGetProcessExePath pid=" + pid + ": " + ex.Message);
                return "";
            }
        }

        public static List<string> FindRunningJdpaintExePaths()
        {
            List<string> results = new List<string>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (RunningExePathsProvider != null)
            {
                List<string> stub = RunningExePathsProvider();
                if (stub != null)
                {
                    for (int i = 0; i < stub.Count; i++)
                    {
                        AddUniquePath(results, seen, stub[i]);
                    }
                }
                return results;
            }

            AddUniquePath(results, seen, ActiveRunningExePath);
            Process[] procs = null;
            try
            {
                procs = Process.GetProcesses();
                for (int i = 0; i < procs.Length; i++)
                {
                    Process p = procs[i];
                    if (p == null)
                    {
                        continue;
                    }
                    try
                    {
                        string name = p.ProcessName ?? "";
                        if (name.IndexOf("jdpaint", StringComparison.OrdinalIgnoreCase) >= 0 && p.MainModule != null)
                        {
                            AddUniquePath(results, seen, p.MainModule.FileName);
                        }
                    }
                    catch (Exception ex)
                    {
                        Trace.TraceInformation("JdpaintPathDiscovery.FindRunningJdpaintExePaths module read failed: " + ex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("JdpaintPathDiscovery.FindRunningJdpaintExePaths enumerate failed: " + ex.Message);
            }
            finally
            {
                if (procs != null)
                {
                    for (int i = 0; i < procs.Length; i++)
                    {
                        if (procs[i] != null)
                        {
                            try
                            {
                                procs[i].Dispose();
                            }
                            catch (Exception ex)
                            {
                                Trace.TraceInformation("JdpaintPathDiscovery process dispose: " + ex.Message);
                            }
                        }
                    }
                }
            }
            return results;
        }

        public static string MapToVirtualStorePath(string path)
        {
            if (string.IsNullOrEmpty(path))
            {
                return "";
            }
            string norm = NormalizeFullPathSafe(path);
            if (!IsValidDrivePathSyntax(norm))
            {
                return "";
            }
            if (norm.IndexOf("virtualstore", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return "";
            }
            string localAppData = "";
            try
            {
                localAppData = ToolLibraryReader.LocalAppDataFolder();
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("JdpaintPathDiscovery.MapToVirtualStorePath LocalAppData failed: " + ex.Message);
                return "";
            }
            if (string.IsNullOrEmpty(localAppData))
            {
                return "";
            }
            string rel = norm.Substring(3).TrimStart('\\', '/');
            if (rel.Length == 0)
            {
                return "";
            }
            return Path.Combine(Path.Combine(localAppData, "VirtualStore"), rel);
        }

        public static List<string> ResolveCandidateToolDirsFromHint(string exeOrDirPath)
        {
            List<string> dirs = new List<string>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            string norm = NormalizeFullPathSafe(exeOrDirPath);
            if (norm.Length == 0)
            {
                return dirs;
            }

            string baseDir = LooksLikeFile(norm) ? SafeGetDirectoryName(norm) : norm;
            if (baseDir.Length == 0)
            {
                return dirs;
            }

            AddUniquePath(dirs, seen, baseDir);
            AddUniquePath(dirs, seen, Path.Combine(baseDir, "tool"));

            string parent = SafeGetDirectoryName(baseDir);
            if (parent.Length > 0)
            {
                AddUniquePath(dirs, seen, parent);
                AddUniquePath(dirs, seen, Path.Combine(parent, "tool"));
                string grandParent = SafeGetDirectoryName(parent);
                if (grandParent.Length > 0)
                {
                    AddUniquePath(dirs, seen, Path.Combine(grandParent, "tool"));
                }
            }
            return dirs;
        }

        public static string ResolveMthForExePath(string exePath)
        {
            return ResolveResourceForExePath(exePath, METHOD_FILE_NAME);
        }

        public static string ResolveToolLibForExePath(string exePath)
        {
            return ResolveResourceForExePath(exePath, TOOL_LIB_FILE_NAME);
        }

        public static string ResolveMthForPid(int pid)
        {
            return ResolveMthForExePath(TryGetProcessExePath(pid));
        }

        public static string ResolveToolLibForPid(int pid)
        {
            return ResolveToolLibForExePath(TryGetProcessExePath(pid));
        }

        public static List<string> DiscoverRunningResourcePaths(string fileName)
        {
            List<string> result = new List<string>();
            if (string.IsNullOrEmpty(fileName))
            {
                return result;
            }
            bool validateMth = string.Equals(fileName, METHOD_FILE_NAME, StringComparison.OrdinalIgnoreCase);
            string activeExe = ActiveRunningExePath;
            List<string> exes = FindRunningJdpaintExePaths();

            List<string> ordered = new List<string>();
            Dictionary<string, int> rankByPath = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < exes.Count; i++)
            {
                int rank = (!string.IsNullOrEmpty(activeExe) && PathsEqual(exes[i], activeExe)) ? 0 : 1;
                List<string> dirs = ResolveCandidateToolDirsFromHint(exes[i]);
                for (int d = 0; d < dirs.Count; d++)
                {
                    string target = Path.Combine(dirs[d], fileName);
                    TrackRankedCandidate(ordered, rankByPath, MapToVirtualStorePath(target), rank);
                    TrackRankedCandidate(ordered, rankByPath, target, rank);
                }
            }

            List<SortItem> items = new List<SortItem>();
            for (int i = 0; i < ordered.Count; i++)
            {
                string p = ordered[i];
                if (!File.Exists(p))
                {
                    continue;
                }
                if (validateMth && !MethodLibrary.ValidateMthFile(p))
                {
                    continue;
                }
                items.Add(BuildSortItem(rankByPath[p], i, p));
            }
            items.Sort();
            for (int i = 0; i < items.Count; i++)
            {
                result.Add(items[i].Path);
            }
            return result;
        }

        public static List<string> DiscoverAutoResourcePaths(string fileName, bool allowShallowDiskScan)
        {
            if (string.IsNullOrEmpty(fileName))
            {
                return new List<string>();
            }
            bool bypassCache = HasAnyTestProvider();
            if (!bypassCache)
            {
                lock (CacheLock)
                {
                    CacheEntry entry;
                    if (AutoCache.TryGetValue(fileName, out entry))
                    {
                        double ageSec = (DateTime.UtcNow - entry.TimestampUtc).TotalSeconds;
                        if (ageSec >= 0 && ageSec <= CACHE_TTL_SECONDS && (!allowShallowDiskScan || entry.IncludesShallowScan))
                        {
                            return new List<string>(entry.Paths);
                        }
                    }
                }
            }

            List<string> hints = new List<string>();
            Dictionary<string, bool> hintSeen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            CollectHints(hints, hintSeen, RegistryHintPathsProvider, CollectRegistryHints);
            CollectHints(hints, hintSeen, ShortcutHintPathsProvider, CollectShortcutHints);
            CollectQuickFixedDriveHints(hints, hintSeen);

            List<string> candidates = new List<string>();
            Dictionary<string, bool> candSeen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < hints.Count; i++)
            {
                List<string> dirs = ResolveCandidateToolDirsFromHint(hints[i]);
                for (int d = 0; d < dirs.Count; d++)
                {
                    AddFileAndVirtualStore(candidates, candSeen, Path.Combine(dirs[d], fileName));
                }
            }

            List<string> existing = FilterExisting(candidates);
            bool ranShallow = false;
            if (existing.Count == 0 || allowShallowDiskScan)
            {
                ranShallow = true;
                List<string> shallowHits = RunShallowBfsScan(fileName);
                for (int i = 0; i < shallowHits.Count; i++)
                {
                    AddFileAndVirtualStore(candidates, candSeen, shallowHits[i]);
                }
                existing = FilterExisting(candidates);
            }

            List<SortItem> items = new List<SortItem>(existing.Count);
            for (int i = 0; i < existing.Count; i++)
            {
                items.Add(BuildSortItem(0, i, existing[i]));
            }
            items.Sort();
            List<string> sorted = new List<string>(items.Count);
            for (int i = 0; i < items.Count; i++)
            {
                sorted.Add(items[i].Path);
            }

            if (!bypassCache)
            {
                lock (CacheLock)
                {
                    AutoCache[fileName] = new CacheEntry(DateTime.UtcNow, ranShallow, new List<string>(sorted));
                }
            }
            return sorted;
        }

        public static RunningJdpaintFollowDecision EvaluateRunningFollow(
            string runningExePath,
            string manualPinnedForExePath,
            string currentActiveMthPath,
            string resolvedRunningMthPath,
            string currentToolLibPath,
            string resolvedRunningToolLibPath)
        {
            if (string.IsNullOrEmpty(runningExePath))
            {
                return new RunningJdpaintFollowDecision(false, false, false, manualPinnedForExePath ?? "", "no_running_jdpaint");
            }
            if (!string.IsNullOrEmpty(manualPinnedForExePath) && PathsEqual(manualPinnedForExePath, runningExePath))
            {
                return new RunningJdpaintFollowDecision(false, false, false, manualPinnedForExePath, "manual_pinned_same_exe");
            }
            bool clearPin = !string.IsNullOrEmpty(manualPinnedForExePath);
            bool switchMth = !string.IsNullOrEmpty(resolvedRunningMthPath) && !PathsEqual(currentActiveMthPath, resolvedRunningMthPath);
            bool switchToolLib = !string.IsNullOrEmpty(resolvedRunningToolLibPath) && !PathsEqual(currentToolLibPath, resolvedRunningToolLibPath);
            string reason;
            if (switchMth || switchToolLib)
            {
                reason = "follow_switch";
            }
            else if (string.IsNullOrEmpty(resolvedRunningMthPath) && string.IsNullOrEmpty(resolvedRunningToolLibPath))
            {
                reason = "running_resource_missing";
            }
            else
            {
                reason = "already_aligned";
            }
            return new RunningJdpaintFollowDecision(switchMth, switchToolLib, clearPin, "", reason);
        }

        private static string ResolveResourceForExePath(string exePath, string fileName)
        {
            if (string.IsNullOrEmpty(exePath))
            {
                return "";
            }
            bool validateMth = string.Equals(fileName, METHOD_FILE_NAME, StringComparison.OrdinalIgnoreCase);
            List<string> dirs = ResolveCandidateToolDirsFromHint(exePath);
            List<string> candidates = new List<string>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < dirs.Count; i++)
            {
                AddFileAndVirtualStore(candidates, seen, Path.Combine(dirs[i], fileName));
            }
            List<SortItem> items = new List<SortItem>();
            for (int i = 0; i < candidates.Count; i++)
            {
                string p = candidates[i];
                if (!File.Exists(p))
                {
                    continue;
                }
                if (validateMth && !MethodLibrary.ValidateMthFile(p))
                {
                    continue;
                }
                items.Add(BuildSortItem(0, i, p));
            }
            if (items.Count == 0)
            {
                return "";
            }
            items.Sort();
            return items[0].Path;
        }
    }
}
