using System;
using System.Collections.Generic;

namespace PureCS.Contracts
{
    /// <summary>
    /// Standard process exit codes and domain error identifiers.
    /// Mirrored 1:1 from V2 src/contracts/types.py.
    /// </summary>
    public static class ErrorCode
    {
        // V2 Source: src/contracts/types.py:13-16
        public const int OK = 0;
        public const int PARTIAL = 1;
        public const int FAILED = 2;
        public const int CANCELLED = 3;

        // V2 Source: src/contracts/types.py:19-24
        public const string CAD_NOT_CONNECTED = "CAD_NOT_CONNECTED";
        public const string CAD_TIMEOUT = "CAD_TIMEOUT";
        public const string CAD_BUSY = "CAD_BUSY";
        public const string INVALID_CONFIG = "INVALID_CONFIG";
        public const string LISP_ERROR = "LISP_ERROR";
        public const string JDPAINT_NOT_FOUND = "JDPAINT_NOT_FOUND";
    }

    // V2 Source: src/contracts/types.py:109-110
    public delegate string TaskSummaryFunc(Dictionary<string, object> settings);

    // V2 Source: src/contracts/types.py:110
    public delegate TaskResult TaskRunnerFunc(Dictionary<string, object> options);

    // V2 Source: src/contracts/types.py:110
    public delegate TaskRunnerFunc TaskRunnerFactoryFunc();

    /// <summary>
    /// Unified return object for CAD and JDPaint task executions.
    /// Mirrored 1:1 from V2 src/contracts/types.py.
    /// </summary>
    public sealed class TaskResult
    {
        private int _rc;
        private string _summary;
        private Dictionary<string, object> _details;
        private Dictionary<string, object> _metrics;
        private string _errorCode;
        private string _errorMessage;
        private bool _cancelled;

        // V2 Source: src/contracts/types.py:30-39 (__init__)
        public TaskResult()
            : this(ErrorCode.OK, "", null, null, null, "", false)
        {
        }

        // V2 Source: src/contracts/types.py:30-39 (__init__)
        public TaskResult(
            int rc,
            string summary,
            Dictionary<string, object> details,
            Dictionary<string, object> metrics,
            string errorCode,
            string errorMessage,
            bool cancelled)
        {
            _rc = rc;
            _summary = summary ?? "";
            _details = details != null
                ? new Dictionary<string, object>(details)
                : new Dictionary<string, object>();
            _metrics = metrics != null
                ? new Dictionary<string, object>(metrics)
                : new Dictionary<string, object>();
            _errorCode = errorCode;
            _errorMessage = errorMessage ?? "";
            _cancelled = cancelled;
        }

        public int Rc
        {
            get { return _rc; }
            set { _rc = value; }
        }

        public string Summary
        {
            get { return _summary; }
            set { _summary = value ?? ""; }
        }

        public Dictionary<string, object> Details
        {
            get { return _details; }
            set
            {
                _details = value != null
                    ? value
                    : new Dictionary<string, object>();
            }
        }

        public Dictionary<string, object> Metrics
        {
            get { return _metrics; }
            set
            {
                _metrics = value != null
                    ? value
                    : new Dictionary<string, object>();
            }
        }

        public string ErrorCodeValue
        {
            get { return _errorCode; }
            set { _errorCode = value; }
        }

        public string ErrorMessage
        {
            get { return _errorMessage; }
            set { _errorMessage = value ?? ""; }
        }

        public bool Cancelled
        {
            get { return _cancelled; }
            set { _cancelled = value; }
        }

        // V2 Source: src/contracts/types.py:42-51 (ok)
        public static TaskResult Ok()
        {
            return Ok("", null, null);
        }

        // V2 Source: src/contracts/types.py:42-51 (ok)
        public static TaskResult Ok(string summary)
        {
            return Ok(summary, null, null);
        }

        // V2 Source: src/contracts/types.py:42-51 (ok)
        public static TaskResult Ok(
            string summary,
            Dictionary<string, object> details,
            Dictionary<string, object> metrics)
        {
            return new TaskResult(
                ErrorCode.OK,
                summary,
                details,
                metrics,
                null,
                "",
                false);
        }

        // V2 Source: src/contracts/types.py:54-64 (partial)
        public static TaskResult Partial(
            string summary,
            Dictionary<string, object> details,
            Dictionary<string, object> metrics,
            string errorCode,
            string errorMessage)
        {
            return new TaskResult(
                ErrorCode.PARTIAL,
                summary,
                details,
                metrics,
                errorCode,
                errorMessage,
                false);
        }

        // V2 Source: src/contracts/types.py:67-77 (failed)
        public static TaskResult Failed(
            string summary,
            string errorCode,
            string errorMessage)
        {
            return Failed(summary, errorCode, errorMessage, null, null);
        }

        // V2 Source: src/contracts/types.py:67-77 (failed)
        public static TaskResult Failed(
            string summary,
            string errorCode,
            string errorMessage,
            Dictionary<string, object> details,
            Dictionary<string, object> metrics)
        {
            return new TaskResult(
                ErrorCode.FAILED,
                summary,
                details,
                metrics,
                errorCode,
                errorMessage,
                false);
        }

