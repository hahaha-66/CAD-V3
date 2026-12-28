using System;
using System.Globalization;
using System.Runtime.InteropServices;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Runtime;

namespace PureCS.Infra.Cad
{
    /// <summary>
    /// Synchronous wrapper around AutoCAD 2007's acedCmd entry point.
    /// No open managed transaction may be held while invoking these methods.
    /// </summary>
    public static class AcadNativeCmd
    {
        public const int RTNORM = 5100;
        public const int RTCAN = 5101;
        public const int RTERROR = 5102;

        [StructLayout(LayoutKind.Sequential)]
        public struct AdsName
        {
            public IntPtr First;
            public IntPtr Second;
        }

        [DllImport(
            "acad.exe",
            CallingConvention = CallingConvention.Cdecl,
            EntryPoint = "acedCmd")]
        private static extern int NativeAcedCmd(IntPtr resultBuffer);

        [DllImport(
            "acad.exe",
            CallingConvention = CallingConvention.Cdecl,
            EntryPoint = "acedSSFree")]
        private static extern int NativeAcedSsFree(ref AdsName name);

        // V2 Source: src/autobh_lisp.py:597-603 (bh:protect-assoc-dims)
        public static int FreeAdsName(AdsName name)
        {
            int result = NativeAcedSsFree(ref name);
            if (result != RTNORM)
            {
                PluginLog.Warn(
                    "acedSSFree returned " +
                    result.ToString(CultureInfo.InvariantCulture) + ".");
            }
            return result;
        }

        // V2 Source: src/autobh_lisp.py:248-260 (*error*)
        public static int RunText(params string[] tokens)
        {
            string[] safeTokens = tokens ?? new string[0];
            TypedValue[] values = new TypedValue[safeTokens.Length];
            for (int index = 0; index < safeTokens.Length; index++)
            {
                values[index] = new TypedValue(
                    (int)LispDataType.Text,
                    safeTokens[index] ?? "");
            }
            return Run(values);
        }

        // V2 Source: src/autobh_lisp.py:600-603 (bh:protect-assoc-dims)
        public static int Run(TypedValue[] values)
        {
            if (values == null)
            {
                throw new ArgumentNullException("values");
            }

            int result;
            using (ResultBuffer buffer = new ResultBuffer(values))
            {
                result = NativeAcedCmd(buffer.UnmanagedObject);
            }
            if (result != RTNORM && result != RTCAN)
            {
                PluginLog.Warn(
                    "acedCmd returned " +
                    result.ToString(CultureInfo.InvariantCulture) + ".");
            }
            return result;
        }

        // V2 Source: src/autobh_lisp.py:597-603 (bh:protect-assoc-dims)
        public static int DimDisassociate(SelectionSet selectionSet)
        {
            if (selectionSet == null)
            {
                throw new ArgumentNullException("selectionSet");
            }
            TypedValue[] values = new TypedValue[]
            {
                new TypedValue((int)LispDataType.Text, "_.DIMDISASSOCIATE"),
                new TypedValue((int)LispDataType.SelectionSet, selectionSet),
                new TypedValue((int)LispDataType.Text, "")
            };
            int result = Run(values);
            if (result != RTNORM)
            {
                PluginLog.Warn(
                    "_.DIMDISASSOCIATE did not complete normally: " +
                    result.ToString(CultureInfo.InvariantCulture) + ".");
            }
            return result;
        }

        // V2 Source: src/autobh_lisp.py:682-683 (BH_LSP)
        public static int PeditJoin(SelectionSet selectionSet, double fuzz)
        {
            if (selectionSet == null)
            {
                throw new ArgumentNullException("selectionSet");
            }
            TypedValue[] values = new TypedValue[]
            {
                new TypedValue((int)LispDataType.Text, "_.PEDIT"),
                new TypedValue((int)LispDataType.Text, "_M"),
                new TypedValue((int)LispDataType.SelectionSet, selectionSet),
                new TypedValue((int)LispDataType.Text, ""),
                new TypedValue((int)LispDataType.Text, "_J"),
                new TypedValue((int)LispDataType.Double, fuzz),
                new TypedValue((int)LispDataType.Text, "")
            };
            int result = Run(values);
            if (result != RTNORM)
            {
                PluginLog.Warn(
                    "_.PEDIT merge/join fuzz=" +
                    fuzz.ToString("0.####", CultureInfo.InvariantCulture) +
                    " returned " +
                    result.ToString(CultureInfo.InvariantCulture) + ".");
            }
            return result;
        }

        // V2 Source: src/autobh_lisp.py:647-650 (BH_LSP)
        public static int UcsWorld()
        {
            return RunText("_.UCS", "_W");
        }

        // V2 Source: src/autobh_lisp.py:764-767 (BH_LSP)
        public static int UcsPrevious()
        {
            return RunText("_.UCS", "_P");
        }

        // V2 Source: src/autobh_lisp.py:609-611 (BH_LSP)
        public static int UndoBegin()
        {
            return RunText("_.UNDO", "_BE");
        }

        // V2 Source: src/autobh_lisp.py:768-769 (BH_LSP)
        public static int UndoEnd()
        {
            return RunText("_.UNDO", "_E");
        }

        // V2 Source: src/autobh_lisp.py:248-260 (*error*)
        public static int CancelActiveCommand()
        {
            int result = NativeAcedCmd(IntPtr.Zero);
            if (result != RTNORM && result != RTCAN)
            {
                PluginLog.Warn(
                    "acedCmd(NULL) cancel returned " +
                    result.ToString(CultureInfo.InvariantCulture) + ".");
            }
            return result;
        }

        // V2 Source: src/autobh_lisp.py:600-603 (bh:protect-assoc-dims)
        public static int DrainCommandActive(int maxAttempts)
        {
            int attempts = Math.Max(0, maxAttempts);
            for (int index = 0; index < attempts; index++)
            {
                int active = GetCommandActive();
                // Bits 1 (command), 4 (script), 32 (LISP), and 64 (ARX) mark
                // active host execution contexts rather than stuck nested
                // prompts (2/8/16). Feeding empty tokens while only host bits
                // are set repeats the previous command.
                if ((active & ~(1 | 4 | 32 | 64)) == 0)
                {
                    return active;
                }
                RunText("");
            }
            return GetCommandActive();
        }

        // V2 Source: src/autobh_lisp.py:251-253 (*error*)
        public static int GetCommandActive()
        {
            try
            {
                object value = Application.GetSystemVariable("CMDACTIVE");
                if (value == null)
                {
                    return 0;
                }
                return Convert.ToInt32(value, CultureInfo.InvariantCulture);
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Unable to read CMDACTIVE: " + ex.Message);
                return 0;
            }
        }

        // V2 Source: src/autobh_lisp.py:599-600 (bh:protect-assoc-dims)
        public static void ClearPickFirst()
        {
            try
            {
                Document document =
                    Application.DocumentManager.MdiActiveDocument;
                if (document != null && document.Editor != null)
                {
                    document.Editor.SetImpliedSelection(new ObjectId[0]);
                }
            }
            catch (System.Exception ex)
            {
                PluginLog.Warn(
                    "Unable to clear PICKFIRST selection: " + ex.Message);
            }
        }

        // V2 Source: src/autobh_lisp.py:600 (bh:protect-assoc-dims)
        public static SelectionSet CreateSelectionSet(ObjectId[] objectIds)
        {
            if (objectIds == null || objectIds.Length == 0)
            {
                return null;
            }
            return SelectionSet.FromObjectIds(objectIds);
        }
    }
}
