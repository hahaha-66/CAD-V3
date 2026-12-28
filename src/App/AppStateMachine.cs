using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace PureCS.App
{
    /// <summary>
    /// Canonical lifecycle phases for a CAD task.
    /// Mirrored 1:1 from V2 src/app/state.py.
    /// </summary>
    public static class TaskPhase
    {
        // V2 Source: src/app/state.py:17-22
        public const string IDLE = "idle";
        public const string RUNNING = "running";
        public const string CANCELLING = "cancelling";
        public const string DONE = "done";
        public const string CANCELLED = "cancelled";
        public const string ERROR = "error";

        // V2 Source: src/app/state.py:24-26
        public static readonly string[] ALL_PHASES = new string[]
        {
            IDLE, RUNNING, CANCELLING, DONE, CANCELLED, ERROR,
        };

        public static readonly string[] BUSY_PHASES = new string[]
        {
            RUNNING, CANCELLING,
        };

        public static readonly string[] TERMINAL_PHASES = new string[]
        {
            DONE, CANCELLED, ERROR,
        };

        public static bool IsBusyPhase(string phase)
        {
            return phase == RUNNING || phase == CANCELLING;
        }
    }

    /// <summary>
    /// Raised when an action violates the application state machine rules.
    /// Mirrored 1:1 from V2 src/app/state.py:52-53.
    /// </summary>
    public class InvalidStateTransitionError : ArgumentException
    {
        public InvalidStateTransitionError(string message)
            : base(message)
        {
        }
    }

    // V2 Source: src/app/state.py:60-61
    public delegate void StateChangeListener(string eventName, Dictionary<string, object> snapshot);

    /// <summary>
    /// Thread-safe explicit state machine coordinating tasks and active page.
    /// Zero UI, zero AutoCAD, zero Infra.Cad dependencies.
    /// Mirrored 1:1 from V2 src/app/state.py.
    /// </summary>
    public sealed class AppStateMachine
    {
        private static readonly DateTime UnixEpoch = new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        // V2 Source: src/app/state.py:29-43
        public static readonly Dictionary<string, string[]> VALID_TRANSITIONS;
        private static readonly Dictionary<string, string> _OUTCOME_TO_PHASE;

        static AppStateMachine()
        {
            VALID_TRANSITIONS = new Dictionary<string, string[]>(StringComparer.Ordinal);
            VALID_TRANSITIONS[TaskPhase.IDLE] = new string[] { TaskPhase.RUNNING };
            VALID_TRANSITIONS[TaskPhase.RUNNING] = new string[]
            {
                TaskPhase.CANCELLING,
                TaskPhase.DONE,
                TaskPhase.CANCELLED,
                TaskPhase.ERROR,
            };
            VALID_TRANSITIONS[TaskPhase.CANCELLING] = new string[]
            {
                TaskPhase.CANCELLED,
                TaskPhase.DONE,
                TaskPhase.ERROR,
            };
            VALID_TRANSITIONS[TaskPhase.DONE] = new string[] { TaskPhase.RUNNING, TaskPhase.IDLE };
            VALID_TRANSITIONS[TaskPhase.CANCELLED] = new string[] { TaskPhase.RUNNING, TaskPhase.IDLE };
            VALID_TRANSITIONS[TaskPhase.ERROR] = new string[] { TaskPhase.RUNNING, TaskPhase.IDLE };

            // V2 Source: src/app/state.py:45-49
            _OUTCOME_TO_PHASE = new Dictionary<string, string>(StringComparer.Ordinal);
            _OUTCOME_TO_PHASE["done"] = TaskPhase.DONE;
            _OUTCOME_TO_PHASE["cancelled"] = TaskPhase.CANCELLED;
            _OUTCOME_TO_PHASE["error"] = TaskPhase.ERROR;
        }

        private readonly object _lock;
        private readonly List<StateChangeListener> _listeners;
        private string _cadPhase;
        private string _currentKey;
        private string _activeKey;
        private double? _taskStartedAt;
        private bool _cancelRequested;
        private string _lastError;
        private bool _samecolorBusy;
        private string _activePage;

        // V2 Source: src/app/state.py:66-76 (__init__)
        public AppStateMachine()
            : this("cad")
        {
        }

        // V2 Source: src/app/state.py:66-76 (__init__)
        public AppStateMachine(string initialPage)
        {
            _lock = new object();
            _listeners = new List<StateChangeListener>();
            _cadPhase = TaskPhase.IDLE;
            _currentKey = null;
            _activeKey = null;
            _taskStartedAt = null;
            _cancelRequested = false;
            _lastError = "";
            _samecolorBusy = false;
            _activePage = string.IsNullOrEmpty(initialPage) ? "cad" : initialPage;
        }

        private static double UnixTimeNow()
        {
            return (DateTime.UtcNow - UnixEpoch).TotalSeconds;
        }

        private static bool IsTransitionAllowed(string fromPhase, string toPhase)
        {
            string[] allowed;
            if (!VALID_TRANSITIONS.TryGetValue(fromPhase, out allowed))
            {
                return false;
            }
            for (int i = 0; i < allowed.Length; i++)
            {
                if (allowed[i] == toPhase)
                {
                    return true;
                }
            }
            return false;
        }

        public string CadPhase
        {
            get { lock (_lock) { return _cadPhase; } }
        }

        public string CurrentKey
        {
            get { lock (_lock) { return _currentKey; } }
        }

        public string ActiveKey
        {
            get { lock (_lock) { return _activeKey; } }
        }

        public double? TaskStartedAt
        {
            get { lock (_lock) { return _taskStartedAt; } }
        }

        public bool CancelRequested
        {
            get { lock (_lock) { return _cancelRequested; } }
        }

        public string LastError
        {
            get { lock (_lock) { return _lastError; } }
        }

        public bool SamecolorBusy
        {
            get { lock (_lock) { return _samecolorBusy; } }
        }

        public string ActivePage
        {
            get { lock (_lock) { return _activePage; } }
        }

        public bool CadBusy
        {
            get { lock (_lock) { return TaskPhase.IsBusyPhase(_cadPhase); } }
        }

        public bool AnyBusy
        {
            get { lock (_lock) { return TaskPhase.IsBusyPhase(_cadPhase) || _samecolorBusy; } }
        }

        // V2 Source: src/app/state.py:130-144 (_snapshot_unlocked)
        private Dictionary<string, object> SnapshotUnlocked()
        {
            bool cadBusy = TaskPhase.IsBusyPhase(_cadPhase);
            Dictionary<string, object> snap = new Dictionary<string, object>(StringComparer.Ordinal);
            snap["cad_phase"] = _cadPhase;
            snap["cad_busy"] = cadBusy;
            snap["samecolor_busy"] = _samecolorBusy;
            snap["any_busy"] = cadBusy || _samecolorBusy;
            snap["current_key"] = _currentKey;
            snap["active_key"] = _activeKey;
            snap["task_started_at"] = _taskStartedAt.HasValue ? (object)_taskStartedAt.Value : null;
            snap["cancel_requested"] = _cancelRequested;
            snap["last_error"] = _lastError;
            snap["active_page"] = _activePage;
            return snap;
        }

        // V2 Source: src/app/state.py:146-149 (snapshot)
        public Dictionary<string, object> Snapshot()
        {
            lock (_lock)
            {
                return SnapshotUnlocked();
            }
        }

        // V2 Source: src/app/state.py:151-157 (add_listener)
        public void AddListener(StateChangeListener callback)
        {
            if (callback == null)
            {
                throw new ArgumentNullException("callback", "状态监听器必须是可调用对象");
            }
            lock (_lock)
            {
                if (!_listeners.Contains(callback))
                {
                    _listeners.Add(callback);
                }
            }
        }

        // V2 Source: src/app/state.py:159-165 (remove_listener)
        public bool RemoveListener(StateChangeListener callback)
        {
            lock (_lock)
            {
                return _listeners.Remove(callback);
            }
        }

        // V2 Source: src/app/state.py:167-174 (_notify)
        private void Notify(string eventName, Dictionary<string, object> snap)
        {
            StateChangeListener[] callbacks;
            lock (_lock)
            {
                callbacks = _listeners.ToArray();
            }
            for (int i = 0; i < callbacks.Length; i++)
            {
                try
                {
                    callbacks[i](eventName, new Dictionary<string, object>(snap));
                }
                catch (Exception ex)
                {
                    Trace.TraceWarning("AppStateMachine listener failed for event '" + eventName + "': " + ex.Message);
                }
            }
        }

        // V2 Source: src/app/state.py:176-188 (_can_start_cad_unlocked)
        private bool CanStartCadUnlocked(out string reason)
        {
            if (TaskPhase.IsBusyPhase(_cadPhase))
            {
                reason = "当前已有 CAD 任务正在执行，请等待完成或先取消。";
                return false;
            }
            if (_samecolorBusy)
            {
                reason = "当前正在执行精雕任务，请等待完成后再启动 CAD 任务。";
                return false;
            }
            if (!IsTransitionAllowed(_cadPhase, TaskPhase.RUNNING))
            {
                reason = "当前状态 " + _cadPhase + " 不允许启动 CAD 任务。";
                return false;
            }
            reason = "";
            return true;
        }

        // V2 Source: src/app/state.py:190-193 (can_start_cad_task)
        public bool CanStartCadTask(out string reason)
        {
            lock (_lock)
            {
                return CanStartCadUnlocked(out reason);
            }
        }

        // V2 Source: src/app/state.py:195-210 (start_cad_task)
        public Dictionary<string, object> StartCadTask(string key)
        {
            return StartCadTask(key, null);
        }

        // V2 Source: src/app/state.py:195-210 (start_cad_task)
        public Dictionary<string, object> StartCadTask(string key, double? startedAt)
        {
            Dictionary<string, object> snap;
            lock (_lock)
            {
                string reason;
                if (!CanStartCadUnlocked(out reason))
                {
                    throw new InvalidStateTransitionError(reason);
                }
                double ts = startedAt.HasValue ? startedAt.Value : UnixTimeNow();
                _cadPhase = TaskPhase.RUNNING;
                _currentKey = key;
                _activeKey = key;
                _taskStartedAt = ts;
                _cancelRequested = false;
                _lastError = "";
                snap = SnapshotUnlocked();
            }
            Notify("cad_started", snap);
            return snap;
        }

        // V2 Source: src/app/state.py:212-227 (request_cancel)
        public bool RequestCancel()
        {
            Dictionary<string, object> snap = null;
            lock (_lock)
            {
                if (_cadPhase == TaskPhase.RUNNING)
                {
                    _cadPhase = TaskPhase.CANCELLING;
                    _cancelRequested = true;
                    snap = SnapshotUnlocked();
                }
                else if (_cadPhase == TaskPhase.CANCELLING)
                {
                    _cancelRequested = true;
                    return true;
                }
                else
                {
                    return false;
                }
            }
            Notify("cancel_requested", snap);
            return true;
        }

        // V2 Source: src/app/state.py:229-252 (finish_cad_task)
        public Dictionary<string, object> FinishCadTask(string outcome)
        {
            return FinishCadTask(outcome, "");
        }

        // V2 Source: src/app/state.py:229-252 (finish_cad_task)
        public Dictionary<string, object> FinishCadTask(string outcome, string errorMessage)
        {
            string norm = (outcome ?? "").Trim().ToLowerInvariant();
            string targetPhase;
            if (!_OUTCOME_TO_PHASE.TryGetValue(norm, out targetPhase))
            {
                throw new ArgumentException("未知任务结束状态: " + (outcome ?? ""));
            }
            Dictionary<string, object> snap;
            lock (_lock)
            {
                if (!IsTransitionAllowed(_cadPhase, targetPhase))
                {
                    throw new InvalidStateTransitionError("状态 " + _cadPhase + " 不能迁移到 " + targetPhase + "。");
                }
                _cadPhase = targetPhase;
                _currentKey = null;
                _cancelRequested = false;
                _taskStartedAt = null;
                _lastError = (targetPhase == TaskPhase.ERROR) ? (errorMessage ?? "") : "";
                snap = SnapshotUnlocked();
            }
            Notify("cad_finished", snap);
            return snap;
        }

        // V2 Source: src/app/state.py:254-286 (set_cad_busy_compat)
        public Dictionary<string, object> SetCadBusyCompat(bool flag)
        {
            return SetCadBusyCompat(flag, null);
        }

        // V2 Source: src/app/state.py:254-286 (set_cad_busy_compat)
        public Dictionary<string, object> SetCadBusyCompat(bool flag, string key)
        {
            Dictionary<string, object> snap = null;
            lock (_lock)
            {
                bool currentlyBusy = TaskPhase.IsBusyPhase(_cadPhase);
                if (flag)
                {
                    if (!currentlyBusy)
                    {
                        _cadPhase = TaskPhase.RUNNING;
                        _currentKey = key;
                        if (key != null)
                        {
                            _activeKey = key;
                        }
                        _taskStartedAt = UnixTimeNow();
                        _cancelRequested = false;
                        _lastError = "";
                        snap = SnapshotUnlocked();
                    }
                    else if (key != null && key != _currentKey)
                    {
                        _currentKey = key;
                        _activeKey = key;
                        snap = SnapshotUnlocked();
                    }
                }
                else
                {
                    if (currentlyBusy)
                    {
                        _cadPhase = _cancelRequested ? TaskPhase.CANCELLED : TaskPhase.DONE;
                        _currentKey = null;
                        _cancelRequested = false;
                        _taskStartedAt = null;
                        _lastError = "";
                        snap = SnapshotUnlocked();
                    }
                }
            }
            if (snap != null)
            {
                Notify("cad_busy_compat", snap);
                return snap;
            }
            return Snapshot();
        }

        // V2 Source: src/app/state.py:288-298 (set_samecolor_busy)
        public bool SetSamecolorBusy(bool flag)
        {
            Dictionary<string, object> snap;
            lock (_lock)
            {
                if (flag == _samecolorBusy)
                {
                    return false;
                }
                _samecolorBusy = flag;
                snap = SnapshotUnlocked();
            }
            Notify("samecolor_busy", snap);
            return true;
        }

        // V2 Source: src/app/state.py:300-305 (_can_switch_page_unlocked)
        private bool CanSwitchPageUnlocked(out string reason)
        {
            if (TaskPhase.IsBusyPhase(_cadPhase))
            {
                reason = "当前正在执行 CAD 任务，无法切换页面。";
                return false;
            }
            if (_samecolorBusy)
            {
                reason = "当前正在执行精雕任务，无法切换页面。";
                return false;
            }
            reason = "";
            return true;
        }

        // V2 Source: src/app/state.py:307-310 (can_switch_page)
        public bool CanSwitchPage(string targetPage, out string reason)
        {
            lock (_lock)
            {
                return CanSwitchPageUnlocked(out reason);
            }
        }

        // V2 Source: src/app/state.py:312-329 (set_active_page)
        public bool SetActivePage(string pageKey)
        {
            return SetActivePage(pageKey, false);
        }

        // V2 Source: src/app/state.py:312-329 (set_active_page)
        public bool SetActivePage(string pageKey, bool force)
        {
            string target = (pageKey ?? "").Trim();
            if (target.Length == 0)
            {
                throw new ArgumentException("页面标识不能为空");
            }
            Dictionary<string, object> snap;
            lock (_lock)
            {
                if (target == _activePage)
                {
                    return false;
                }
                if (!force)
                {
                    string reason;
                    if (!CanSwitchPageUnlocked(out reason))
                    {
                        throw new InvalidStateTransitionError(reason);
                    }
                }
                _activePage = target;
                snap = SnapshotUnlocked();
            }
            Notify("page_changed", snap);
            return true;
        }

        // V2 Source: src/app/state.py:331-348 (reset)
        public Dictionary<string, object> Reset()
        {
            Dictionary<string, object> snap = null;
            Dictionary<string, object> after;
            lock (_lock)
            {
                Dictionary<string, object> before = SnapshotUnlocked();
                _cadPhase = TaskPhase.IDLE;
                _currentKey = null;
                _activeKey = null;
                _taskStartedAt = null;
                _cancelRequested = false;
                _lastError = "";
                _samecolorBusy = false;
                _activePage = "cad";
                after = SnapshotUnlocked();
                if (!SnapshotsEqual(before, after))
                {
                    snap = after;
                }
            }
            if (snap != null)
            {
                Notify("reset", snap);
            }
            return after;
        }

        private static bool SnapshotsEqual(Dictionary<string, object> a, Dictionary<string, object> b)
        {
            if (a.Count != b.Count)
            {
                return false;
            }
            foreach (KeyValuePair<string, object> pair in a)
            {
                object bVal;
                if (!b.TryGetValue(pair.Key, out bVal))
                {
                    return false;
                }
                if (!object.Equals(pair.Value, bVal))
                {
                    return false;
                }
            }
            return true;
        }
    }
}
