using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;

namespace PureCS.Jdpaint
{
    public static partial class JdpaintPathDiscovery
    {
        private static readonly byte[] LnkClsid = new byte[]
        {
            0x01, 0x14, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00,
            0xC0, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x46
        };

        private static readonly string[] KnownExtensions = new string[]
        {
            ".exe", ".lnk", ".mth", ".tst", ".jdp", ".dll", ".ico"
        };

        public static string ExtractPathFromCommandLine(string raw)
        {
            if (string.IsNullOrEmpty(raw))
            {
                return "";
            }
            string s = StripSuffixIgnoreCase(raw.Trim(), ".FriendlyAppName");
            s = StripSuffixIgnoreCase(s, ".ApplicationCompany").Trim();
            if (s.Length == 0)
            {
                return "";
            }

            string candidate;
            if (s[0] == '"')
            {
                int close = s.IndexOf('"', 1);
                candidate = close > 1 ? s.Substring(1, close - 1).Trim() : s.Substring(1).Trim();
            }
            else
            {
                int driveIdx = FindDriveRootIndex(s, 0);
                if (driveIdx < 0)
                {
                    return "";
                }
                candidate = TrimUnquotedPathTail(s.Substring(driveIdx));
            }

            candidate = StripTrailingIconIndex(candidate.Trim().Trim('"')).Trim();
            return IsValidDrivePathSyntax(candidate) ? candidate : "";
        }

        public static string TryParseLnkTarget(byte[] data)
        {
            if (data == null || data.Length < 76 || BitConverter.ToUInt32(data, 0) != 0x4Cu)
            {
                return "";
            }
            for (int i = 0; i < LnkClsid.Length; i++)
            {
                if (data[4 + i] != LnkClsid[i])
                {
                    return "";
                }
            }

            uint flags = BitConverter.ToUInt32(data, 0x14);
            int offset = 76;
            if ((flags & 0x01u) != 0)
            {
                if (offset + 2 > data.Length)
                {
                    return "";
                }
                offset += 2 + BitConverter.ToUInt16(data, offset);
            }

            if ((flags & 0x02u) != 0 && offset >= 0 && offset + 28 <= data.Length)
            {
                int infoSize = BitConverter.ToInt32(data, offset);
                int headerSize = BitConverter.ToInt32(data, offset + 4);
                int infoFlags = BitConverter.ToInt32(data, offset + 8);
                int localBaseOff = BitConverter.ToInt32(data, offset + 16);
                int commonSuffixOff = BitConverter.ToInt32(data, offset + 24);
                if (infoSize >= 28 && infoSize <= data.Length - offset && (infoFlags & 0x01) != 0)
                {
                    int end = offset + infoSize;
                    int maxOff = end - offset;
                    string basePath = "";
                    string suffix = "";
                    if (headerSize >= 0x24 && offset + 36 <= end)
                    {
                        int lbUni = BitConverter.ToInt32(data, offset + 28);
                        if (lbUni > 0 && lbUni < maxOff)
                        {
                            basePath = ReadUtf16Z(data, offset + lbUni, end);
                        }
                        int csUni = BitConverter.ToInt32(data, offset + 32);
                        if (csUni > 0 && csUni < maxOff)
                        {
                            suffix = ReadUtf16Z(data, offset + csUni, end);
                        }
                    }
                    if (basePath.Length == 0 && localBaseOff > 0 && localBaseOff < maxOff)
                    {
                        basePath = ReadAnsiZ(data, offset + localBaseOff, end);
                    }
                    if (suffix.Length == 0 && commonSuffixOff > 0 && commonSuffixOff < maxOff)
                    {
                        suffix = ReadAnsiZ(data, offset + commonSuffixOff, end);
                    }
                    string combined = CombineLnkParts(basePath, suffix);
                    if (combined.Length > 0)
                    {
                        return combined;
                    }
                }
            }

            return ScanEmbeddedExePath(data);
        }

