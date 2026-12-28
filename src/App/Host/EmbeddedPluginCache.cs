using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;

namespace PureCS.Host
{
    internal static class EmbeddedPluginCache
    {
        internal const string ResourceName = "PureCS.Engine.dll";
        internal const string EngineFileName = "PureCS.Engine.dll";

        internal static string EnsureExtracted()
        {
            byte[] embedded = ReadEmbeddedEngine();
            string embeddedHash = ComputeSha256(embedded);
            if (!string.Equals(embeddedHash, EmbeddedPluginHash.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Embedded engine SHA256 does not match the generated build hash.");
            }

            string cacheDir = GetCacheDir();
            Directory.CreateDirectory(cacheDir);
            string target = Path.Combine(cacheDir, EngineFileName);

            if (File.Exists(target) &&
                string.Equals(ComputeFileSha256(target), embeddedHash, StringComparison.OrdinalIgnoreCase))
            {
                EnsureReadOnly(target);
                return target;
            }

            string temp = Path.Combine(
                cacheDir,
                EngineFileName + "." + Guid.NewGuid().ToString("N") + ".tmp"
            );
            File.WriteAllBytes(temp, embedded);
            string tempHash = ComputeFileSha256(temp);
            if (!string.Equals(tempHash, embeddedHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("Extracted engine SHA256 verification failed.");
            }
            EnsureReadOnly(temp);

            if (File.Exists(target))
            {
                try
                {
                    FileAttributes attributes = File.GetAttributes(target);
                    if ((attributes & FileAttributes.ReadOnly) != 0)
                    {
                        File.SetAttributes(target, attributes & ~FileAttributes.ReadOnly);
                    }
                    File.Delete(target);
                }
                catch (IOException ex)
                {
                    TryDeleteTempFile(temp);
                    throw new InvalidOperationException(
                        "检测到 AutoCAD 正在使用旧版插件引擎文件，请先保存图纸并重启一次 AutoCAD 2007 后再运行新版插件。",
                        ex
                    );
                }
                catch (UnauthorizedAccessException ex)
                {
                    TryDeleteTempFile(temp);
                    throw new InvalidOperationException(
                        "无法更新插件引擎文件（通常是因为 AutoCAD 正在运行并占用旧版引擎），请先保存图纸并关闭 AutoCAD 后重试。",
                        ex
                    );
                }
            }

            File.Move(temp, target);
            string finalHash = ComputeFileSha256(target);
            if (!string.Equals(finalHash, embeddedHash, StringComparison.OrdinalIgnoreCase))
            {
                throw new IOException("Final engine SHA256 verification failed.");
            }
            EnsureReadOnly(target);
            return target;
        }

        internal static string ComputeFileSha256(string path)
        {
            using (FileStream stream = File.OpenRead(path))
            {
                using (SHA256 sha = SHA256.Create())
                {
                    return ToHex(sha.ComputeHash(stream));
                }
            }
        }

        internal static bool IsReadOnly(string path)
        {
            return (File.GetAttributes(path) & FileAttributes.ReadOnly) != 0;
        }

        private static string GetCacheDir()
        {
            string baseDir = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (baseDir == null || baseDir.Length == 0)
            {
                baseDir = Path.GetTempPath();
            }
            return Path.Combine(Path.Combine(baseDir, "AutoCutCADPlugin"), "bin");
        }

        private static byte[] ReadEmbeddedEngine()
        {
            Assembly assembly = Assembly.GetExecutingAssembly();
            using (Stream stream = assembly.GetManifestResourceStream(ResourceName))
            {
                if (stream == null)
                {
                    throw new InvalidOperationException(
                        "Embedded resource not found: " + ResourceName
                    );
                }
                using (MemoryStream memory = new MemoryStream())
                {
                    byte[] buffer = new byte[8192];
                    int read;
                    while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        memory.Write(buffer, 0, read);
                    }
                    return memory.ToArray();
                }
            }
        }

        private static string ComputeSha256(byte[] data)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return ToHex(sha.ComputeHash(data));
            }
        }

        private static string ToHex(byte[] hash)
        {
            return BitConverter.ToString(hash).Replace("-", "").ToUpperInvariant();
        }

        private static void EnsureReadOnly(string path)
        {
            FileAttributes attributes = File.GetAttributes(path);
            if ((attributes & FileAttributes.ReadOnly) == 0)
            {
                File.SetAttributes(path, attributes | FileAttributes.ReadOnly);
            }
        }

        private static void TryDeleteTempFile(string path)
        {
            if (string.IsNullOrEmpty(path) || !File.Exists(path))
            {
                return;
            }
            try
            {
                FileAttributes attributes = File.GetAttributes(path);
                if ((attributes & FileAttributes.ReadOnly) != 0)
                {
                    File.SetAttributes(path, attributes & ~FileAttributes.ReadOnly);
                }
                File.Delete(path);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Trace.TraceWarning("Cleanup temp engine file failed: " + ex.Message);
            }
        }
    }
}
