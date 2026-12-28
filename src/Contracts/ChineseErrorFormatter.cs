using System;

namespace PureCS.Contracts
{
    /// <summary>
    /// Converts system / COM / IO English exception messages into concise Chinese user-facing messages.
    /// Raw technical details should still be written to background logs for troubleshooting.
    /// Depends only on System (zero UI dependencies), safe for both Engine DLL and Host EXE.
    /// Compatible with C# 2.0 / .NET 2.0.
    /// </summary>
    public static class ChineseErrorFormatter
    {
        public const string GENERIC_SYSTEM_ERROR = "系统操作异常（详细原因已记录至运行日志）";
        public const string ERR_ACAD_NOT_RUNNING = "未检测到运行中的 AutoCAD";
        public const string ERR_ACAD_BUSY = "AutoCAD 当前正忙或有未关闭弹窗，请先在 CAD 中按 Esc 后重试";
        public const string ERR_ACAD_DISCONNECTED = "AutoCAD 连接已断开，请确认软件仍在运行";
        public const string ERR_ACCESS_DENIED = "文件被占用或没有写入权限";
        public const string ERR_FILE_IN_USE = "文件正被其他程序（如 AutoCAD）占用，请先关闭后重试";
        public const string ERR_FILE_NOT_FOUND = "未找到指定文件，请确认路径是否存在";
        public const string ERR_DIR_NOT_FOUND = "未找到指定文件夹，请确认路径是否存在";
        public const string ERR_TIMEOUT = "操作超时，请确认 AutoCAD 状态后重试";
        public const string ERR_DISK_FULL = "磁盘空间不足，无法写入文件";

        public static string Format(string prefix, Exception ex)
        {
            if (ex == null)
            {
                return FormatMessage(prefix, "");
            }
            System.Runtime.InteropServices.COMException comEx = ex as System.Runtime.InteropServices.COMException;
            if (comEx != null)
            {
                return FormatWithHResult(prefix, comEx.ErrorCode, comEx.Message);
            }
            if (ex is UnauthorizedAccessException)
            {
                return JoinPrefix(prefix, ERR_ACCESS_DENIED);
            }
            if (ex is TimeoutException)
            {
                return JoinPrefix(prefix, ERR_TIMEOUT);
            }
            return FormatMessage(prefix, ex.Message);
        }

        public static string FormatWithHResult(string prefix, int hresult, string rawMessage)
        {
            string mapped = MapKnownHResult(hresult);
            if (mapped != null)
            {
                return JoinPrefix(prefix, mapped);
            }
            return FormatMessage(prefix, rawMessage);
        }

        public static string FormatMessage(string prefix, string rawMessage)
        {
            string cleanPrefix = prefix ?? "";
            string msg = (rawMessage ?? "").Trim();
            if (msg.Length == 0)
            {
                return JoinPrefix(cleanPrefix, GENERIC_SYSTEM_ERROR);
            }

            // Check well-known COM/system English error signatures first (even if wrapped with a short Chinese label).
            string mapped = MapKnownEnglishSignature(msg);
            if (mapped != null)
            {
                return JoinPrefix(cleanPrefix, mapped);
            }

            // Preserve messages that already contain Chinese characters (avoid duplicate prefixes).
            if (ContainsChinese(msg))
            {
                if (cleanPrefix.Length > 0 && msg.StartsWith(cleanPrefix, StringComparison.Ordinal))
                {
                    return msg;
                }
                return cleanPrefix + msg;
            }

            return JoinPrefix(cleanPrefix, GENERIC_SYSTEM_ERROR);
        }

        public static bool ContainsChinese(string text)
        {
            if (string.IsNullOrEmpty(text))
            {
                return false;
            }
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch >= '\u4e00' && ch <= '\u9fff')
                {
                    return true;
                }
            }
            return false;
        }

        private static string MapKnownHResult(int hresult)
        {
            // MK_E_UNAVAILABLE (0x800401E3)
            if (hresult == unchecked((int)0x800401E3))
            {
                return ERR_ACAD_NOT_RUNNING;
            }
            // RPC_E_CALL_REJECTED (0x80010001) / RPC_E_SERVERCALL_RETRYLATER (0x8001010A)
            if (hresult == unchecked((int)0x80010001) ||
                hresult == unchecked((int)0x8001010A))
            {
                return ERR_ACAD_BUSY;
            }
            // RPC_S_SERVER_UNAVAILABLE (0x800706BA) / RPC_E_DISCONNECTED (0x80010108) / CO_E_OBJNOTCONNECTED (0x800401FD)
            if (hresult == unchecked((int)0x800706BA) ||
                hresult == unchecked((int)0x80010108) ||
                hresult == unchecked((int)0x800401FD))
            {
                return ERR_ACAD_DISCONNECTED;
            }
            return null;
        }

        private static string MapKnownEnglishSignature(string msg)
        {
            string lower = msg.ToLowerInvariant();
            if (lower.IndexOf("0x800401e3", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("mk_e_unavailable", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("operation unavailable", StringComparison.Ordinal) >= 0)
            {
                return ERR_ACAD_NOT_RUNNING;
            }
            if (lower.IndexOf("0x80010001", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("rpc_e_call_rejected", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("call was rejected by callee", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("0x8001010a", StringComparison.Ordinal) >= 0)
            {
                return ERR_ACAD_BUSY;
            }
            if (lower.IndexOf("0x800706ba", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("rpc server is unavailable", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("0x80010108", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("object invoked has disconnected", StringComparison.Ordinal) >= 0)
            {
                return ERR_ACAD_DISCONNECTED;
            }
            if (lower.IndexOf("being used by another process", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("sharing violation", StringComparison.Ordinal) >= 0)
            {
                return ERR_FILE_IN_USE;
            }
            if (lower.IndexOf("access to the path", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("unauthorizedaccess", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("access is denied", StringComparison.Ordinal) >= 0)
            {
                return ERR_ACCESS_DENIED;
            }
            if (lower.IndexOf("could not find file", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("file not found", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("cannot find the file specified", StringComparison.Ordinal) >= 0)
            {
                return ERR_FILE_NOT_FOUND;
            }
            if (lower.IndexOf("could not find a part of the path", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("directory not found", StringComparison.Ordinal) >= 0)
            {
                return ERR_DIR_NOT_FOUND;
            }
            if (lower.IndexOf("there is not enough space on the disk", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("disk full", StringComparison.Ordinal) >= 0)
            {
                return ERR_DISK_FULL;
            }
            if (lower.IndexOf("timed out", StringComparison.Ordinal) >= 0 ||
                lower.IndexOf("timeout", StringComparison.Ordinal) >= 0)
            {
                return ERR_TIMEOUT;
            }
            return null;
        }

        private static string JoinPrefix(string prefix, string body)
        {
            string p = prefix ?? "";
            if (p.Length == 0)
            {
                return body;
            }
            if (body.StartsWith(p, StringComparison.Ordinal))
            {
                return body;
            }
            return p + body;
        }
    }
}
