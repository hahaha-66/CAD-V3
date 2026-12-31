using System;
using System.IO;

namespace PureCS.Contracts
{
    /// <summary>
    /// Single source of truth for V3.0 PureCS version constants.
    /// </summary>
    public static class VersionInfo
    {
        // V2 src/version.py:3
        public const string VERSION = "V3.0.5";

        // V2 src/version.py:4
        public const string PRODUCT_VERSION = "3.0.5";

        // V2 src/version.py:5
        public const string EXECUTABLE_VERSION = "3.0.5.0";

        public static string ResolveChannelLabelFromPath(string executablePath)
        {
            if (string.IsNullOrEmpty(executablePath))
            {
                return string.Empty;
            }
            string fileName = Path.GetFileNameWithoutExtension(executablePath);
            if (string.IsNullOrEmpty(fileName))
            {
                return string.Empty;
            }
            if (fileName.IndexOf("\u6B63\u5F0F\u7248", StringComparison.Ordinal) >= 0)
            {
                return "\u6B63\u5F0F\u7248";
            }
            if (fileName.IndexOf("\u6D4B\u8BD5\u7248", StringComparison.Ordinal) >= 0)
            {
                return "\u6D4B\u8BD5\u7248";
            }
            return string.Empty;
        }

        public static string FormatDisplayTitle(string executablePath)
        {
            string channel = ResolveChannelLabelFromPath(executablePath);
            string baseTitle = "CAD\u63D2\u4EF6 " + VERSION;
            return string.IsNullOrEmpty(channel) ? baseTitle : (baseTitle + " " + channel);
        }
    }
}
