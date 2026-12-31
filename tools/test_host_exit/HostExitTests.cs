using System;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Threading;
using PureCS.App.Host;
using PureCS.Host;
using PureCS.Jdpaint;

namespace PureCS.Tests.HostExit
{
    internal static class HostExitTests
    {
        private sealed class StaProbeHelper
        {
            public readonly ManualResetEvent FirstEntered = new ManualResetEvent(false);
            public readonly ManualResetEvent ReleaseFirst = new ManualResetEvent(false);
            public readonly ManualResetEvent SecondReturned = new ManualResetEvent(false);
            public int SecondRanFlag;
            public string FirstError = string.Empty;
            public string SecondError = string.Empty;

            public void RunFirst()
            {
                FirstEntered.Set();
                ReleaseFirst.WaitOne(5000, false);
            }

            public void RunSecond()
            {
                Interlocked.Exchange(ref SecondRanFlag, 1);
            }

            public void Close()
            {
                FirstEntered.Close();
                ReleaseFirst.Close();
                SecondReturned.Close();
            }
        }

        private sealed class AbBaProbeHelper
        {
            public readonly ManualResetEvent Ready = new ManualResetEvent(false);
            public HotkeyErrorCallback OnError;
            public int CallbackDone;
            public string ErrorMessage = string.Empty;

            public void Run()
            {
                try
                {
                    Ready.Set();
                    Thread.Sleep(50);
                    if (OnError != null)
                    {
                        OnError(false, "probe");
                    }
                    Interlocked.Exchange(ref CallbackDone, 1);
                }
                catch (Exception ex)
                {
                    ErrorMessage = ex.Message;
                }
            }
        }

        private static int _passed;
        private static int _failed;

        private static void Record(string testName, bool ok, string detail)
        {
            if (ok)
            {
                _passed++;
                Console.WriteLine("[PASS] " + testName + " - " + detail);
            }
            else
            {
                _failed++;
                Console.WriteLine("[FAIL] " + testName + " - " + detail);
            }
        }

        private static bool AlwaysFalse()
        {
            return false;
        }

        private static void NoOpHotkey()
        {
        }

        private static void PostQuitSafe(uint threadId)
        {
            if (threadId == 0U)
            {
                return;
            }
            try
            {
                Win32Defs.PostThreadMessageW(threadId, Win32Defs.WM_QUIT, UIntPtr.Zero, IntPtr.Zero);
            }
            catch (Exception ex)
            {
                Console.WriteLine("[WARN] PostThreadMessageW cleanup failed: " + ex.Message);
            }
        }

        private static void Test1_StartPointClickMonitor_Stop_NoLockDeadlock()
        {
            const string name = "StartPointClickMonitor_Stop_NoLockDeadlock";
            StartPointClickMonitor monitor = null;
            uint origTid = 0U;
            Thread workerThread = null;
            try
            {
                monitor = new StartPointClickMonitor(null, AlwaysFalse, AlwaysFalse, null);
                StartpointMonitorStartResult res = monitor.Start("F8");
                if (!res.Ok)
                {
                    Record(name, false, "Start(\"F8\") failed: " + res.Message);
                    return;
                }

                FieldInfo tidField = typeof(StartPointClickMonitor).GetField("_threadId", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo threadField = typeof(StartPointClickMonitor).GetField("_thread", BindingFlags.NonPublic | BindingFlags.Instance);
                if (tidField != null)
                {
                    origTid = (uint)tidField.GetValue(monitor);
                }
                if (threadField != null)
                {
                    workerThread = threadField.GetValue(monitor) as Thread;
                }

                Stopwatch sw = Stopwatch.StartNew();
                monitor.Stop();
                sw.Stop();
                long elapsedMs = sw.ElapsedMilliseconds;
                bool runningAfter = monitor.Running;
                bool aliveAfter = (workerThread != null && workerThread.IsAlive);

                bool ok = (elapsedMs < 400L) && !runningAfter && workerThread != null && !aliveAfter;
                Record(
                    name,
                    ok,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "elapsedMs={0} (expect <400), Running={1} (expect False), workerAlive={2} (expect False)",
                        elapsedMs,
                        runningAfter,
                        workerThread == null ? "null" : aliveAfter.ToString()));
            }
            catch (Exception ex)
            {
                Record(name, false, "Exception: " + ex.Message);
            }
            finally
            {
                if (workerThread != null && workerThread.IsAlive)
                {
                    PostQuitSafe(origTid);
                    workerThread.Join(500);
                }
            }
        }