        // V2 Source: src/contracts/types.py:80-89 (cancelled_result)
        public static TaskResult CancelledResult(string summary)
        {
            return CancelledResult(summary, null, null);
        }

        // V2 Source: src/contracts/types.py:80-89 (cancelled_result)
        public static TaskResult CancelledResult(
            string summary,
            Dictionary<string, object> details,
            Dictionary<string, object> metrics)
        {
            return new TaskResult(
                ErrorCode.CANCELLED,
                summary,
                details,
                metrics,
                null,
                "",
                true);
        }

        // V2 Source: src/contracts/types.py:91-100 (to_dict)
        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.Ordinal);
            dict["rc"] = _rc;
            dict["summary"] = _summary;
            dict["details"] = _details != null
                ? new Dictionary<string, object>(_details)
                : new Dictionary<string, object>();
            dict["metrics"] = _metrics != null
                ? new Dictionary<string, object>(_metrics)
                : new Dictionary<string, object>();
            dict["error_code"] = _errorCode;
            dict["error_message"] = _errorMessage;
            dict["cancelled"] = _cancelled;
            return dict;
        }
    }

    /// <summary>
    /// Declarative metadata descriptor for a single registered task card.
    /// Mirrored 1:1 from V2 src/contracts/types.py.
    /// </summary>
    public sealed class TaskSpec
    {
        private readonly string _taskId;
        private readonly int _number;
        private readonly string _title;
        private readonly string _shortTitle;
        private readonly string _description;
        private readonly string _group;
        private readonly string _hotkey;
        private readonly string[] _defaultLayers;
        private readonly string _settingsTab;
        private readonly TaskSummaryFunc _summaryFn;
        private readonly TaskRunnerFactoryFunc _runnerFactory;
        private readonly bool _supportsCancel;
        private readonly int _order;

        // V2 Source: src/contracts/types.py:106-121 (__init__)
        public TaskSpec(
            string taskId,
            int number,
            string title,
            string group,
            string hotkey,
            string[] defaultLayers,
            string settingsTab,
            TaskSummaryFunc summaryFn,
            TaskRunnerFactoryFunc runnerFactory,
            bool supportsCancel,
            int order,
            string shortTitle,
            string description)
        {
            _taskId = taskId ?? "";
            _number = number;
            _title = title ?? "";
            _shortTitle = shortTitle ?? "";
            _description = description ?? "";
            _group = group ?? "";
            _hotkey = hotkey ?? "";
            if (defaultLayers != null && defaultLayers.Length > 0)
            {
                _defaultLayers = new string[defaultLayers.Length];
                Array.Copy(defaultLayers, _defaultLayers, defaultLayers.Length);
            }
            else
            {
                _defaultLayers = new string[0];
            }
            _settingsTab = settingsTab ?? "";
            _summaryFn = summaryFn;
            _runnerFactory = runnerFactory;
            _supportsCancel = supportsCancel;
            _order = order;
        }

        public string TaskId { get { return _taskId; } }
        public int Number { get { return _number; } }
        public string Title { get { return _title; } }
        public string ShortTitle { get { return _shortTitle; } }
        public string Description { get { return _description; } }
        public string Group { get { return _group; } }
        public string Hotkey { get { return _hotkey; } }
        public string SettingsTab { get { return _settingsTab; } }
        public TaskSummaryFunc SummaryFn { get { return _summaryFn; } }
        public TaskRunnerFactoryFunc RunnerFactory { get { return _runnerFactory; } }
        public bool SupportsCancel { get { return _supportsCancel; } }
        public int Order { get { return _order; } }

        public string[] DefaultLayers
        {
            get
            {
                string[] copy = new string[_defaultLayers.Length];
                Array.Copy(_defaultLayers, copy, _defaultLayers.Length);
                return copy;
            }
        }

        // V2 Source: src/contracts/types.py:123-138 (to_dict)
        public Dictionary<string, object> ToDict()
        {
            List<object> layers = new List<object>(_defaultLayers.Length);
            for (int i = 0; i < _defaultLayers.Length; i++)
            {
                layers.Add(_defaultLayers[i]);
            }

            Dictionary<string, object> dict = new Dictionary<string, object>(StringComparer.Ordinal);
            dict["task_id"] = _taskId;
            dict["number"] = _number;
            dict["title"] = _title;
            dict["short_title"] = _shortTitle;
            dict["description"] = _description;
            dict["group"] = _group;
            dict["hotkey"] = _hotkey;
            dict["default_layers"] = layers;
            dict["settings_tab"] = _settingsTab;
            dict["supports_cancel"] = _supportsCancel;
            dict["order"] = _order;
            dict["has_summary_fn"] = (_summaryFn != null);
            dict["has_runner_factory"] = (_runnerFactory != null);
            return dict;
        }
    }
}
