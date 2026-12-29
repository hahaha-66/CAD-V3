using System;
using Autodesk.AutoCAD.DatabaseServices;
using PureCS.Infra.Cad;

namespace PureCS.Tasks.Common
{
    public delegate void CadReadBody(Transaction tr);
    public delegate void CadWriteBody(Transaction tr, SysVarGuard sysVars);

    /// <summary>
    /// Execution options for CadTaskRunner.ExecuteWrite.
    /// Defaults suppress command echo, highlighting, and auto-regen
    /// for fast, predictable AutoCAD 2007 batch execution.
    /// </summary>
    public sealed class CadWriteOptions
    {
        public bool SetPeditAccept;
        public bool DisassociateDimensions;
        public string CleanLayer;
        public string LogPrefix;
        public bool LogRestoredDimCount;
        public bool SwitchToWorldUcs;
        public bool SuppressHighlight;
        public bool SetCmdEchoZero;
        public bool SetRegenModeZero;
        public bool SetDimZinZero;

        public CadWriteOptions()
        {
            SuppressHighlight = true;
            SetCmdEchoZero = true;
            SetRegenModeZero = true;
            LogPrefix = "CadTaskRunner";
        }
    }

    /// <summary>
    /// Unified read/write transaction execution shell for CAD task cards.
    /// Enforces UndoGuard -> SysVarGuard -> optional DimAssoc/UCS setup ->
    /// Transaction -> Commit/Abort order with unconditional restoration.
    /// </summary>
    public static class CadTaskRunner
    {
        public static void ExecuteRead(Database db, CadReadBody body)
        {
            if (db == null)
            {
                throw new ArgumentNullException("db");
            }
            if (body == null)
            {
                throw new ArgumentNullException("body");
            }

            using (Transaction tr = db.TransactionManager.StartTransaction())
            {
                try
                {
                    body(tr);
                    tr.Commit();
                }
                catch
                {
                    TryAbortTransaction(tr, "CadTaskRunner");
                    throw;
                }
            }
        }

        public static void ExecuteWrite(
            Database db,
            CadWriteOptions options,
            CadWriteBody body)
        {
            if (db == null)
            {
                throw new ArgumentNullException("db");
            }
            if (body == null)
            {
                throw new ArgumentNullException("body");
            }

            CadWriteOptions opts = options ?? new CadWriteOptions();
            string tag = string.IsNullOrEmpty(opts.LogPrefix)
                ? "CadTaskRunner"
                : opts.LogPrefix;

            using (UndoGuard undoGuard = UndoGuard.Begin())
            {
                using (SysVarGuard sysVars = new SysVarGuard())
                {
                    if (opts.SetCmdEchoZero)
                    {
                        SysVarGuard.SetWorkingValue("CMDECHO", 0);
                    }
                    if (opts.SuppressHighlight)
                    {
                        SysVarGuard.SetWorkingValue("HIGHLIGHT", 0);
                    }
                    if (opts.SetRegenModeZero)
                    {
                        SysVarGuard.SetWorkingValue("REGENMODE", 0);
                    }
                    if (opts.SetPeditAccept)
                    {
                        SysVarGuard.SetWorkingValue("PEDITACCEPT", 1);
                    }
                    if (opts.SetDimZinZero)
                    {
                        SysVarGuard.SetWorkingValue("DIMZIN", 0);
                    }

                    if (opts.DisassociateDimensions)
                    {
                        int dimLocked;
                        int dimDisassoc;
                        DimAssocProtector.DisassociateVisibleDimensions(
                            db,
                            opts.CleanLayer,
                            tag,
                            opts.LogRestoredDimCount,
                            out dimLocked,
                            out dimDisassoc);
                    }

                    bool ucsChanged = false;
                    try
                    {
                        if (opts.SwitchToWorldUcs)
                        {
                            int worldUcs = SysVarGuard.GetInteger("WORLDUCS", 1);
                            if (worldUcs == 0)
                            {
                                int ucsResult = AcadNativeCmd.UcsWorld();
                                ucsChanged = (ucsResult == AcadNativeCmd.RTNORM);
                                if (!ucsChanged)
                                {
                                    PluginLog.Warn(
                                        tag + ": _.UCS _W did not complete.");
                                }
                            }
                        }

                        using (Transaction tr = db.TransactionManager.StartTransaction())
                        {
                            try
                            {
                                body(tr, sysVars);
                                tr.Commit();
                            }
                            catch
                            {
                                TryAbortTransaction(tr, tag);
                                throw;
                            }
                        }
                    }
                    finally
                    {
                        if (ucsChanged)
                        {
                            int restoreResult = AcadNativeCmd.UcsPrevious();
                            if (restoreResult != AcadNativeCmd.RTNORM)
                            {
                                PluginLog.Warn(
                                    tag + ": _.UCS _P did not restore the original UCS.");
                            }
                        }
                    }
                }
            }
        }

        private static void TryAbortTransaction(Transaction tr, string logTag)
        {
            if (tr == null)
            {
                return;
            }
            try
            {
                tr.Abort();
            }
            catch (Exception ex)
            {
                PluginLog.Warn(
                    logTag + ": transaction abort failed: " + ex.Message);
            }
        }
    }
}