        private static void Test2_StartPointClickMonitor_LostWmQuit_ExitsViaStopFlag()
        {
            const string name = "StartPointClickMonitor_LostWmQuit_ExitsViaStopFlag";
            StartPointClickMonitor monitor = null;
            Thread workerThread = null;
            uint origTid = 0U;
            try
            {
                monitor = new StartPointClickMonitor(null, AlwaysFalse, AlwaysFalse, null);
                StartpointMonitorStartResult res = monitor.Start("F8");
                if (!res.Ok)
                {
                    Record(name, false, "Start(\"F8\") failed: " + res.Message);
                    return;
                }

                FieldInfo threadField = typeof(StartPointClickMonitor).GetField("_thread", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo tidField = typeof(StartPointClickMonitor).GetField("_threadId", BindingFlags.NonPublic | BindingFlags.Instance);
                if (threadField == null || tidField == null)
                {
                    Record(name, false, "Missing expected private fields _thread / _threadId");
                    return;
                }

                workerThread = threadField.GetValue(monitor) as Thread;
                origTid = (uint)tidField.GetValue(monitor);
                if (workerThread == null)
                {
                    Record(name, false, "Captured _thread is null");
                    return;
                }

                // Simulate lost WM_QUIT / unpublished _threadId.
                tidField.SetValue(monitor, 0U);

                Stopwatch sw = Stopwatch.StartNew();
                monitor.Stop();
                sw.Stop();
                long elapsedMs = sw.ElapsedMilliseconds;
                bool aliveAfter = workerThread.IsAlive;

                bool ok = (elapsedMs < 450L) && !aliveAfter;
                Record(
                    name,
                    ok,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "elapsedMs={0} (expect <450), workerAlive={1} (expect False)",
                        elapsedMs,
                        aliveAfter));
            }
            catch (Exception ex)
            {
                Record(name, false, "Exception: " + ex.Message);
            }
            finally
            {
                if (workerThread != null && workerThread.IsAlive)
                {
                    PostQuitSafe(origTid);
                    workerThread.Join(500);
                }
            }
        }

        private static void Test3_HotkeyManager_LostWmQuit_ExitsViaStopEvent()
        {
            const string name = "HotkeyManager_LostWmQuit_ExitsViaStopEvent";
            HotkeyManager mgr = null;
            Thread workerThread = null;
            uint origTid = 0U;
            try
            {
                mgr = new HotkeyManager(NoOpHotkey, AlwaysFalse, 1097, null);
                string[] candidates = new string[]
                {
                    "Ctrl+Alt+Shift+F11",
                    "Ctrl+Alt+Shift+F12",
                    "Ctrl+Alt+Shift+F9"
                };

                HotkeyStartResult res = null;
                string lastMsg = string.Empty;
                for (int i = 0; i < candidates.Length; i++)
                {
                    res = mgr.Start(candidates[i]);
                    if (res.Success)
                    {
                        break;
                    }
                    lastMsg = res.Message;
                }
                if (res == null || !res.Success)
                {
                    Record(name, false, "Failed to register any fallback hotkey: " + lastMsg);
                    return;
                }

                FieldInfo threadField = typeof(HotkeyManager).GetField("_thread", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo tidField = typeof(HotkeyManager).GetField("_threadId", BindingFlags.NonPublic | BindingFlags.Instance);
                if (threadField == null || tidField == null)
                {
                    Record(name, false, "Missing expected private fields _thread / _threadId");
                    return;
                }

                workerThread = threadField.GetValue(mgr) as Thread;
                origTid = (uint)tidField.GetValue(mgr);
                if (workerThread == null)
                {
                    Record(name, false, "Captured _thread is null");
                    return;
                }

                // Simulate lost WM_QUIT / unpublished _threadId.
                tidField.SetValue(mgr, 0U);

                Stopwatch sw = Stopwatch.StartNew();
                mgr.Stop();
                sw.Stop();
                long elapsedMs = sw.ElapsedMilliseconds;
                bool aliveAfter = workerThread.IsAlive;

                bool ok = (elapsedMs < 450L) && !aliveAfter;
                Record(
                    name,
                    ok,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "key={0}, elapsedMs={1} (expect <450), workerAlive={2} (expect False)",
                        res.Canonical,
                        elapsedMs,
                        aliveAfter));
            }
            catch (Exception ex)
            {
                Record(name, false, "Exception: " + ex.Message);
            }
            finally
            {
                if (workerThread != null && workerThread.IsAlive)
                {
                    PostQuitSafe(origTid);
                    workerThread.Join(500);
                }
            }
        }