        public static string TryParseLnkFile(string lnkPath)
        {
            if (string.IsNullOrEmpty(lnkPath) || !File.Exists(lnkPath))
            {
                return "";
            }
            try
            {
                FileInfo info = new FileInfo(lnkPath);
                if (info.Length <= 0 || info.Length > MAX_LNK_BYTES)
                {
                    return "";
                }
                byte[] data;
                using (FileStream fs = new FileStream(lnkPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    data = new byte[(int)info.Length];
                    int readTotal = 0;
                    while (readTotal < data.Length)
                    {
                        int n = fs.Read(data, readTotal, data.Length - readTotal);
                        if (n <= 0)
                        {
                            break;
                        }
                        readTotal += n;
                    }
                    if (readTotal < data.Length)
                    {
                        Array.Resize(ref data, readTotal);
                    }
                }
                return TryParseLnkTarget(data);
            }
            catch (Exception ex)
            {
                Trace.TraceInformation("JdpaintPathDiscovery.TryParseLnkFile failed '" + lnkPath + "': " + ex.Message);
                return "";
            }
        }

        private static string TrimUnquotedPathTail(string s)
        {
            int bestEnd = -1;
            for (int i = 0; i < KnownExtensions.Length; i++)
            {
                string ext = KnownExtensions[i];
                int pos = 0;
                while (pos < s.Length)
                {
                    int idx = s.IndexOf(ext, pos, StringComparison.OrdinalIgnoreCase);
                    if (idx < 0)
                    {
                        break;
                    }
                    int end = idx + ext.Length;
                    if (end == s.Length || s[end] == ' ' || s[end] == '\t' || s[end] == ',' || s[end] == '"' || s[end] == '/')
                    {
                        bestEnd = end;
                        break;
                    }
                    pos = idx + 1;
                }
                if (bestEnd > 0)
                {
                    break;
                }
            }
            if (bestEnd > 0)
            {
                return s.Substring(0, bestEnd).Trim();
            }
            int quoteIdx = s.IndexOf('"');
            return (quoteIdx > 0 ? s.Substring(0, quoteIdx) : s).Trim();
        }

        private static string StripTrailingIconIndex(string s)
        {
            int comma = s.LastIndexOf(',');
            if (comma <= 2)
            {
                return s;
            }
            string tail = s.Substring(comma + 1).Trim();
            if (tail.Length == 0)
            {
                return s.Substring(0, comma).Trim();
            }
            int start = (tail[0] == '-' || tail[0] == '+') ? 1 : 0;
            if (start >= tail.Length)
            {
                return s;
            }
            for (int i = start; i < tail.Length; i++)
            {
                if (tail[i] < '0' || tail[i] > '9')
                {
                    return s;
                }
            }
            return s.Substring(0, comma).Trim();
        }

        private static string StripSuffixIgnoreCase(string s, string suffix)
        {
            return s.EndsWith(suffix, StringComparison.OrdinalIgnoreCase) ? s.Substring(0, s.Length - suffix.Length) : s;
        }

        private static int FindDriveRootIndex(string s, int start)
        {
            for (int i = start; i + 2 < s.Length; i++)
            {
                if (IsAsciiLetter(s[i]) && s[i + 1] == ':' && (s[i + 2] == '\\' || s[i + 2] == '/'))
                {
                    return i;
                }
            }
            return -1;
        }

        private static bool IsValidDrivePathSyntax(string s)
        {
            if (string.IsNullOrEmpty(s) || s.Length < 3)
            {
                return false;
            }
            if (!IsAsciiLetter(s[0]) || s[1] != ':' || (s[2] != '\\' && s[2] != '/'))
            {
                return false;
            }
            return s.IndexOfAny(new char[] { '<', '>', '"', '|', '?', '*' }) < 0;
        }

        private static bool IsAsciiLetter(char c)
        {
            return (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z');
        }

        private static string ReadUtf16Z(byte[] data, int start, int end)
        {
            int cur = start;
            while (cur + 1 < end && (data[cur] != 0 || data[cur + 1] != 0))
            {
                cur += 2;
            }
            return cur > start ? Encoding.Unicode.GetString(data, start, cur - start) : "";
        }

        private static string ReadAnsiZ(byte[] data, int start, int end)
        {
            int cur = start;
            while (cur < end && data[cur] != 0)
            {
                cur++;
            }
            return cur > start ? Encoding.Default.GetString(data, start, cur - start) : "";
        }

        private static string CombineLnkParts(string basePath, string suffix)
        {
            string b = (basePath ?? "").Trim();
            string s = (suffix ?? "").Trim();
            if (b.Length == 0)
            {
                return "";
            }
            return s.Length == 0 ? b : (b.TrimEnd('\\') + "\\" + s.TrimStart('\\'));
        }

        private static string ScanEmbeddedExePath(byte[] data)
        {
            string first = "";
            string uni = ScanBytesForExe(data, true);
            if (uni.Length > 0)
            {
                if (ContainsJdpaintKeyword(uni))
                {
                    return uni;
                }
                first = uni;
            }
            string ansi = ScanBytesForExe(data, false);
            if (ansi.Length > 0)
            {
                if (ContainsJdpaintKeyword(ansi))
                {
                    return ansi;
                }
                if (first.Length == 0)
                {
                    first = ansi;
                }
            }
            return first;
        }

        private static string ScanBytesForExe(byte[] data, bool unicode)
        {
            string fallback = "";
            int step = unicode ? 2 : 1;
            int minLen = 8 * step;
            for (int i = 0; i + minLen <= data.Length; i++)
            {
                char c0 = unicode ? (char)(data[i] | (data[i + 1] << 8)) : (char)data[i];
                char c1 = unicode ? (char)(data[i + 2] | (data[i + 3] << 8)) : (char)data[i + 1];
                char c2 = unicode ? (char)(data[i + 4] | (data[i + 5] << 8)) : (char)data[i + 2];
                if (!IsAsciiLetter(c0) || c1 != ':' || c2 != '\\')
                {
                    continue;
                }
                int cur = i;
                while (cur + step <= data.Length && cur - i < 520)
                {
                    if (!unicode)
                    {
                        byte b = data[cur];
                        if (b >= 0x81 && b <= 0xFE && cur + 1 < data.Length)
                        {
                            byte b2 = data[cur + 1];
                            if (b2 >= 0x40 && b2 <= 0xFE && b2 != 0x7F)
                            {
                                cur += 2;
                                continue;
                            }
                        }
                        if (b < 0x20 || b == '"' || b == '<' || b == '>' || b == '|' || b == '?' || b == '*')
                        {
                            break;
                        }
                        cur++;
                    }
                    else
                    {
                        int ch = data[cur] | (data[cur + 1] << 8);
                        if (ch < 0x20 || ch == '"' || ch == '<' || ch == '>' || ch == '|' || ch == '?' || ch == '*')
                        {
                            break;
                        }
                        cur += 2;
                    }
                }
                string text = (unicode ? Encoding.Unicode : Encoding.Default).GetString(data, i, cur - i);
                int exeIdx = text.IndexOf(".exe", StringComparison.OrdinalIgnoreCase);
                if (exeIdx > 2)
                {
                    string hit = text.Substring(0, exeIdx + 4).Trim();
                    if (ContainsJdpaintKeyword(hit))
                    {
                        return hit;
                    }
                    if (fallback.Length == 0)
                    {
                        fallback = hit;
                    }
                }
            }
            return fallback;
        }

        private static bool LooksLikeFile(string path)
        {
            string ext = Path.GetExtension(path);
            if (!string.IsNullOrEmpty(ext))
            {
                for (int i = 0; i < KnownExtensions.Length; i++)
                {
                    if (string.Equals(ext, KnownExtensions[i], StringComparison.OrdinalIgnoreCase))
                    {
                        return true;
                    }
                }
            }
            return File.Exists(path);
        }

        private static string SafeGetDirectoryName(string path)
        {
            try
            {
                return Path.GetDirectoryName(path) ?? "";
            }
            catch (Exception ex)
            {
                Trace.TraceInformation("JdpaintPathDiscovery.SafeGetDirectoryName '" + path + "': " + ex.Message);
                return "";
            }
        }

        private static string SafeGetSpecialFolder(Environment.SpecialFolder folder)
        {
            try
            {
                return Environment.GetFolderPath(folder) ?? "";
            }
            catch (Exception ex)
            {
                Trace.TraceInformation("JdpaintPathDiscovery.SafeGetSpecialFolder: " + ex.Message);
                return "";
            }
        }

        private static void AddExtractedHint(List<string> hints, Dictionary<string, bool> seen, string raw)
        {
            string extracted = ExtractPathFromCommandLine(raw);
            if (extracted.Length > 0)
            {
                AddUniquePath(hints, seen, extracted);
            }
        }

        private static void AddUniquePath(List<string> list, Dictionary<string, bool> seen, string path)
        {
            string norm = NormalizeFullPathSafe(path);
            if (norm.Length == 0 || seen.ContainsKey(norm))
            {
                return;
            }
            seen[norm] = true;
            list.Add(norm);
        }

        private static void AddFileAndVirtualStore(List<string> list, Dictionary<string, bool> seen, string path)
        {
            AddUniquePath(list, seen, MapToVirtualStorePath(path));
            AddUniquePath(list, seen, path);
        }

        private static void TrackRankedCandidate(List<string> ordered, Dictionary<string, int> rankByPath, string path, int rank)
        {
            string norm = NormalizeFullPathSafe(path);
            if (norm.Length == 0)
            {
                return;
            }
            int existing;
            if (rankByPath.TryGetValue(norm, out existing))
            {
                if (rank < existing)
                {
                    rankByPath[norm] = rank;
                }
                return;
            }
            rankByPath[norm] = rank;
            ordered.Add(norm);
        }

        private static List<string> FilterExisting(List<string> candidates)
        {
            List<string> existing = new List<string>();
            for (int i = 0; i < candidates.Count; i++)
            {
                if (File.Exists(candidates[i]))
                {
                    existing.Add(candidates[i]);
                }
            }
            return existing;
        }

        private static SortItem BuildSortItem(int runningRank, int index, string path)
        {
            double mtime = ToolLibraryReader.GetFileMtimeUnix(path);
            int isNotVs = path.ToLowerInvariant().IndexOf("virtualstore", StringComparison.Ordinal) >= 0 ? 0 : 1;
            return new SortItem(runningRank, -mtime, isNotVs, index, path);
        }
    }
}
