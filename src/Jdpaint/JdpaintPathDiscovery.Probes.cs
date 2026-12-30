using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;

namespace PureCS.Jdpaint
{
    public static partial class JdpaintPathDiscovery
    {
        private static readonly string[] SkipDirNames = new string[]
        {
            "windows", "winnt", "$recycle.bin", "recycler",
            "system volume information", "perflogs", "recovery",
            "msocache", "config.msi", "intel", "amd", "nvidia",
            "users", "documents and settings", "programdata",
            "appdata", "node_modules", ".git", "winsxs", "temp", "tmp"
        };

        private static readonly string[] CommonSubDirs = new string[]
        {
            @"JDPaint\JDPaint 5.21 Ultimate\tool",
            @"JDPaint\JDPaint 5.21\tool",
            @"JDPaint 5.21 Ultimate\tool",
            @"JDPaint 5.21\tool",
            @"JDPaint5.21\tool",
            @"JDPaint\tool",
            @"Program Files\JDPaint\JDPaint 5.21 Ultimate\tool",
            @"Program Files (x86)\JDPaint\JDPaint 5.21 Ultimate\tool",
            @"精雕\tool"
        };

        private static void CollectHints(List<string> target, Dictionary<string, bool> seen, StringListProvider stub, HintCollector realCollector)
        {
            if (stub != null)
            {
                List<string> values = stub();
                if (values != null)
                {
                    for (int i = 0; i < values.Count; i++)
                    {
                        AddExtractedHint(target, seen, values[i]);
                    }
                }
                return;
            }
            realCollector(target, seen);
        }