        private static void Test4_AcadComLauncher_Dispose_DrainsQueuedItemsAndBoundedWait()
        {
            const string name = "AcadComLauncher_Dispose_DrainsQueuedItemsAndBoundedWait";
            StaProbeHelper helper = new StaProbeHelper();
            Thread t1 = null;
            Thread t2 = null;
            AcadComLauncher launcher = null;
            try
            {
                launcher = new AcadComLauncher(null);
                Type launcherType = typeof(AcadComLauncher);
                MethodInfo runMethod = launcherType.GetMethod("RunOnStaThread", BindingFlags.NonPublic | BindingFlags.Instance);
                Type actionType = launcherType.GetNestedType("ComWorkAction", BindingFlags.NonPublic);
                if (runMethod == null || actionType == null)
                {
                    Record(name, false, "Missing RunOnStaThread or ComWorkAction via reflection");
                    return;
                }

                MethodInfo firstMethod = typeof(StaProbeHelper).GetMethod("RunFirst");
                MethodInfo secondMethod = typeof(StaProbeHelper).GetMethod("RunSecond");
                Delegate firstAction = Delegate.CreateDelegate(actionType, helper, firstMethod);
                Delegate secondAction = Delegate.CreateDelegate(actionType, helper, secondMethod);

                t1 = new Thread(delegate()
                {
                    try
                    {
                        object[] args = new object[] { firstAction, 8000, string.Empty };
                        runMethod.Invoke(launcher, args);
                    }
                    catch (Exception ex)
                    {
                        helper.FirstError = ex.Message;
                    }
                });
                t1.IsBackground = true;
                t1.Start();

                if (!helper.FirstEntered.WaitOne(2000, false))
                {
                    Record(name, false, "Item 1 did not enter STA thread within 2000ms (err=" + helper.FirstError + ")");
                    return;
                }

                t2 = new Thread(delegate()
                {
                    try
                    {
                        object[] args = new object[] { secondAction, 8000, string.Empty };
                        runMethod.Invoke(launcher, args);
                    }
                    catch (Exception ex)
                    {
                        helper.SecondError = ex.Message;
                    }
                    finally
                    {
                        helper.SecondReturned.Set();
                    }
                });
                t2.IsBackground = true;
                t2.Start();

                // Wait until Item 2 is queued behind blocked Item 1 (max 500ms).
                FieldInfo queueField = launcherType.GetField("_workQueue", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo queueLockField = launcherType.GetField("_queueLock", BindingFlags.NonPublic | BindingFlags.Instance);
                if (queueField == null || queueLockField == null)
                {
                    Record(name, false, "Missing _workQueue or _queueLock via reflection");
                    return;
                }
                object queueObj = queueField.GetValue(launcher);
                object queueLockObj = queueLockField.GetValue(launcher);
                PropertyInfo countProp = queueObj.GetType().GetProperty("Count");
                if (countProp == null)
                {
                    Record(name, false, "Missing Count property on _workQueue");
                    return;
                }
                Stopwatch waitSw = Stopwatch.StartNew();
                bool queued = false;
                while (waitSw.ElapsedMilliseconds < 500L)
                {
                    int qCount;
                    lock (queueLockObj)
                    {
                        qCount = (int)countProp.GetValue(queueObj, null);
                    }
                    if (qCount >= 1)
                    {
                        queued = true;
                        break;
                    }
                    Thread.Sleep(5);
                }
                if (!queued)
                {
                    Record(name, false, "Item 2 did not enqueue within 500ms");
                    return;
                }

                Stopwatch sw = Stopwatch.StartNew();
                launcher.Dispose();
                sw.Stop();
                long disposeElapsedMs = sw.ElapsedMilliseconds;

                bool secondUnblocked = helper.SecondReturned.WaitOne(300, false);

                helper.ReleaseFirst.Set();
                Thread.Sleep(150);
                bool secondRan = (Interlocked.CompareExchange(ref helper.SecondRanFlag, 0, 0) != 0);

                bool ok = (disposeElapsedMs < 1000L) && secondUnblocked && !secondRan;
                Record(
                    name,
                    ok,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "disposeElapsedMs={0} (expect <1000), secondUnblocked={1} (expect True), secondRan={2} (expect False)",
                        disposeElapsedMs,
                        secondUnblocked,
                        secondRan));
            }
            catch (Exception ex)
            {
                Record(name, false, "Exception: " + ex.Message);
            }
            finally
            {
                helper.ReleaseFirst.Set();
                if (t1 != null)
                {
                    t1.Join(1000);
                }
                if (t2 != null)
                {
                    t2.Join(1000);
                }
                helper.Close();
            }
        }

