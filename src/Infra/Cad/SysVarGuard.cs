using System;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;

namespace PureCS.Infra.Cad
{
    /// <summary>
    /// Saves and unconditionally restores AutoCAD runtime variables in Dispose.
    /// AutoCAD 2007 uses REGENMODE; REGENAUTO is never written directly.
    /// </summary>
    public sealed class SysVarGuard : IDisposable
    {
        private static readonly string[] VariableNames = new string[]
        {
            "OSMODE",
            "CMDECHO",
            "HIGHLIGHT",
            "CLAYER",
            "PEDITACCEPT",
            "DIMZIN",
            "REGENMODE",
            "FILEDIA"
        };

        private readonly object[] _savedValues;
        private readonly bool[] _saved;
        private bool _disposed;

        // V2 Source: src/autobh_lisp.py:229-260 (BH_LSP)
        public SysVarGuard()
        {
            _savedValues = new object[VariableNames.Length];
            _saved = new bool[VariableNames.Length];
            for (int index = 0; index < VariableNames.Length; index++)
            {
                string name = VariableNames[index];
                try
                {
                    _savedValues[index] =
                        Application.GetSystemVariable(name);
                    _saved[index] = true;
                }
                catch (Exception ex)
                {
                    _saved[index] = false;
                    PluginLog.Warn(
                        "Unable to save system variable " + name +
                        ": " + ex.Message);
                }
            }
        }

        // V2 Source: src/autobh_lisp.py:605-608 (BH_LSP)
        public static void SetWorkingValue(string name, object value)
        {
            try
            {
                Application.SetSystemVariable(name, value);
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "Unable to set system variable " + name +
                    ": " + ex.Message);
            }
        }

        // V2 Source: src/autobh_lisp.py:236-240 (BH_LSP)
        public static int GetInteger(string name, int fallback)
        {
            try
            {
                object value = Application.GetSystemVariable(name);
                if (value == null)
                {
                    return fallback;
                }
                return Convert.ToInt32(value, CultureInfo.InvariantCulture);
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "Unable to read system variable " + name +
                    ": " + ex.Message);
                return fallback;
            }
        }

        // V2 Source: src/autobh_lisp.py:764-773 (BH_LSP)
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }
            _disposed = true;

            for (int index = VariableNames.Length - 1; index >= 0; index--)
            {
                if (!_saved[index])
                {
                    continue;
                }
                string name = VariableNames[index];
                try
                {
                    Application.SetSystemVariable(
                        name,
                        _savedValues[index]);
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "Unable to restore system variable " + name +
                        ": " + ex.Message);
                }
            }
        }
    }
}
