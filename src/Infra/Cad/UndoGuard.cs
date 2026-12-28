using System;

namespace PureCS.Infra.Cad
{
    /// <summary>
    /// Reentrant single-step undo guard. Nested scopes reuse the outermost
    /// UNDO Begin/End pair so one U command reverts the complete task.
    /// </summary>
    public sealed class UndoGuard : IDisposable
    {
        private static readonly object SyncRoot = new object();
        private static int _depth;
        private static bool _groupOpen;

        private bool _ownsOutermost;
        private bool _disposed;

        private UndoGuard(bool ownsOutermost)
        {
            _ownsOutermost = ownsOutermost;
        }

        // V2 Source: src/cad_runtime.py:103-147 (undo_group)
        public static UndoGuard Begin()
        {
            lock (SyncRoot)
            {
                if (_depth > 0)
                {
                    _depth++;
                    return new UndoGuard(false);
                }

                _depth = 1;
                try
                {
                    AcadNativeCmd.DrainCommandActive(3);
                    int result = AcadNativeCmd.UndoBegin();
                    _groupOpen = result == AcadNativeCmd.RTNORM;
                    if (!_groupOpen)
                    {
                        PluginLog.Warn(
                            "Unable to open AutoCAD undo group; " +
                            "operation continues without a new undo boundary.");
                    }
                    return new UndoGuard(true);
                }
                catch
                {
                    _groupOpen = false;
                    _depth = Math.Max(0, _depth - 1);
                    throw;
                }
            }
        }

        public static int CurrentDepth
        {
            get
            {
                lock (SyncRoot)
                {
                    return _depth;
                }
            }
        }

        // V2 Source: src/cad_runtime.py:128-147 (undo_group)
        public void Dispose()
        {
            lock (SyncRoot)
            {
                if (_disposed)
                {
                    return;
                }
                _disposed = true;

                if (!_ownsOutermost)
                {
                    _depth = Math.Max(0, _depth - 1);
                    return;
                }

                try
                {
                    if (_groupOpen)
                    {
                        AcadNativeCmd.DrainCommandActive(5);
                        int result = AcadNativeCmd.UndoEnd();
                        if (result != AcadNativeCmd.RTNORM)
                        {
                            PluginLog.Warn(
                                "AutoCAD undo group end returned " +
                                result.ToString() + "; retrying once.");
                            AcadNativeCmd.DrainCommandActive(5);
                            int retryResult = AcadNativeCmd.UndoEnd();
                            if (retryResult != AcadNativeCmd.RTNORM)
                            {
                                PluginLog.Error(
                                    "AutoCAD undo group could not be closed; " +
                                    "retry returned " + retryResult.ToString() + ".");
                            }
                        }
                    }
                }
                finally
                {
                    _groupOpen = false;
                    _depth = 0;
                }
            }
        }
    }
}