        private static void Test5_CadHotkeyController_Dispose_NoAbBaDeadlockWithErrorCallback()
        {
            const string name = "CadHotkeyController_Dispose_NoAbBaDeadlockWithErrorCallback";
            AbBaProbeHelper probe = new AbBaProbeHelper();
            Thread probeThread = null;
            try
            {
                CadHotkeyController controller = new CadHotkeyController();
                MethodInfo onErrorMethod = typeof(CadHotkeyController).GetMethod("OnManagerError", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo mgrRefField = typeof(CadHotkeyController).GetField("_hotkeyManager", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo threadField = typeof(HotkeyManager).GetField("_thread", BindingFlags.NonPublic | BindingFlags.Instance);
                FieldInfo runningField = typeof(HotkeyManager).GetField("_running", BindingFlags.NonPublic | BindingFlags.Instance);

                if (onErrorMethod == null || mgrRefField == null || threadField == null)
                {
                    Record(name, false, "Missing expected private members via reflection");
                    return;
                }

                HotkeyErrorCallback onErrorCb = (HotkeyErrorCallback)Delegate.CreateDelegate(
                    typeof(HotkeyErrorCallback),
                    controller,
                    onErrorMethod);
                probe.OnError = onErrorCb;

                HotkeyManager mgr = new HotkeyManager(NoOpHotkey, AlwaysFalse, 1098, onErrorCb);
                probeThread = new Thread(probe.Run);
                probeThread.IsBackground = true;
                threadField.SetValue(mgr, probeThread);
                if (runningField != null)
                {
                    runningField.SetValue(mgr, true);
                }
                mgrRefField.SetValue(controller, mgr);

                probeThread.Start();
                if (!probe.Ready.WaitOne(1000, false))
                {
                    Record(name, false, "Probe worker thread did not start in time");
                    return;
                }

                Stopwatch sw = Stopwatch.StartNew();
                controller.Dispose();
                sw.Stop();
                long elapsedMs = sw.ElapsedMilliseconds;
                bool callbackDone = (Interlocked.CompareExchange(ref probe.CallbackDone, 0, 0) != 0);
                bool aliveAtReturn = probeThread.IsAlive;

                bool ok = (elapsedMs < 450L) && callbackDone && !aliveAtReturn && string.IsNullOrEmpty(probe.ErrorMessage);
                Record(
                    name,
                    ok,
                    string.Format(
                        CultureInfo.InvariantCulture,
                        "disposeElapsedMs={0} (expect <450), callbackDone={1} (expect True), workerAlive={2} (expect False){3}",
                        elapsedMs,
                        callbackDone,
                        aliveAtReturn,
                        string.IsNullOrEmpty(probe.ErrorMessage) ? string.Empty : (", probeErr=" + probe.ErrorMessage)));
            }
            catch (Exception ex)
            {
                Record(name, false, "Exception: " + ex.Message);
            }
            finally
            {
                if (probeThread != null && probeThread.IsAlive)
                {
                    probeThread.Join(500);
                }
                probe.Ready.Close();
            }
        }

        private static int Main(string[] args)
        {
            Console.WriteLine("=== PureCS Host Exit Offline Regression Tests ===");
            Test1_StartPointClickMonitor_Stop_NoLockDeadlock();
            Test2_StartPointClickMonitor_LostWmQuit_ExitsViaStopFlag();
            Test3_HotkeyManager_LostWmQuit_ExitsViaStopEvent();
            Test4_AcadComLauncher_Dispose_DrainsQueuedItemsAndBoundedWait();
            Test5_CadHotkeyController_Dispose_NoAbBaDeadlockWithErrorCallback();
            Console.WriteLine(string.Format(
                CultureInfo.InvariantCulture,
                "SUMMARY: PASSED={0} FAILED={1} TOTAL={2}",
                _passed,
                _failed,
                _passed + _failed));
            return _failed == 0 ? 0 : 1;
        }
    }
}
