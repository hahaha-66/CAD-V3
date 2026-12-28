using System;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;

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
                    object savedValue = Application.GetSystemVariable(name);
                    if (savedValue != null)
                    {
                        _savedValues[index] = savedValue;
                        _saved[index] = true;
                    }
                    else
                    {
                        _saved[index] = false;
                        PluginLog.Warn(
                            "System variable " + name +
                            " returned null; skipping restore.");
                    }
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
            string actualName = name;
            if (string.Equals(name, "REGENAUTO", StringComparison.OrdinalIgnoreCase))
            {
                actualName = "REGENMODE";
                PluginLog.Warn(
                    "Mapped legacy system variable REGENAUTO to REGENMODE " +
                    "for AutoCAD 2007 compatibility.");
            }
            try
            {
                Application.SetSystemVariable(actualName, value);
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "Unable to set system variable " + actualName +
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
                object restoreValue = _savedValues[index];
                if (string.Equals(name, "CLAYER", StringComparison.OrdinalIgnoreCase))
                {
                    string requestedLayer = restoreValue as string;
                    if (requestedLayer != null)
                    {
                        restoreValue = ResolveSafeRestoreLayer(requestedLayer);
                    }
                }
                try
                {
                    Application.SetSystemVariable(
                        name,
                        restoreValue);
                }
                catch (Exception ex)
                {
                    PluginLog.Warn(
                        "Unable to restore system variable " + name +
                        ": " + ex.Message);
                }
            }
        }

        // V2 Source: src/impurity_cleanup_cad_lisp_apply.py:424-441 (post-task CLAYER safety)
        private static string ResolveSafeRestoreLayer(string requestedLayer)
        {
            if (string.IsNullOrEmpty(requestedLayer))
            {
                return requestedLayer;
            }
            string result = requestedLayer;
            try
            {
                Document doc = Application.DocumentManager.MdiActiveDocument;
                if (doc == null || doc.Database == null)
                {
                    return result;
                }
                Database db = doc.Database;
                using (Transaction tr = db.TransactionManager.StartTransaction())
                {
                    LayerTable lt = (LayerTable)tr.GetObject(
                        db.LayerTableId,
                        OpenMode.ForRead);
                    if (lt.Has(requestedLayer))
                    {
                        LayerTableRecord ltr = (LayerTableRecord)tr.GetObject(
                            lt[requestedLayer],
                            OpenMode.ForRead);
                        if (ltr.IsLocked || ltr.IsFrozen || ltr.IsOff)
                        {
                            result = "0";
                            PluginLog.Info(
                                "SysVarGuard: saved CLAYER '" + requestedLayer +
                                "' is locked/frozen/off; restoring CLAYER to '0'.");
                        }
                    }
                    tr.Commit();
                }
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    "SysVarGuard: unable to verify saved CLAYER '" +
                    requestedLayer + "' state: " + ex.Message);
            }
            return result;
        }
    }
}