        private static void CollectRegistryHints(List<string> hints, Dictionary<string, bool> seen)
        {
            ReadFileAssocCommand(Registry.ClassesRoot, ".jdp", hints, seen);
            ReadFileAssocCommand(Registry.CurrentUser, @"Software\Classes\.jdp", hints, seen);
            ReadRegistryDefaultCommand(Registry.ClassesRoot, @"Applications\JDPaint.exe\shell\open\command", hints, seen);
            ReadRegistryDefaultCommand(Registry.CurrentUser, @"Software\Classes\Applications\JDPaint.exe\shell\open\command", hints, seen);

            ReadUninstallKeys(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", hints, seen);
            ReadUninstallKeys(Registry.LocalMachine, @"SOFTWARE\Wow6432Node\Microsoft\Windows\CurrentVersion\Uninstall", hints, seen);
            ReadUninstallKeys(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall", hints, seen);

            ReadAppPathKey(Registry.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\JDPaint.exe", hints, seen);
            ReadAppPathKey(Registry.LocalMachine, @"SOFTWARE\Wow6432Node\Microsoft\Windows\CurrentVersion\App Paths\JDPaint.exe", hints, seen);
            ReadAppPathKey(Registry.CurrentUser, @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\JDPaint.exe", hints, seen);

            ReadSoftwareTreeHints(Registry.CurrentUser, @"Software\JDPaint", 2, hints, seen);
            ReadSoftwareTreeHints(Registry.LocalMachine, @"SOFTWARE\JDPaint", 2, hints, seen);
            ReadSoftwareTreeHints(Registry.LocalMachine, @"SOFTWARE\Wow6432Node\JDPaint", 2, hints, seen);

            ReadNamedRegistryValues(Registry.CurrentUser, @"Software\Microsoft\Windows\ShellNoRoam\MUICache", hints, seen);
            ReadNamedRegistryValues(Registry.CurrentUser, @"Software\Classes\Local Settings\Software\Microsoft\Windows\Shell\MuiCache", hints, seen);
            ReadNamedRegistryValues(Registry.CurrentUser, @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Compatibility Assistant\Persisted", hints, seen);
            ReadNamedRegistryValues(Registry.CurrentUser, @"Software\Microsoft\Windows NT\CurrentVersion\AppCompatFlags\Compatibility Assistant\Store", hints, seen);
        }

        private static void ReadFileAssocCommand(RegistryKey root, string extSubKey, List<string> hints, Dictionary<string, bool> seen)
        {
            try
            {
                string progId = "";
                using (RegistryKey key = root.OpenSubKey(extSubKey))
                {
                    if (key != null)
                    {
                        progId = (key.GetValue("") as string) ?? "";
                    }
                }
                if (progId.Trim().Length == 0)
                {
                    return;
                }
                string prefix = extSubKey.StartsWith("Software\\", StringComparison.OrdinalIgnoreCase) ? @"Software\Classes\" : "";
                ReadRegistryDefaultCommand(root, prefix + progId.Trim() + @"\shell\open\command", hints, seen);
            }
            catch (Exception ex)
            {
                Trace.TraceInformation("JdpaintPathDiscovery.ReadFileAssocCommand failed '" + extSubKey + "': " + ex.Message);
            }
        }

        private static void ReadRegistryDefaultCommand(RegistryKey root, string subKey, List<string> hints, Dictionary<string, bool> seen)
        {
            try
            {
                using (RegistryKey key = root.OpenSubKey(subKey))
                {
                    if (key != null)
                    {
                        AddExtractedHint(hints, seen, key.GetValue("") as string);
                    }
                }
            }
            catch (Exception ex)
            {
                Trace.TraceInformation("JdpaintPathDiscovery.ReadRegistryDefaultCommand failed '" + subKey + "': " + ex.Message);
            }
        }

        private static void ReadAppPathKey(RegistryKey root, string subKey, List<string> hints, Dictionary<string, bool> seen)
        {
            try
            {
                using (RegistryKey key = root.OpenSubKey(subKey))
                {
                    if (key == null)
                    {
                        return;
                    }
                    AddExtractedHint(hints, seen, key.GetValue("") as string);
                    AddExtractedHint(hints, seen, key.GetValue("Path") as string);
                }
            }
            catch (Exception ex)
            {
                Trace.TraceInformation("JdpaintPathDiscovery.ReadAppPathKey failed '" + subKey + "': " + ex.Message);
            }
        }

        private static void ReadUninstallKeys(RegistryKey root, string subKey, List<string> hints, Dictionary<string, bool> seen)
        {
            try
            {
                using (RegistryKey baseKey = root.OpenSubKey(subKey))
                {
                    if (baseKey == null)
                    {
                        return;
                    }
                    string[] names = baseKey.GetSubKeyNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        try
                        {
                            using (RegistryKey item = baseKey.OpenSubKey(names[i]))
                            {
                                if (item == null)
                                {
                                    continue;
                                }
                                string displayName = (item.GetValue("DisplayName") as string) ?? "";
                                if (!ContainsJdpaintKeyword(names[i]) && !ContainsJdpaintKeyword(displayName))
                                {
                                    continue;
                                }
                                AddExtractedHint(hints, seen, item.GetValue("InstallLocation") as string);
                                AddExtractedHint(hints, seen, item.GetValue("DisplayIcon") as string);
                                AddExtractedHint(hints, seen, item.GetValue("UninstallString") as string);
                            }
                        }
                        catch (Exception ex)
                        {
                            Trace.TraceInformation("JdpaintPathDiscovery.ReadUninstallKeys item '" + names[i] + "': " + ex.Message);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Trace.TraceInformation("JdpaintPathDiscovery.ReadUninstallKeys failed '" + subKey + "': " + ex.Message);
            }
        }

        private static void ReadSoftwareTreeHints(RegistryKey root, string subKey, int depthLeft, List<string> hints, Dictionary<string, bool> seen)
        {
            try
            {
                using (RegistryKey key = root.OpenSubKey(subKey))
                {
                    if (key == null)
                    {
                        return;
                    }
                    string[] valNames = key.GetValueNames();
                    for (int i = 0; i < valNames.Length; i++)
                    {
                        string val = key.GetValue(valNames[i]) as string;
                        if (val != null && val.IndexOf(@":\", StringComparison.Ordinal) >= 0)
                        {
                            AddExtractedHint(hints, seen, val);
                        }
                    }
                    if (depthLeft <= 0)
                    {
                        return;
                    }
                    string[] children = key.GetSubKeyNames();
                    for (int i = 0; i < children.Length; i++)
                    {
                        ReadSoftwareTreeHints(root, subKey + @"\" + children[i], depthLeft - 1, hints, seen);
                    }
                }
            }
            catch (Exception ex)
            {
                Trace.TraceInformation("JdpaintPathDiscovery.ReadSoftwareTreeHints failed '" + subKey + "': " + ex.Message);
            }
        }

        private static void ReadNamedRegistryValues(RegistryKey root, string subKey, List<string> hints, Dictionary<string, bool> seen)
        {
            try
            {
                using (RegistryKey key = root.OpenSubKey(subKey))
                {
                    if (key == null)
                    {
                        return;
                    }
                    string[] names = key.GetValueNames();
                    for (int i = 0; i < names.Length; i++)
                    {
                        string n = names[i];
                        string v = key.GetValue(n) as string;
                        if (ContainsJdpaintKeyword(n) || ContainsJdpaintKeyword(v))
                        {
                            AddExtractedHint(hints, seen, n);
                            AddExtractedHint(hints, seen, v);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                Trace.TraceInformation("JdpaintPathDiscovery.ReadNamedRegistryValues failed '" + subKey + "': " + ex.Message);
            }
        }

        private static void CollectShortcutHints(List<string> hints, Dictionary<string, bool> seen)
        {
            List<string> roots = new List<string>();
            Dictionary<string, bool> rootSeen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            AddUniquePath(roots, rootSeen, SafeGetSpecialFolder(Environment.SpecialFolder.DesktopDirectory));
            AddUniquePath(roots, rootSeen, SafeGetSpecialFolder(Environment.SpecialFolder.StartMenu));

            string pub = (Environment.GetEnvironmentVariable("PUBLIC") ?? "").Trim();
            if (pub.Length > 0)
            {
                AddUniquePath(roots, rootSeen, Path.Combine(pub, "Desktop"));
            }
            string allUsers = (Environment.GetEnvironmentVariable("ALLUSERSPROFILE") ?? "").Trim();
            if (allUsers.Length > 0)
            {
                AddUniquePath(roots, rootSeen, Path.Combine(allUsers, "Desktop"));
                AddUniquePath(roots, rootSeen, Path.Combine(allUsers, "桌面"));
                AddUniquePath(roots, rootSeen, Path.Combine(allUsers, @"Microsoft\Windows\Start Menu"));
                AddUniquePath(roots, rootSeen, Path.Combine(allUsers, "Start Menu"));
                AddUniquePath(roots, rootSeen, Path.Combine(allUsers, "「开始」菜单"));
            }
            string appData = SafeGetSpecialFolder(Environment.SpecialFolder.ApplicationData);
            if (appData.Length > 0)
            {
                AddUniquePath(roots, rootSeen, Path.Combine(appData, @"Microsoft\Internet Explorer\Quick Launch"));
            }

            for (int i = 0; i < roots.Count; i++)
            {
                if (Directory.Exists(roots[i]))
                {
                    ScanLnkDir(roots[i], 0, 3, hints, seen);
                }
            }
        }

        private static void ScanLnkDir(string dir, int depth, int maxDepth, List<string> hints, Dictionary<string, bool> seen)
        {
            try
            {
                string[] files = Directory.GetFiles(dir, "*.lnk");
                for (int i = 0; i < files.Length; i++)
                {
                    if (ContainsJdpaintKeyword(Path.GetFileName(files[i])))
                    {
                        AddExtractedHint(hints, seen, TryParseLnkFile(files[i]));
                    }
                }
            }
            catch (Exception ex)
            {
                Trace.TraceInformation("JdpaintPathDiscovery.ScanLnkDir files '" + dir + "': " + ex.Message);
            }
            if (depth >= maxDepth)
            {
                return;
            }
            try
            {
                string[] subDirs = Directory.GetDirectories(dir);
                for (int i = 0; i < subDirs.Length; i++)
                {
                    ScanLnkDir(subDirs[i], depth + 1, maxDepth, hints, seen);
                }
            }
            catch (Exception ex)
            {
                Trace.TraceInformation("JdpaintPathDiscovery.ScanLnkDir dirs '" + dir + "': " + ex.Message);
            }
        }

        private static List<string> GetFixedDriveRoots()
        {
            List<string> roots = new List<string>();
            Dictionary<string, bool> seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            if (FixedDriveRootsProvider != null)
            {
                List<string> stub = FixedDriveRootsProvider();
                if (stub != null)
                {
                    for (int i = 0; i < stub.Count; i++)
                    {
                        AddUniquePath(roots, seen, stub[i]);
                    }
                }
                return roots;
            }
            try
            {
                DriveInfo[] drives = DriveInfo.GetDrives();
                for (int i = 0; i < drives.Length; i++)
                {
                    try
                    {
                        if (drives[i].DriveType == DriveType.Fixed && drives[i].IsReady)
                        {
                            AddUniquePath(roots, seen, drives[i].RootDirectory.FullName);
                        }
                    }
                    catch (Exception ex)
                    {
                        Trace.TraceInformation("JdpaintPathDiscovery drive check failed: " + ex.Message);
                    }
                }
            }
            catch (Exception ex)
            {
                Trace.TraceWarning("JdpaintPathDiscovery.GetFixedDriveRoots failed: " + ex.Message);
            }
            return roots;
        }

        private static void CollectQuickFixedDriveHints(List<string> hints, Dictionary<string, bool> seen)
        {
            List<string> roots = GetFixedDriveRoots();
            for (int r = 0; r < roots.Count; r++)
            {
                string root = roots[r];
                for (int s = 0; s < CommonSubDirs.Length; s++)
                {
                    string candidate = Path.Combine(root, CommonSubDirs[s]);
                    if (Directory.Exists(candidate))
                    {
                        AddUniquePath(hints, seen, candidate);
                    }
                }
                try
                {
                    string[] topDirs = Directory.GetDirectories(root);
                    for (int i = 0; i < topDirs.Length; i++)
                    {
                        if (!ContainsJdpaintKeyword(Path.GetFileName(topDirs[i])))
                        {
                            continue;
                        }
                        AddUniquePath(hints, seen, topDirs[i]);
                        try
                        {
                            string[] children = Directory.GetDirectories(topDirs[i]);
                            for (int c = 0; c < children.Length; c++)
                            {
                                AddUniquePath(hints, seen, children[c]);
                            }
                        }
                        catch (Exception ex)
                        {
                            Trace.TraceInformation("JdpaintPathDiscovery quick subdirs '" + topDirs[i] + "': " + ex.Message);
                        }
                    }
                }
                catch (Exception ex)
                {
                    Trace.TraceInformation("JdpaintPathDiscovery quick root '" + root + "': " + ex.Message);
                }
            }
        }

        internal static List<string> OrderRootsNonSystemFirst(IList<string> roots)
        {
            List<string> nonSystem = new List<string>();
            List<string> system = new List<string>();
            if (roots == null)
            {
                return nonSystem;
            }
            string sysDrive = (Environment.GetEnvironmentVariable("SystemDrive") ?? "C:").Trim().TrimEnd('\\', '/');
            if (sysDrive.Length == 0)
            {
                sysDrive = "C:";
            }
            for (int i = 0; i < roots.Count; i++)
            {
                string r = roots[i];
                if (string.IsNullOrEmpty(r))
                {
                    continue;
                }
                string trimmed = r.Trim();
                if (trimmed.Length >= 2 && trimmed[1] == ':' &&
                    string.Equals(trimmed.Substring(0, 2), sysDrive, StringComparison.OrdinalIgnoreCase))
                {
                    system.Add(r);
                }
                else
                {
                    nonSystem.Add(r);
                }
            }
            nonSystem.AddRange(system);
            return nonSystem;
        }

        private static List<string> RunShallowBfsScan(string fileName)
        {
            List<string> hits = new List<string>();
            Queue<DirNode> queue = new Queue<DirNode>();
            Dictionary<string, bool> visited = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);

            List<string> roots = OrderRootsNonSystemFirst(GetFixedDriveRoots());
            string desktop = SafeGetSpecialFolder(Environment.SpecialFolder.DesktopDirectory);
            string docs = SafeGetSpecialFolder(Environment.SpecialFolder.Personal);
            if (desktop.Length > 0)
            {
                roots.Add(desktop);
            }
            if (docs.Length > 0)
            {
                roots.Add(docs);
            }
            for (int i = 0; i < roots.Count; i++)
            {
                string norm = NormalizeFullPathSafe(roots[i]);
                if (norm.Length > 0 && !visited.ContainsKey(norm) && Directory.Exists(norm))
                {
                    visited[norm] = true;
                    queue.Enqueue(new DirNode(norm, 0, false));
                }
            }

            Stopwatch sw = Stopwatch.StartNew();
            int dirCount = 0;
            while (queue.Count > 0 && dirCount < SHALLOW_DIR_BUDGET && sw.ElapsedMilliseconds < SHALLOW_TIMEOUT_MS)
            {
                DirNode node = queue.Dequeue();
                dirCount++;
                string target = Path.Combine(node.Path, fileName);
                if (File.Exists(target))
                {
                    hits.Add(target);
                }
                string vsTarget = MapToVirtualStorePath(target);
                if (vsTarget.Length > 0 && File.Exists(vsTarget))
                {
                    hits.Add(vsTarget);
                }
                string toolTarget = Path.Combine(Path.Combine(node.Path, "tool"), fileName);
                if (File.Exists(toolTarget))
                {
                    hits.Add(toolTarget);
                }
                string vsToolTarget = MapToVirtualStorePath(toolTarget);
                if (vsToolTarget.Length > 0 && File.Exists(vsToolTarget))
                {
                    hits.Add(vsToolTarget);
                }
                if (node.Depth >= SHALLOW_MAX_DEPTH)
                {
                    continue;
                }

                string[] subDirs;
                try
                {
                    subDirs = Directory.GetDirectories(node.Path);
                }
                catch (Exception ex)
                {
                    Trace.TraceInformation("JdpaintPathDiscovery BFS skip '" + node.Path + "': " + ex.Message);
                    continue;
                }
                for (int i = 0; i < subDirs.Length; i++)
                {
                    string sub = subDirs[i];
                    string name = Path.GetFileName(sub);
                    if (string.IsNullOrEmpty(name) || IsSkippedDirName(name))
                    {
                        continue;
                    }
                    if (node.FilterChildren && !ContainsVendorKeyword(name))
                    {
                        continue;
                    }
                    bool isPf = string.Equals(name, "Program Files", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(name, "Program Files (x86)", StringComparison.OrdinalIgnoreCase);
                    string norm = NormalizeFullPathSafe(sub);
                    if (norm.Length > 0 && !visited.ContainsKey(norm))
                    {
                        visited[norm] = true;
                        queue.Enqueue(new DirNode(norm, node.Depth + 1, isPf));
                    }
                }
            }
            return hits;
        }

        private static bool IsSkippedDirName(string name)
        {
            for (int i = 0; i < SkipDirNames.Length; i++)
            {
                if (string.Equals(name, SkipDirNames[i], StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        private static bool ContainsJdpaintKeyword(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            return text.IndexOf("jdpaint", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("精雕", StringComparison.Ordinal) >= 0;
        }

        private static bool ContainsVendorKeyword(string text)
        {
            if (ContainsJdpaintKeyword(text))
            {
                return true;
            }
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            return text.IndexOf("beijing", StringComparison.OrdinalIgnoreCase) >= 0 || text.IndexOf("北京", StringComparison.Ordinal) >= 0;
        }
    }
}
