using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace PureCS.Ui
{
    /// <summary>
    /// Extracts and caches the application icon embedded in the host executable,
    /// applying it safely to top-level WinForms windows for titlebar and taskbar consistency.
    /// Compatible with Windows XP SP3 and C# 2.0 / .NET 2.0.
    /// </summary>
    public static class AppIconHelper
    {
        private static readonly object SyncLock = new object();
        private static bool _loaded;
        private static Icon _cachedIcon;

        public static Icon GetAppIcon()
        {
            lock (SyncLock)
            {
                if (_loaded)
                {
                    return _cachedIcon;
                }
                _loaded = true;

                try
                {
                    string exePath = Application.ExecutablePath;
                    if (!string.IsNullOrEmpty(exePath) && File.Exists(exePath))
                    {
                        _cachedIcon = Icon.ExtractAssociatedIcon(exePath);
                    }
                    else
                    {
                        Trace.TraceWarning("AppIconHelper: ExecutablePath missing or not found: " + (exePath ?? ""));
                    }
                }
                catch (ArgumentException ex)
                {
                    Trace.TraceWarning("AppIconHelper: Invalid executable path: " + ex.Message);
                }
                catch (FileNotFoundException ex)
                {
                    Trace.TraceWarning("AppIconHelper: Executable not found: " + ex.Message);
                }
                catch (UnauthorizedAccessException ex)
                {
                    Trace.TraceWarning("AppIconHelper: Access denied extracting icon: " + ex.Message);
                }
                catch (IOException ex)
                {
                    Trace.TraceWarning("AppIconHelper: IO error extracting icon: " + ex.Message);
                }
                catch (ExternalException ex)
                {
                    Trace.TraceWarning("AppIconHelper: Win32/GDI error extracting icon: " + ex.Message);
                }

                return _cachedIcon;
            }
        }

        public static void Apply(Form form)
        {
            if (form == null || form.IsDisposed)
            {
                return;
            }

            Icon icon = GetAppIcon();
            if (icon == null)
            {
                return;
            }

            try
            {
                form.Icon = icon;
            }
            catch (ObjectDisposedException ex)
            {
                Trace.TraceInformation("AppIconHelper: Skipped disposed form: " + ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                Trace.TraceWarning("AppIconHelper: Failed to assign form icon: " + ex.Message);
            }
        }
    }
}
