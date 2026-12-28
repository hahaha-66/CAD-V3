# -*- coding: utf-8 -*-
"""Live AutoCAD 2007 verification for PureCS Task01 (BH).

Only temporary copies of the real DWG fixtures are opened.  The original
fixtures and any documents already open in AutoCAD are never activated,
modified, saved, or closed.

Compatible with 32-bit Python 3.4.4.
"""
import sys

sys.dont_write_bytecode = True

import argparse
import copy
import ctypes
import hashlib
import io
import json
import math
import os
import re
import shutil
import subprocess
import tempfile
import threading
import time


TOOLS_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.abspath(os.path.join(TOOLS_DIR, ".."))
if TOOLS_DIR not in sys.path:
    sys.path.insert(0, TOOLS_DIR)

import capture_v2_golden as golden


DEFAULT_SOURCE_ROOT = (
    u"C:\\Users\\HaHa\\Desktop\\ge\\CAD插件_V1.7.16_T3交接独立版"
)
DEFAULT_FIXTURE_DIR = os.path.join(
    DEFAULT_SOURCE_ROOT, "tests", "live", "fixtures", "real_dwg"
)
DEFAULT_BASELINE_DIR = os.path.join(
    PROJECT_ROOT, "tests", "golden", "v2_baseline"
)
DEFAULT_OUT_DIR = os.path.join(
    PROJECT_ROOT, "tests", "golden", "bh_live_verify"
)
GOLDEN_DIFF_PATH = os.path.join(TOOLS_DIR, "golden_diff.py")
DESKTOP_DIR = os.path.dirname(os.path.dirname(DEFAULT_SOURCE_ROOT))
USER_ORIGINAL_DWG = os.path.join(
    DESKTOP_DIR, u"图纸", u"原图和成品图", u"众屹26-10-05订单非标亚克力.dwg"
)

TARGET_DWGS = (
    u"众屹26-10-05订单非标亚克力.dwg",
    u"2026-12-4-华俊鹏.dwg",
    u"光一美26-11-15订单-定制线型灯.dwg",
)
FOCUS_HANDLE = u"1F43F6"
FOCUS_DWG = u"众屹26-10-05订单非标亚克力.dwg"

SYSVAR_NAMES = (
    u"OSMODE",
    u"CMDECHO",
    u"HIGHLIGHT",
    u"CLAYER",
    u"PEDITACCEPT",
    u"DIMZIN",
    u"REGENMODE",
)

RESULT_COUNT_KEYS = (
    u"total",
    u"closed",
    u"open",
    u"changed",
    u"recolored",
    u"converted",
    u"bad",
    u"dim_disassoc",
    u"dim_locked",
    u"isolated",
    u"skip_lock",
    u"join_candidates",
)


def _safe_print(message):
    golden._safe_print(message)


def _utc_now():
    return golden._utc_now()


def _sha256_file(path):
    digest = hashlib.sha256()
    stream = open(path, "rb")
    try:
        while True:
            chunk = stream.read(1024 * 1024)
            if not chunk:
                break
            digest.update(chunk)
    finally:
        stream.close()
    return digest.hexdigest().upper()


def _file_fingerprint(path):
    stat_result = os.stat(path)
    return {
        "path": os.path.abspath(path),
        "size": int(stat_result.st_size),
        "mtime_utc": float(stat_result.st_mtime),
        "sha256": _sha256_file(path),
    }


def _norm_text_path(value):
    return (u"%s" % (value or u"")).replace(u"/", u"\\").lower()


class _PROCESSENTRY32W(ctypes.Structure):
    _fields_ = [
        ("dwSize", ctypes.c_ulong),
        ("cntUsage", ctypes.c_ulong),
        ("th32ProcessID", ctypes.c_ulong),
        ("th32DefaultHeapID", ctypes.c_size_t),
        ("th32ModuleID", ctypes.c_ulong),
        ("cntThreads", ctypes.c_ulong),
        ("th32ParentProcessID", ctypes.c_ulong),
        ("pcPriClassBase", ctypes.c_long),
        ("dwFlags", ctypes.c_ulong),
        ("szExeFile", ctypes.c_wchar * 260),
    ]


def _acad_process_ids():
    kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
    create_snapshot = kernel32.CreateToolhelp32Snapshot
    create_snapshot.argtypes = [ctypes.c_ulong, ctypes.c_ulong]
    create_snapshot.restype = ctypes.c_void_p
    process_first = kernel32.Process32FirstW
    process_first.argtypes = [
        ctypes.c_void_p,
        ctypes.POINTER(_PROCESSENTRY32W),
    ]
    process_first.restype = ctypes.c_int
    process_next = kernel32.Process32NextW
    process_next.argtypes = [
        ctypes.c_void_p,
        ctypes.POINTER(_PROCESSENTRY32W),
    ]
    process_next.restype = ctypes.c_int
    close_handle = kernel32.CloseHandle
    close_handle.argtypes = [ctypes.c_void_p]
    close_handle.restype = ctypes.c_int
    invalid_handle = ctypes.c_void_p(-1).value
    snapshot = create_snapshot(0x00000002, 0)
    if not snapshot or snapshot == invalid_handle:
        return []
    result = []
    try:
        entry = _PROCESSENTRY32W()
        entry.dwSize = ctypes.sizeof(_PROCESSENTRY32W)
        ok = process_first(snapshot, ctypes.byref(entry))
        while ok:
            if (entry.szExeFile or u"").strip().lower() == u"acad.exe":
                result.append(int(entry.th32ProcessID))
            ok = process_next(snapshot, ctypes.byref(entry))
    finally:
        close_handle(snapshot)
    return sorted(result)


def _enum_top_windows(pid_filter=None):
    from ctypes import wintypes

    user32 = ctypes.WinDLL("user32", use_last_error=True)
    enum_proc = ctypes.WINFUNCTYPE(
        ctypes.c_bool, ctypes.c_void_p, ctypes.c_void_p
    )
    user32.EnumWindows.argtypes = [enum_proc, ctypes.c_void_p]
    user32.EnumWindows.restype = ctypes.c_bool
    user32.GetWindowThreadProcessId.argtypes = [
        ctypes.c_void_p,
        ctypes.POINTER(wintypes.DWORD),
    ]
    user32.GetWindowThreadProcessId.restype = wintypes.DWORD
    user32.GetWindowTextLengthW.argtypes = [ctypes.c_void_p]
    user32.GetWindowTextLengthW.restype = ctypes.c_int
    user32.GetWindowTextW.argtypes = [
        ctypes.c_void_p,
        ctypes.c_wchar_p,
        ctypes.c_int,
    ]
    user32.GetWindowTextW.restype = ctypes.c_int
    rows = []

    def _callback(hwnd, _lparam):
        pid_value = wintypes.DWORD(0)
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(pid_value))
        pid = int(pid_value.value)
        if pid_filter is not None and pid not in pid_filter:
            return True
        title = u""
        length = int(user32.GetWindowTextLengthW(hwnd) or 0)
        if length > 0:
            buffer = ctypes.create_unicode_buffer(length + 2)
            user32.GetWindowTextW(hwnd, buffer, length + 1)
            title = buffer.value or u""
        rows.append(
            {
                "hwnd": int(hwnd or 0),
                "pid": pid,
                "title": title,
            }
        )
        return True

    callback = enum_proc(_callback)
    user32.EnumWindows(callback, None)
    return rows


def _enum_child_window_titles(parent_hwnd):
    from ctypes import wintypes

    user32 = ctypes.WinDLL("user32", use_last_error=True)
    enum_proc = ctypes.WINFUNCTYPE(
        ctypes.c_bool, ctypes.c_void_p, ctypes.c_void_p
    )
    user32.EnumChildWindows.argtypes = [
        ctypes.c_void_p,
        enum_proc,
        ctypes.c_void_p,
    ]
    user32.EnumChildWindows.restype = ctypes.c_bool
    user32.GetWindowTextLengthW.argtypes = [ctypes.c_void_p]
    user32.GetWindowTextLengthW.restype = ctypes.c_int
    user32.GetWindowTextW.argtypes = [
        ctypes.c_void_p,
        ctypes.c_wchar_p,
        ctypes.c_int,
    ]
    user32.GetWindowTextW.restype = ctypes.c_int
    rows = []

    def _callback(hwnd, _lparam):
        length = int(user32.GetWindowTextLengthW(hwnd) or 0)
        if length > 0:
            buffer = ctypes.create_unicode_buffer(length + 2)
            user32.GetWindowTextW(hwnd, buffer, length + 1)
            title = buffer.value or u""
            if title:
                rows.append(
                    {
                        "hwnd": int(hwnd or 0),
                        "title": title,
                    }
                )
        return True

    callback = enum_proc(_callback)
    user32.EnumChildWindows(
        ctypes.c_void_p(int(parent_hwnd)), callback, None
    )
    return rows


def _user_original_windows():
    target = _norm_text_path(USER_ORIGINAL_DWG)
    result = []
    seen = set()
    for item in _enum_top_windows():
        if target in _norm_text_path(item.get("title")):
            result.append(item)
            seen.add(int(item.get("hwnd") or 0))
        for child in _enum_child_window_titles(item.get("hwnd")):
            if target in _norm_text_path(child.get("title")):
                key = int(child.get("hwnd") or 0)
                if key not in seen:
                    seen.add(key)
                    result.append(
                        {
                            "hwnd": key,
                            "pid": int(item.get("pid") or 0),
                            "title": child.get("title") or u"",
                        }
                    )
    return result


def _pid_for_hwnd(hwnd):
    from ctypes import wintypes

    user32 = ctypes.WinDLL("user32", use_last_error=True)
    user32.GetWindowThreadProcessId.argtypes = [
        ctypes.c_void_p,
        ctypes.POINTER(wintypes.DWORD),
    ]
    user32.GetWindowThreadProcessId.restype = wintypes.DWORD
    pid_value = wintypes.DWORD(0)
    user32.GetWindowThreadProcessId(
        ctypes.c_void_p(int(hwnd)), ctypes.byref(pid_value)
    )
    return int(pid_value.value)


def _terminate_pid(pid):
    from ctypes import wintypes

    kernel32 = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel32.OpenProcess.argtypes = [
        wintypes.DWORD,
        wintypes.BOOL,
        wintypes.DWORD,
    ]
    kernel32.OpenProcess.restype = wintypes.HANDLE
    kernel32.TerminateProcess.argtypes = [
        wintypes.HANDLE,
        wintypes.UINT,
    ]
    kernel32.TerminateProcess.restype = wintypes.BOOL
    kernel32.CloseHandle.argtypes = [wintypes.HANDLE]
    kernel32.CloseHandle.restype = wintypes.BOOL
    process = kernel32.OpenProcess(0x0001 | 0x0400, False, int(pid))
    if not process:
        return False
    try:
        return bool(kernel32.TerminateProcess(process, 99))
    finally:
        kernel32.CloseHandle(process)


def _wait_pid_exit(pid, timeout=10.0):
    deadline = time.time() + float(timeout)
    while time.time() < deadline:
        if int(pid) not in _acad_process_ids():
            return True
        time.sleep(0.15)
    return int(pid) not in _acad_process_ids()


class _IsolatedApp(object):
    """COM proxy that kills only its own isolated AutoCAD on a hung call."""

    def __init__(self, raw_app, pid, default_timeout=240.0):
        self.raw_app = raw_app
        self.pid = int(pid)
        self.default_timeout = float(default_timeout)
        self.kill_count = 0

    def _wrap(self, value):
        if (
            value is not None
            and hasattr(value, "ptr")
            and hasattr(value, "get")
            and hasattr(value, "call")
        ):
            return _IsolatedApp(value, self.pid, self.default_timeout)
        if isinstance(value, list):
            return [self._wrap(item) for item in value]
        if isinstance(value, tuple):
            return tuple(self._wrap(item) for item in value)
        return value

    def _watch(self, operation, timeout=None):
        budget = self.default_timeout if timeout is None else float(timeout)
        fired = [False]

        def _trip():
            fired[0] = True
            self.kill_count += 1
            _terminate_pid(self.pid)

        timer = threading.Timer(max(0.2, budget), _trip)
        timer.daemon = True
        timer.start()
        try:
            value = operation()
            if fired[0]:
                raise RuntimeError(
                    u"COM call exceeded %.1fs; isolated AutoCAD PID %d "
                    u"was terminated" % (budget, self.pid)
                )
            return self._wrap(value)
        finally:
            timer.cancel()

    def get(self, name):
        return self._watch(lambda: self.raw_app.get(name))

    def call(self, name, *args):
        safe_args = [
            item.raw_app if isinstance(item, _IsolatedApp) else item
            for item in args
        ]
        return self._watch(
            lambda: self.raw_app.call(name, *safe_args)
        )

    def call_timeout(self, name, args, timeout):
        safe_args = [
            item.raw_app if isinstance(item, _IsolatedApp) else item
            for item in list(args)
        ]
        return self._watch(
            lambda: self.raw_app.call(name, *safe_args),
            timeout=timeout,
        )

    def put(self, name, value):
        safe_value = (
            value.raw_app if isinstance(value, _IsolatedApp) else value
        )
        return self._watch(
            lambda: self.raw_app.put(name, safe_value)
        )


def _bind_runtime_to_isolated_app(runtime, app):
    ac = runtime.ac
    if not hasattr(ac, "_COM_APP") or not hasattr(ac, "_COM_DOC"):
        raise RuntimeError(u"autocut module missing COM cache hooks")
    ac._COM_APP[0] = app
    if hasattr(ac, "_COM_ON"):
        ac._COM_ON[0] = True
    ac._COM_DOC[0] = None
    if hasattr(ac, "_COM_DOC_KEY"):
        ac._COM_DOC_KEY[0] = None
    try:
        active = app.get("ActiveDocument")
    except Exception:
        active = None
    ac._COM_DOC[0] = active


def _create_isolated_autocad(runtime):
    before_pids = _acad_process_ids()
    before_windows = _user_original_windows()
    acom = runtime.acom
    hr = acom.CoInitialize(None)
    hr_u = int(hr) & 0xFFFFFFFF
    if hr_u not in (0, 1, int(acom.RPC_E_CHANGED_MODE) & 0xFFFFFFFF):
        raise RuntimeError(u"CoInitialize failed hr=0x%08X" % hr_u)
    clsid = acom.GUID()
    hr = acom.CLSIDFromProgID(
        "AutoCAD.Application.17", ctypes.byref(clsid)
    )
    if hr != 0:
        raise RuntimeError(
            u"CLSIDFromProgID(AutoCAD.Application.17) failed hr=0x%08X"
            % (int(hr) & 0xFFFFFFFF)
        )
    ptr = ctypes.c_void_p()
    hr = acom.CoCreateInstance(
        ctypes.byref(clsid),
        None,
        acom.CLSCTX_LOCAL_SERVER,
        ctypes.byref(acom.IID_IDispatch),
        ctypes.byref(ptr),
    )
    if hr != 0 or not ptr:
        raise RuntimeError(
            u"CoCreateInstance(AutoCAD.Application.17) failed hr=0x%08X"
            % (int(hr) & 0xFFFFFFFF)
        )
    raw_app = acom.Disp(ptr)
    info = {
        "created_new_process": False,
        "pid": 0,
        "hwnd": 0,
        "preexisting_acad_pids": list(before_pids),
        "user_original_windows_before": list(before_windows),
        "visible_before": None,
        "document_count_before": None,
        "active_document_before": u"",
    }
    pid = 0
    try:
        hwnd = int(raw_app.get("HWND") or 0)
        pid = _pid_for_hwnd(hwnd) if hwnd else 0
        info["hwnd"] = hwnd
        info["pid"] = pid
        if not pid or pid in before_pids:
            raise RuntimeError(
                u"refusing test: CoCreateInstance did not create a new "
                u"isolated AutoCAD process (pid=%r, preexisting=%r)"
                % (pid, before_pids)
            )
        info["created_new_process"] = True
        try:
            visible = raw_app.get("Visible")
            info["visible_before"] = None if visible is None else bool(visible)
        except Exception:
            info["visible_before"] = None
        try:
            docs = raw_app.get("Documents")
            count = int(docs.get("Count") or 0)
            info["document_count_before"] = count
            active = raw_app.get("ActiveDocument")
            if active is not None:
                try:
                    full = active.get("FullName")
                except Exception:
                    full = u""
                info["active_document_before"] = u"%s" % (full or u"")
        except Exception as exc:
            info["document_state_error"] = u"%s" % (exc,)
        # A brand-new hidden instance must not have a user drawing open.
        if info["active_document_before"]:
            _terminate_pid(pid)
            raise RuntimeError(
                u"refusing test: isolated AutoCAD had an active document: %s"
                % info["active_document_before"]
            )
        return _IsolatedApp(raw_app, pid), info
    except Exception:
        if info.get("created_new_process") and pid:
            _terminate_pid(pid)
        else:
            raw_app.release()
        raise


def _shutdown_isolated_autocad(app):
    info = {
        "attempted": False,
        "ok": False,
        "pid": int(app.pid),
        "quit_error": u"",
        "terminated_after_quit": False,
    }
    if app is None:
        info["ok"] = True
        return info
    info["attempted"] = True
    try:
        app.call_timeout("Quit", [], 15.0)
    except Exception as exc:
        info["quit_error"] = u"%s" % (exc,)
    if _wait_pid_exit(app.pid, timeout=8.0):
        info["ok"] = True
        return info
    info["terminated_after_quit"] = _terminate_pid(app.pid)
    info["ok"] = bool(
        info["terminated_after_quit"]
        and _wait_pid_exit(app.pid, timeout=5.0)
    )
    return info


def _open_document_paths_safe(app, warnings):
    start = len(warnings)
    paths = golden._list_open_docs(app, warnings)
    changed = warnings[start:]
    ok = not any(
        u"could not list open documents" in (u"%s" % (item,))
        for item in changed
    )
    return paths, bool(ok)


def _run_process(argv, timeout=120.0):
    process = subprocess.Popen(
        argv,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
    )
    timed_out = False
    try:
        stdout_bytes, stderr_bytes = process.communicate(
            timeout=float(timeout)
        )
    except subprocess.TimeoutExpired:
        timed_out = True
        process.kill()
        stdout_bytes, stderr_bytes = process.communicate()
    return {
        "argv": list(argv),
        "returncode": int(process.returncode)
        if process.returncode is not None else -1,
        "timed_out": bool(timed_out),
        "stdout": (stdout_bytes or b"").decode("utf-8", "replace"),
        "stderr": (stderr_bytes or b"").decode("utf-8", "replace"),
    }


def _run_selfcheck():
    host_path = os.path.join(PROJECT_ROOT, "dist", u"CAD插件.exe")
    build_dll = os.path.join(PROJECT_ROOT, "build", "PureCS.Engine.dll")
    errors = []
    result = {
        "host_path": host_path,
        "build_dll": build_dll,
        "exit_code": -1,
        "stdout": u"",
        "stderr": u"",
        "ok": False,
        "engine_dll": u"",
        "engine_sha256": u"",
        "engine_readonly": False,
        "build_sha256": u"",
        "released_sha256": u"",
        "errors": errors,
    }
    if not os.path.isfile(host_path):
        errors.append(u"missing host executable: %s" % host_path)
        return result
    if not os.path.isfile(build_dll):
        errors.append(u"missing build engine DLL: %s" % build_dll)
        return result
    proc = _run_process([host_path, "--selfcheck"], timeout=90.0)
    result["exit_code"] = proc["returncode"]
    result["stdout"] = proc["stdout"]
    result["stderr"] = proc["stderr"]
    if proc["timed_out"]:
        errors.append(u"CAD插件.exe --selfcheck timed out")
    if proc["returncode"] != 0:
        errors.append(u"CAD插件.exe --selfcheck exit=%d" % proc["returncode"])
    for line in proc["stdout"].splitlines():
        text = line.strip()
        if text.startswith("ENGINE_DLL="):
            result["engine_dll"] = text.split("=", 1)[1].strip()
        elif text.startswith("ENGINE_SHA256="):
            result["engine_sha256"] = text.split("=", 1)[1].strip().upper()
        elif text.startswith("ENGINE_READONLY="):
            result["engine_readonly"] = (
                text.split("=", 1)[1].strip().lower() == "true"
            )
    result["build_sha256"] = _sha256_file(build_dll)
    engine_dll = result["engine_dll"]
    if engine_dll and os.path.isfile(engine_dll):
        result["released_sha256"] = _sha256_file(engine_dll)
    else:
        errors.append(u"released engine DLL not found: %r" % engine_dll)
    if "PURECS_HOST_SELFCHECK=OK" not in proc["stdout"]:
        errors.append(u"selfcheck marker missing")
    if not result["engine_readonly"]:
        errors.append(u"released engine DLL is not read-only")
    if result["engine_sha256"] != result["build_sha256"]:
        errors.append(
            u"selfcheck SHA256 != build SHA256: %s vs %s"
            % (result["engine_sha256"], result["build_sha256"])
        )
    if result["released_sha256"] != result["build_sha256"]:
        errors.append(
            u"released SHA256 != build SHA256: %s vs %s"
            % (result["released_sha256"], result["build_sha256"])
        )
    result["ok"] = not errors
    return result


def _prepare_engine_dll(run_root, selfcheck):
    build_dll = os.path.join(
        PROJECT_ROOT, "build", "PureCS.Engine.dll"
    )
    info = {
        "mode": u"",
        "engine_dll": u"",
        "build_dll": build_dll,
        "build_sha256": u"",
        "loaded_sha256": u"",
        "readonly": False,
        "fallback_reason": u"",
        "errors": [],
        "ok": False,
    }
    if not os.path.isfile(build_dll):
        info["errors"].append(
            u"missing build engine DLL: %s" % build_dll
        )
        return info
    info["build_sha256"] = _sha256_file(build_dll)
    if selfcheck.get("ok"):
        info["mode"] = u"selfcheck_release"
        engine = selfcheck.get("engine_dll") or u""
        info["engine_dll"] = engine
    else:
        info["mode"] = u"build_copy_fallback"
        info["fallback_reason"] = u"selfcheck unavailable: %s" % (
            u"; ".join(selfcheck.get("errors") or [])
        )
        engine_dir = os.path.join(run_root, u"verified_engine")
        golden._ensure_dir(engine_dir)
        engine = os.path.join(engine_dir, u"PureCS.Engine.dll")
        shutil.copy2(build_dll, engine)
        try:
            os.chmod(engine, 0o444)
        except OSError:
            pass
        info["engine_dll"] = engine
    if not engine or not os.path.isfile(engine):
        info["errors"].append(u"engine DLL not available")
        return info
    info["loaded_sha256"] = _sha256_file(engine)
    try:
        info["readonly"] = not bool(
            os.stat(engine).st_mode & 0o200
        )
    except OSError:
        info["readonly"] = False
    if info["loaded_sha256"] != info["build_sha256"]:
        info["errors"].append(
            u"engine SHA256 != build SHA256: %s vs %s"
            % (info["loaded_sha256"], info["build_sha256"])
        )
    if info["mode"] == u"selfcheck_release" and not info["readonly"]:
        info["errors"].append(u"released engine DLL is not read-only")
    info["ok"] = bool(not info["errors"])
    return info


def _purecs_log_path():
    base_dir = os.environ.get("LOCALAPPDATA") or tempfile.gettempdir()
    return os.path.join(base_dir, "AutoCutCADPlugin", "logs", "purecs.log")


def _log_offset(path):
    if not path or not os.path.isfile(path):
        return 0
    return int(os.path.getsize(path))


def _read_log_since(path, offset):
    if not path or not os.path.isfile(path):
        return u""
    stream = open(path, "rb")
    try:
        size = os.fstat(stream.fileno()).st_size
        if offset > size:
            offset = 0
        stream.seek(offset)
        return stream.read().decode("utf-8", "replace")
    finally:
        stream.close()


def _parse_purecs_log(text, mode=u"region"):
    parsed = {
        "bh_json": None,
        "bh_json_error": u"",
        "bh_status": u"",
        "result_line": u"",
        "engine_initialized": False,
        "started_count": 0,
        "error_lines": [],
    }
    if not text:
        return parsed
    parsed["engine_initialized"] = (
        u"PureCS engine initialized" in text
    )
    if mode == u"full":
        parsed["started_count"] = int(
            text.count(u"PURECS_BH 无交互全图模式开始")
        )
    else:
        parsed["started_count"] = int(
            text.count(u"PURECS_BH_REQ 请求文件模式开始")
        )
    for line in text.splitlines():
        stripped = line.strip()
        if u"[ERROR]" in stripped:
            parsed["error_lines"].append(stripped)
        if u"RESULT changed=" in stripped:
            parsed["result_line"] = stripped
        match = re.search(
            r"BH_STATUS=(OK|FAILED|ERROR|CANCELED)\b", stripped
        )
        if match:
            parsed["bh_status"] = match.group(1)
    marker = u"BH_JSON="
    index = text.rfind(marker)
    if index >= 0:
        payload = text[index + len(marker):].lstrip()
        try:
            value, _end = json.JSONDecoder().raw_decode(payload)
            if isinstance(value, dict):
                parsed["bh_json"] = value
            else:
                parsed["bh_json_error"] = u"BH_JSON is not an object"
        except Exception as exc:
            parsed["bh_json_error"] = u"%s" % (exc,)
    return parsed


def _wait_bh_completion(log_path, offset, timeout=60.0, mode=u"region"):
    deadline = time.time() + float(timeout)
    last_text = u""
    while time.time() < deadline:
        last_text = _read_log_since(log_path, offset)
        parsed = _parse_purecs_log(last_text, mode=mode)
        status = parsed.get("bh_status")
        if status and (
            parsed.get("bh_json") is not None or status != u"OK"
        ):
            return last_text, parsed
        time.sleep(0.20)
    return last_text, _parse_purecs_log(last_text, mode=mode)


def _read_cmdactive(ctx):
    doc = ctx.doc
    if hasattr(doc, "call"):
        value = doc.call("GetVariable", "CMDACTIVE")
    else:
        getter = getattr(doc, "GetVariable", None)
        if not callable(getter):
            return None
        value = getter("CMDACTIVE")
    try:
        return int(value)
    except (TypeError, ValueError):
        return None


def _wait_cmdactive_zero(ctx, timeout=5.0):
    deadline = time.time() + float(timeout)
    value = None
    while time.time() < deadline:
        value = _read_cmdactive(ctx)
        if value == 0:
            return value
        time.sleep(0.15)
    return value


def _build_sysvars_lisp():
    names = u" ".join(u'"%s"' % name for name in SYSVAR_NAMES)
    return u"""((lambda (/ *error* olderr out f nm v)
  (setq olderr *error* out "@OUT@" f nil)
  (defun *error* (msg)
    (if f (vl-catch-all-apply 'close (list f)))
    (setq f (vl-catch-all-apply 'open (list out "a")))
    (if (and f (not (vl-catch-all-error-p f)))
      (progn
        (write-line (strcat "#ERR|" (vl-princ-to-string msg)) f)
        (write-line "#DONE" f)
        (close f)
        (setq f nil)))
    (setq *error* olderr)
    (princ))
  (setq f (open out "w"))
  (if f
    (progn
      (foreach nm (list @NAMES@)
        (setq v (vl-catch-all-apply 'getvar (list nm)))
        (if (vl-catch-all-error-p v)
          (write-line
            (strcat "SVE|" nm "|" (vl-princ-to-string
              (vl-catch-all-error-message v)))
            f)
          (write-line
            (strcat "SV|" nm "|" (vl-princ-to-string v))
            f)))
      (write-line "#DONE" f)
      (close f)
      (setq f nil)))
  (setq *error* olderr)
  (princ)))""".replace("@NAMES@", names)


def _coerce_sysvar_value(text):
    raw = (u"%s" % (text,)).strip()
    if re.match(r"^[+-]?\d+$", raw):
        try:
            return int(raw)
        except ValueError:
            pass
    if re.match(r"^[+-]?(?:\d+\.\d*|\.\d+)(?:[eE][+-]?\d+)?$", raw):
        try:
            return float(raw)
        except ValueError:
            pass
    return raw


def _read_sysvars(ctx):
    text = ctx.run_lisp(
        _build_sysvars_lisp(), u"bh_sysvars", timeout=30.0
    )
    values = {}
    errors = {}
    for line in text.splitlines():
        if line.startswith(u"SV|"):
            parts = line.split(u"|", 2)
            if len(parts) == 3:
                values[parts[1]] = _coerce_sysvar_value(parts[2])
        elif line.startswith(u"SVE|"):
            parts = line.split(u"|", 2)
            if len(parts) == 3:
                errors[parts[1]] = parts[2]
    return {
        "values": values,
        "errors": errors,
        "complete": all(name in values for name in SYSVAR_NAMES),
    }


def _build_dim_points_lisp():
    return u"""((lambda (/ *error* olderr oldz out f ss i n e ed h gc p)
  (setq olderr *error* oldz nil out "@OUT@" f nil)
  (defun *error* (msg)
    (if f (vl-catch-all-apply 'close (list f)))
    (setq f (vl-catch-all-apply 'open (list out "a")))
    (if (and f (not (vl-catch-all-error-p f)))
      (progn
        (write-line (strcat "#ERR|" (vl-princ-to-string msg)) f)
        (write-line "#DONE" f)
        (close f)
        (setq f nil)))
    (if oldz (vl-catch-all-apply 'setvar (list "DIMZIN" oldz)))
    (setq *error* olderr)
    (princ))
  (setq oldz (vl-catch-all-apply 'getvar (list "DIMZIN")))
  (if (vl-catch-all-error-p oldz) (setq oldz nil))
  (if oldz
    (vl-catch-all-apply 'setvar (list "DIMZIN" 0)))
  (setq f (open out "w"))
  (if f
    (progn
      (setq ss (ssget "_X" '((0 . "DIMENSION") (410 . "Model"))))
      (if ss
        (progn
          (setq i 0 n (sslength ss))
          (while (< i n)
            (setq e (ssname ss i)
                  ed (entget e)
                  h (cdr (assoc 5 ed)))
            (if (null h) (setq h ""))
            (foreach gc '(10 11 12 13 14 15 16)
              (setq p (cdr (assoc gc ed)))
              (if (and p (listp p) (>= (length p) 2))
                (write-line
                  (strcat
                    "DP|" h "|" (itoa gc) "|"
                    (rtos (float (car p)) 2 12) ","
                    (rtos (float (cadr p)) 2 12) ","
                    (rtos
                      (if (caddr p) (float (caddr p)) 0.0)
                      2 12))
                  f)))
            (setq i (1+ i)))))
      (write-line "#DONE" f)
      (close f)
      (setq f nil)))
  (if oldz
    (vl-catch-all-apply 'setvar (list "DIMZIN" oldz)))
  (setq *error* olderr)
  (princ)))"""


def _read_dim_points(ctx, tag):
    text = ctx.run_lisp(
        _build_dim_points_lisp(),
        u"bh_dim_points_%s" % tag,
        timeout=90.0,
    )
    warnings = []
    points = {}
    for line in text.splitlines():
        if not line.startswith(u"DP|"):
            continue
        parts = line.split(u"|")
        if len(parts) < 4:
            warnings.append(u"short dimension point line: %r" % line)
            continue
        handle = parts[1].strip().upper()
        code = parts[2].strip()
        vector = golden._parse_vec3(
            parts[3],
            warnings,
            u"dimension %s point %s" % (handle, code),
        )
        if vector is None:
            continue
        points.setdefault(handle, {})[code] = vector
    return {
        "dimension_points": points,
        "dimension_count": len(points),
        "parse_warnings": warnings,
    }


def _build_model_index_lisp():
    return u"""((lambda (/ *error* olderr out f ss i n e ed h ty lay)
  (setq olderr *error* out "@OUT@" f nil)
  (defun *error* (msg)
    (if f (vl-catch-all-apply 'close (list f)))
    (setq f (vl-catch-all-apply 'open (list out "a")))
    (if (and f (not (vl-catch-all-error-p f)))
      (progn
        (write-line (strcat "#ERR|" (vl-princ-to-string msg)) f)
        (write-line "#DONE" f)
        (close f)
        (setq f nil)))
    (setq *error* olderr)
    (princ))
  (setq f (open out "w"))
  (if f
    (progn
      (setq ss (ssget "_X" '((410 . "Model"))))
      (if ss
        (progn
          (setq i 0 n (sslength ss))
          (while (< i n)
            (setq e (ssname ss i)
                  ed (entget e)
                  h (cdr (assoc 5 ed))
                  ty (cdr (assoc 0 ed))
                  lay (cdr (assoc 8 ed)))
            (if (null h) (setq h ""))
            (if (null ty) (setq ty ""))
            (if (null lay) (setq lay ""))
            (write-line (strcat "MI|" h "|" ty "|" lay) f)
            (setq i (1+ i)))))
      (write-line "#DONE" f)
      (close f)
      (setq f nil)))
  (setq *error* olderr)
  (princ)))"""


def _read_model_index(ctx, tag):
    text = ctx.run_lisp(
        _build_model_index_lisp(),
        u"bh_model_index_%s" % tag,
        timeout=90.0,
    )
    mapping = {}
    warnings = []
    for line in text.splitlines():
        if not line.startswith(u"MI|"):
            continue
        parts = line.split(u"|")
        if len(parts) < 4:
            warnings.append(u"short model entity line: %r" % line)
            continue
        handle = parts[1].strip().upper()
        if handle in mapping:
            warnings.append(u"duplicate model handle: %s" % handle)
            continue
        mapping[handle] = {
            "dxf_type": parts[2].strip(),
            "layer": parts[3],
        }
    return {
        "entities": mapping,
        "entity_count": len(mapping),
        "parse_warnings": warnings,
    }


def _snapshot_bh_with_handles(ctx, clean_layer, tag):
    text = ctx.run_lisp(
        golden._build_bh_snapshot_lisp(clean_layer),
        u"bh_snapshot_%s" % tag,
        timeout=120.0,
    )
    parse_warnings = []
    dimensions = []
    total = 0
    eligible_total = 0
    by_type = {}
    eligible_by_type = {}
    closed_handles = []
    for line in text.splitlines():
        if line.startswith(u"D|"):
            row = golden._parse_dimension_line(line, parse_warnings)
            if row is not None:
                dimensions.append(row)
        elif line.startswith(u"C|"):
            parts = line.split(u"|")
            if len(parts) < 6:
                parse_warnings.append(
                    u"short closed curve line: %r" % line
                )
                continue
            handle = parts[1].strip().upper()
            etype = parts[2].strip()
            if parts[4].strip() != u"1":
                continue
            total += 1
            by_type[etype] = by_type.get(etype, 0) + 1
            if handle:
                closed_handles.append(handle)
            if parts[5].strip() == u"1":
                eligible_total += 1
                eligible_by_type[etype] = (
                    eligible_by_type.get(etype, 0) + 1
                )
    snapshot = {
        "dimensions": dimensions,
        "dimension_count": len(dimensions),
        "closed_curves": {
            "total": total,
            "eligible_total": eligible_total,
            "by_type": by_type,
            "eligible_by_type": eligible_by_type,
        },
        "parse_warnings": parse_warnings,
    }
    return {
        "snapshot": snapshot,
        "closed_handles": sorted(set(closed_handles)),
    }


def _capture_bundle(ctx, clean_layer, tag):
    main = _snapshot_bh_with_handles(ctx, clean_layer, tag)
    return {
        "snapshot": main["snapshot"],
        "closed_handles": main["closed_handles"],
        "dimension_points": _read_dim_points(ctx, tag),
        "model_index": _read_model_index(ctx, tag),
        "captured_at": _utc_now(),
    }


def _snapshot_payload(bundle, dwg_name, snapshot_name):
    snapshot = bundle["snapshot"]
    return {
        "schema": golden.SCHEMA_BH_DIMS,
        "dwg": dwg_name,
        "snapshot": snapshot_name,
        "captured_at": bundle.get("captured_at") or _utc_now(),
        "dimensions": snapshot["dimensions"],
        "dimension_count": snapshot["dimension_count"],
        "closed_curves": snapshot["closed_curves"],
        "parse_warnings": snapshot["parse_warnings"],
    }


def _build_cname_probe_lisp():
    return u"""((lambda (/ *error* olderr out f c)
  (setq olderr *error* out "@OUT@" f nil)
  (defun *error* (msg)
    (if f (vl-catch-all-apply 'close (list f)))
    (setq f (vl-catch-all-apply 'open (list out "a")))
    (if (and f (not (vl-catch-all-error-p f)))
      (progn
        (write-line (strcat "#ERR|" (vl-princ-to-string msg)) f)
        (write-line "#DONE" f)
        (close f)
        (setq f nil)))
    (setq *error* olderr)
    (princ))
  (setq c (vl-catch-all-apply 'getcname (list "PURECS_BH")))
  (if (or (vl-catch-all-error-p c) (/= (type c) 'STR))
    (setq c ""))
  (setq f (open out "w"))
  (if f
    (progn
      (write-line (strcat "PURECS_CNAME|" c) f)
      (write-line "#DONE" f)
      (close f)
      (setq f nil)))
  (setq *error* olderr)
  (princ)))"""


def _send_cad_command(ctx, command, timeout=600.0):
    ctx.ensure_active()
    doc = ctx.doc
    call_timeout = getattr(doc, "call_timeout", None)
    if call_timeout is not None:
        call_timeout("SendCommand", [command], timeout)
    else:
        doc.call("SendCommand", command)


def _netload_engine(ctx, dll_path, log_path, allow_already_loaded=False):
    load_offset = _log_offset(log_path)
    lisp_path = dll_path.replace(u"\\", u"/").replace(u'"', u'\\"')
    command = u'(command "_.NETLOAD" "%s")(princ)\n' % lisp_path
    error = u""
    try:
        _send_cad_command(ctx, command, timeout=120.0)
    except Exception as exc:
        error = u"%s" % (exc,)
    time.sleep(0.40)
    probe_text = u""
    cname = u""
    if not error:
        try:
            probe_text = ctx.run_lisp(
                _build_cname_probe_lisp(),
                u"bh_cname_probe",
                timeout=30.0,
            )
        except Exception as exc:
            error = u"%s" % (exc,)
        for line in probe_text.splitlines():
            if line.startswith(u"PURECS_CNAME|"):
                cname = line.split(u"|", 1)[1].strip()
    log_text = _read_log_since(log_path, load_offset)
    log_parsed = _parse_purecs_log(log_text)
    init_seen = bool(log_parsed.get("engine_initialized"))
    loaded_here = bool(cname or init_seen)
    loaded = bool(loaded_here or allow_already_loaded)
    if not loaded and not error:
        error = u"NETLOAD did not register PURECS_BH and no init log"
    return {
        "ok": bool(loaded and not error),
        "command": command.strip(),
        "error": error,
        "purcs_cname": cname,
        "engine_initialized_log": init_seen,
        "loaded_here": loaded_here,
        "already_loaded_allowed": bool(allow_already_loaded),
        "log_excerpt": log_text[-4000:],
    }


def _close_escaped(command_text):
    return (u"%s" % (command_text,)).replace(u"\n", u"\\n")


def _dimension_map(snapshot):
    mapping = {}
    for row in snapshot.get("dimensions") or []:
        handle = (u"%s" % (row.get("handle") or u"")).strip().upper()
        if handle:
            mapping[handle] = row
    return mapping


def _point_distance(left, right):
    if left is None or right is None:
        return None
    count = min(len(left), len(right), 3)
    total = 0.0
    for index in range(count):
        delta = float(left[index]) - float(right[index])
        total += delta * delta
    return math.sqrt(total)


def _compare_dimension_snapshots(before, after):
    before_map = _dimension_map(before)
    after_map = _dimension_map(after)
    added = sorted(set(after_map.keys()) - set(before_map.keys()))
    removed = sorted(set(before_map.keys()) - set(after_map.keys()))
    metadata_changes = []
    bbox_presence_changes = []
    measurement_presence_changes = []
    max_bbox_displacement = 0.0
    max_measurement_delta = 0.0
    for handle in sorted(set(before_map.keys()) & set(after_map.keys())):
        left = before_map[handle]
        right = after_map[handle]
        for field in (
            u"layer",
            u"dxf_type",
            u"object_name",
            u"color",
        ):
            if left.get(field) != right.get(field):
                metadata_changes.append(
                    {
                        "handle": handle,
                        "field": field,
                        "before": left.get(field),
                        "after": right.get(field),
                    }
                )
        left_bbox = left.get(u"bbox")
        right_bbox = right.get(u"bbox")
        if (left_bbox is None) != (right_bbox is None):
            bbox_presence_changes.append(handle)
        elif left_bbox is not None and right_bbox is not None:
            for corner in (u"ll", u"ur"):
                distance = _point_distance(
                    left_bbox.get(corner), right_bbox.get(corner)
                )
                if distance is not None and distance > max_bbox_displacement:
                    max_bbox_displacement = distance
        left_measurement = left.get(u"measurement")
        right_measurement = right.get(u"measurement")
        if (left_measurement is None) != (
            right_measurement is None
        ):
            measurement_presence_changes.append(handle)
        elif (
            left_measurement is not None
            and right_measurement is not None
        ):
            delta = abs(
                float(left_measurement) - float(right_measurement)
            )
            if delta > max_measurement_delta:
                max_measurement_delta = delta
    bh_tol = float(getattr(golden, "BH_TOLERANCE_MM", 1.0e-9))
    ok = (
        not added
        and not removed
        and not metadata_changes
        and not bbox_presence_changes
        and not measurement_presence_changes
        and max_bbox_displacement <= bh_tol
        and max_measurement_delta <= bh_tol
    )
    return {
        "ok": bool(ok),
        "before_count": len(before_map),
        "after_count": len(after_map),
        "added_handles": added,
        "removed_handles": removed,
        "metadata_changes": metadata_changes,
        "bbox_presence_changes": bbox_presence_changes,
        "measurement_presence_changes": measurement_presence_changes,
        "max_bbox_displacement": max_bbox_displacement,
        "max_measurement_delta": max_measurement_delta,
    }


def _compare_dimension_points(before_points, after_points):
    before_map = before_points.get("dimension_points") or {}
    after_map = after_points.get("dimension_points") or {}
    added_handles = sorted(
        set(after_map.keys()) - set(before_map.keys())
    )
    removed_handles = sorted(
        set(before_map.keys()) - set(after_map.keys())
    )
    point_presence_changes = []
    max_displacement = 0.0
    compared_points = 0
    for handle in sorted(set(before_map.keys()) & set(after_map.keys())):
        left_codes = before_map[handle]
        right_codes = after_map[handle]
        for code in sorted(set(left_codes.keys()) | set(right_codes.keys())):
            left = left_codes.get(code)
            right = right_codes.get(code)
            if left is None or right is None:
                point_presence_changes.append(
                    {
                        "handle": handle,
                        "code": code,
                        "before": left,
                        "after": right,
                    }
                )
                continue
            compared_points += 1
            distance = _point_distance(left, right)
            if distance is not None and distance > max_displacement:
                max_displacement = distance
    bh_tol = float(getattr(golden, "BH_TOLERANCE_MM", 1.0e-9))
    ok = (
        not added_handles
        and not removed_handles
        and not point_presence_changes
        and max_displacement <= bh_tol
    )
    return {
        "ok": bool(ok),
        "handles_before": len(before_map),
        "handles_after": len(after_map),
        "compared_points": compared_points,
        "added_handles": added_handles,
        "removed_handles": removed_handles,
        "point_presence_changes": point_presence_changes,
        "max_displacement": max_displacement,
    }


def _compare_model_indexes(before_index, after_index):
    before_map = before_index.get("entities") or {}
    after_map = after_index.get("entities") or {}
    added = sorted(set(after_map.keys()) - set(before_map.keys()))
    removed = sorted(set(before_map.keys()) - set(after_map.keys()))
    changed = []
    for handle in sorted(set(before_map.keys()) & set(after_map.keys())):
        if before_map[handle] != after_map[handle]:
            changed.append(
                {
                    "handle": handle,
                    "before": before_map[handle],
                    "after": after_map[handle],
                }
            )
    return {
        "ok": bool(not added and not removed and not changed),
        "before_count": len(before_map),
        "after_count": len(after_map),
        "added_handles": added,
        "removed_handles": removed,
        "changed_entities": changed,
    }


def _compare_closed_state(before, after):
    before_closed = before.get("closed_curves") or {}
    after_closed = after.get("closed_curves") or {}
    before_handles = set(before.get("closed_handles") or [])
    after_handles = set(after.get("closed_handles") or [])
    added_handles = sorted(after_handles - before_handles)
    removed_handles = sorted(before_handles - after_handles)
    delta = int(after_closed.get("total", 0)) - int(
        before_closed.get("total", 0)
    )
    eligible_delta = int(
        after_closed.get("eligible_total", 0)
    ) - int(before_closed.get("eligible_total", 0))
    return {
        "before": copy.deepcopy(before_closed),
        "after": copy.deepcopy(after_closed),
        "closed_added": delta,
        "eligible_closed_added": eligible_delta,
        "closed_handles_added": added_handles,
        "closed_handles_removed": removed_handles,
    }


def _compare_sysvars(before, after):
    before_values = before.get("values") if isinstance(before, dict) else {}
    after_values = after.get("values") if isinstance(after, dict) else {}
    mismatches = {}
    for name in SYSVAR_NAMES:
        left = before_values.get(name)
        right = after_values.get(name)
        if left != right:
            mismatches[name] = {"before": left, "after": right}
    return {
        "ok": bool(
            not mismatches
            and before.get("complete")
            and after.get("complete")
        ),
        "before": copy.deepcopy(before_values),
        "after": copy.deepcopy(after_values),
        "errors_before": copy.deepcopy(before.get("errors") or {}),
        "errors_after": copy.deepcopy(after.get("errors") or {}),
        "mismatches": mismatches,
    }


def _points_within_tol(before_points, after_points, tol):
    if before_points is None and after_points is None:
        return True, 0.0
    if before_points is None or after_points is None:
        return False, None
    keys = set(before_points.keys()) | set(after_points.keys())
    max_dist = 0.0
    for code in keys:
        left = before_points.get(code)
        right = after_points.get(code)
        if left is None or right is None:
            return False, None
        dist = _point_distance(left, right)
        if dist is None:
            return False, None
        if dist > max_dist:
            max_dist = dist
    return (max_dist <= tol), max_dist


def _focus_handle_report(before_bundle, after_bundle, undo_bundle):
    bh_tol = float(getattr(golden, "BH_TOLERANCE_MM", 1.0e-9))
    before_dims = _dimension_map(before_bundle["snapshot"])
    after_dims = _dimension_map(after_bundle["snapshot"])
    undo_dims = _dimension_map(undo_bundle["snapshot"])
    before_points = (
        before_bundle["dimension_points"].get("dimension_points") or {}
    ).get(FOCUS_HANDLE)
    after_points = (
        after_bundle["dimension_points"].get("dimension_points") or {}
    ).get(FOCUS_HANDLE)
    undo_points = (
        undo_bundle["dimension_points"].get("dimension_points") or {}
    ).get(FOCUS_HANDLE)
    eq_after, max_after = _points_within_tol(
        before_points, after_points, bh_tol
    )
    eq_undo, max_undo = _points_within_tol(
        before_points, undo_points, bh_tol
    )
    return {
        "handle": FOCUS_HANDLE,
        "present_before": bool(
            before_dims.get(FOCUS_HANDLE) or before_points
        ),
        "present_after": bool(
            after_dims.get(FOCUS_HANDLE) or after_points
        ),
        "present_after_undo": bool(
            undo_dims.get(FOCUS_HANDLE) or undo_points
        ),
        "before_dimension": copy.deepcopy(
            before_dims.get(FOCUS_HANDLE)
        ),
        "after_dimension": copy.deepcopy(
            after_dims.get(FOCUS_HANDLE)
        ),
        "after_undo_dimension": copy.deepcopy(
            undo_dims.get(FOCUS_HANDLE)
        ),
        "before_points": copy.deepcopy(before_points),
        "after_points": copy.deepcopy(after_points),
        "after_undo_points": copy.deepcopy(undo_points),
        "points_equal_before_after": bool(eq_after),
        "points_max_displacement_after": max_after,
        "points_equal_before_undo": bool(eq_undo),
        "points_max_displacement_undo": max_undo,
        "dimension_equal_before_after": (
            before_dims.get(FOCUS_HANDLE)
            == after_dims.get(FOCUS_HANDLE)
        ),
    }


def _load_json(path):
    with io.open(path, "r", encoding="utf-8") as handle:
        return json.load(handle)


def _write_json(path, payload):
    golden._write_json_atomic(path, payload)


def _reset_subdir(root, subdir):
    target = os.path.abspath(os.path.join(root, subdir))
    root_abs = os.path.abspath(root)
    if (
        target != root_abs
        and not target.startswith(root_abs + os.sep)
    ):
        raise RuntimeError(
            u"refusing to reset path outside output root: %s" % target
        )
    if os.path.isdir(target):
        shutil.rmtree(target, ignore_errors=True)
    os.makedirs(target)
    return target


def _run_golden_diff(expected, actual):
    if not os.path.isfile(expected):
        return {
            "ok": False,
            "returncode": 2,
            "stdout": u"",
            "stderr": u"missing baseline: %s" % expected,
        }
    proc = _run_process(
        [
            sys.executable,
            GOLDEN_DIFF_PATH,
            expected,
            actual,
            "--bh-tol",
            "0",
        ],
        timeout=60.0,
    )
    return {
        "ok": bool(proc["returncode"] == 0 and not proc["timed_out"]),
        "returncode": proc["returncode"],
        "stdout": proc["stdout"],
        "stderr": proc["stderr"],
    }


def _extract_result_counts(result):
    if not isinstance(result, dict):
        return {}
    return dict(
        (key, result.get(key)) for key in RESULT_COUNT_KEYS
    )


def _compare_result_counts(actual_result, baseline_result):
    actual_counts = _extract_result_counts(actual_result)
    baseline_counts = _extract_result_counts(baseline_result)
    mismatches = {}
    for key in RESULT_COUNT_KEYS:
        if actual_counts.get(key) != baseline_counts.get(key):
            mismatches[key] = {
                "actual": actual_counts.get(key),
                "baseline": baseline_counts.get(key),
            }
    return {
        "ok": bool(not mismatches),
        "actual": actual_counts,
        "baseline": baseline_counts,
        "mismatches": mismatches,
    }


def _compare_closed_with_baseline(actual_after_payload, baseline_after_payload, actual_before_bundle, baseline_before_payload):
    actual_after = copy.deepcopy(actual_after_payload.get("closed_curves"))
    baseline_after = copy.deepcopy(
        baseline_after_payload.get("closed_curves")
    )
    actual_before = copy.deepcopy(
        actual_before_bundle["snapshot"].get("closed_curves")
    )
    baseline_before = copy.deepcopy(
        baseline_before_payload.get("closed_curves")
    )
    actual_added = int((actual_after or {}).get("total", 0)) - int(
        (actual_before or {}).get("total", 0)
    )
    baseline_added = int((baseline_after or {}).get("total", 0)) - int(
        (baseline_before or {}).get("total", 0)
    )
    return {
        "ok": bool(
            actual_after == baseline_after
            and actual_added == baseline_added
        ),
        "actual_after": actual_after,
        "baseline_after": baseline_after,
        "actual_closed_added": actual_added,
        "baseline_closed_added": baseline_added,
    }


def _select_fixture_paths(fixture_dir, requested):
    available = {}
    for name in os.listdir(fixture_dir):
        if name.lower().endswith(".dwg"):
            available[name] = os.path.join(fixture_dir, name)
    if requested:
        selected = []
        for raw in requested:
            for token in (u"%s" % raw).split(u","):
                token = token.strip()
                if not token:
                    continue
                exact = [
                    path for name, path in available.items()
                    if name.lower() == token.lower()
                ]
                if len(exact) == 1:
                    matches = exact
                else:
                    matches = [
                        path for name, path in available.items()
                        if token.lower() in name.lower()
                    ]
                if len(matches) != 1:
                    raise RuntimeError(
                        u"fixture filter %r matched %d files"
                        % (token, len(matches))
                    )
                if matches[0] not in selected:
                    selected.append(matches[0])
        return selected
    selected = []
    for name in TARGET_DWGS:
        if name not in available:
            raise RuntimeError(
                u"required fixture missing: %s" % os.path.join(
                    fixture_dir, name
                )
            )
        selected.append(available[name])
    return selected


def _with_tracked_temp_doc(
    runtime,
    app,
    orig_path,
    stage_label,
    callback,
    close_info,
):
    temp_dir = tempfile.mkdtemp(
        prefix="v2_golden_doc_%s_" % stage_label,
        dir=runtime.run_root,
    )
    temp_path = os.path.join(temp_dir, os.path.basename(orig_path))
    doc = None
    close_info["temp_dir"] = temp_dir
    close_info["temp_path"] = temp_path
    try:
        shutil.copy2(orig_path, temp_path)
        close_info["source_sha256"] = _sha256_file(orig_path)
        close_info["copy_sha256"] = _sha256_file(temp_path)
        doc = golden._open_temp_doc(runtime, app, temp_path)
        if doc is not None:
            _bind_runtime_to_isolated_app(runtime, app)
        close_info["opened"] = doc is not None
        return callback(doc, temp_path)
    finally:
        if doc is not None:
            close_info["close_false_ok"] = bool(
                golden._close_own_doc(runtime, app, doc, temp_path)
            )
        golden._safe_remove_path(
            temp_dir, runtime.run_root, runtime.warnings
        )
        close_info["temp_dir_removed"] = not os.path.exists(temp_dir)
        close_info["ok"] = bool(
            close_info.get("opened")
            and close_info.get("close_false_ok")
            and close_info.get("temp_dir_removed")
        )


def _bh_req_dir():
    base = os.environ.get("LOCALAPPDATA") or os.path.join(
        os.path.expanduser("~"), "AppData", "Local"
    )
    return os.path.join(base, "AutoCutCADPlugin")


def _write_bh_req_file(best_color, region_handles, clean_layer, result_path):
    req_dir = _bh_req_dir()
    if not os.path.isdir(req_dir):
        os.makedirs(req_dir)
    req_path = os.path.join(req_dir, u"req_bh.json")
    if os.path.isfile(result_path):
        try:
            os.remove(result_path)
        except OSError:
            pass
    target_colors = []
    if best_color is not None:
        target_colors.append([int(best_color), 0])
    payload = {
        "closed_color": 2,
        "clean_layer": clean_layer,
        "target_colors": target_colors,
        "region_handles": [
            (u"%s" % (h or u"")).strip().upper()
            for h in (region_handles or [])
            if (u"%s" % (h or u"")).strip()
        ],
        "result_path": result_path,
    }
    _write_json(req_path, payload)
    return req_path


def _build_bh_region_command(best_color, region_handles, clean_layer, run_root):
    result_path = os.path.join(run_root, u"req_bh_result.json")
    _write_bh_req_file(best_color, region_handles, clean_layer, result_path)
    return u"PURECS_BH_REQ\n", result_path


def _verify_one_drawing(
    runtime,
    app,
    orig_path,
    dwg_name,
    folder,
    out_root,
    baseline_dir,
    dll_path,
    log_path,
    timeout,
    allow_already_loaded=False,
    mode=u"region",
):
    out_dir = _reset_subdir(out_root, folder)
    started = time.time()
    entry = {
        "dwg": dwg_name,
        "folder": folder,
        "orig_path": orig_path,
        "temp_copy_path": u"",
        "temp_close": {},
        "out_dir": out_dir,
        "ok": False,
        "errors": [],
        "checks": {},
        "timings": {},
        "netload": None,
        "sysvars": {},
        "bh_log": {},
        "dimensions": {},
        "dimension_points": {},
        "focus_handle": {},
        "closed": {},
        "result_vs_v2": {},
        "undo": {},
        "cmdactive_after_bh": None,
        "cmdactive_after_undo": None,
        "golden_diff": {},
    }

    def callback(doc, temp_path):
        entry["temp_copy_path"] = temp_path
        ctx = golden._DocContext(
            runtime, app, doc, temp_path, dwg_name
        )
        ctx.ensure_active()
        initial_sysvars = _read_sysvars(ctx)
        before_bundle = _capture_bundle(
            ctx, runtime.clean_layer, u"before"
        )
        layer_states = golden._read_layer_states(ctx)
        guard_layers = golden._guard_layers(layer_states)
        best_color, region_handles = (
            golden._scan_open_line_candidates(
                ctx,
                layer_states,
                list(guard_layers) + [runtime.clean_layer],
                max_count=200,
            )
        )
        before_run_sysvars = _read_sysvars(ctx)
        entry["sysvars"]["initial_before_netload"] = initial_sysvars
        entry["sysvars"]["before_run"] = before_run_sysvars

        netload = _netload_engine(
            ctx, dll_path, log_path, allow_already_loaded
        )
        entry["netload"] = netload

        run_log_offset = _log_offset(log_path)
        run_started = time.time()
        send_error = u""
        req_result_path = u""
        try:
            if mode == u"full":
                _send_cad_command(
                    ctx,
                    u"PURECS_BH\n",
                    timeout=float(timeout),
                )
            else:
                cmd_text, req_result_path = _build_bh_region_command(
                    best_color,
                    region_handles,
                    runtime.clean_layer,
                    runtime.run_root,
                )
                _send_cad_command(
                    ctx,
                    cmd_text,
                    timeout=float(timeout),
                )
        except Exception as exc:
            send_error = u"%s" % (exc,)
            try:
                golden._esc_recovery(runtime)
            except Exception:
                pass
        entry["timings"]["purcs_bh_send_seconds"] = (
            time.time() - run_started
        )
        log_text, log_parsed = _wait_bh_completion(
            log_path, run_log_offset, timeout=float(timeout), mode=mode
        )
        cmdactive_after_bh = _wait_cmdactive_zero(ctx, timeout=5.0)
        entry["cmdactive_after_bh"] = cmdactive_after_bh
        entry["checks"]["cmdactive_zero_after_bh"] = bool(
            cmdactive_after_bh == 0
        )
        if cmdactive_after_bh != 0:
            entry["errors"].append(
                u"CMDACTIVE=%r after PURECS_BH (expected 0)"
                % (cmdactive_after_bh,)
            )
            try:
                golden._esc_recovery(runtime)
            except Exception as exc:
                entry["errors"].append(
                    u"ESC recovery after CMDACTIVE failed: %s" % exc
                )
            entry["cmdactive_after_bh_esc"] = _wait_cmdactive_zero(
                ctx, timeout=5.0
            )
        started_count = int(log_parsed.get("started_count") or 0)
        entry["bh_started_count"] = started_count
        entry["checks"]["purcs_bh_started_once"] = bool(started_count == 1)
        if started_count != 1:
            entry["errors"].append(
                u"PURECS_BH started %d times (expected 1)" % started_count
            )
        if not log_parsed.get("bh_status") and not send_error:
            send_error = u"no BH_STATUS appeared in purecs.log"
        entry["bh_log"] = {
            "text": log_text,
            "status": log_parsed.get("bh_status") or u"",
            "bh_json": log_parsed.get("bh_json"),
            "bh_json_error": log_parsed.get("bh_json_error") or u"",
            "result_line": log_parsed.get("result_line") or u"",
            "error_lines": list(log_parsed.get("error_lines") or []),
        }

        ctx.ensure_active()
        time.sleep(0.25)
        after_bundle = _capture_bundle(
            ctx, runtime.clean_layer, u"after"
        )
        after_run_sysvars = _read_sysvars(ctx)
        entry["sysvars"]["after_run"] = after_run_sysvars

        bh_result = log_parsed.get("bh_json")
        if req_result_path and os.path.isfile(req_result_path):
            try:
                file_result = _load_json(req_result_path)
                if isinstance(file_result, dict):
                    bh_result = file_result
            except Exception as exc:
                entry["errors"].append(
                    u"failed reading req_bh_result.json: %s" % exc
                )
        execution_status_ok = bool(
            log_parsed.get("bh_status") == u"OK"
            and isinstance(bh_result, dict)
            and int(bh_result.get("bad", 0) or 0) == 0
            and not send_error
        )
        if not netload.get("ok"):
            entry["errors"].append(u"NETLOAD failed")
        if send_error:
            entry["errors"].append(u"PURECS_BH send: %s" % send_error)
        if not execution_status_ok:
            entry["errors"].append(
                u"PURECS_BH status=%s bad=%s"
                % (
                    log_parsed.get("bh_status") or u"<none>",
                    (bh_result or {}).get("bad")
                    if isinstance(bh_result, dict) else u"<none>",
                )
            )

        undo_started = time.time()
        undo_error = u""
        try:
            _send_cad_command(
                ctx, u"_.UNDO 1\n", timeout=120.0
            )
        except Exception as exc:
            undo_error = u"%s" % (exc,)
            try:
                golden._esc_recovery(runtime)
            except Exception:
                pass
        entry["timings"]["undo_seconds"] = time.time() - undo_started
        time.sleep(0.30)
        ctx.ensure_active()
        cmdactive_after_undo = _wait_cmdactive_zero(ctx, timeout=5.0)
        entry["cmdactive_after_undo"] = cmdactive_after_undo
        entry["checks"]["cmdactive_zero_after_undo"] = bool(
            cmdactive_after_undo == 0
        )
        if cmdactive_after_undo != 0:
            entry["errors"].append(
                u"CMDACTIVE=%r after UNDO (expected 0)"
                % (cmdactive_after_undo,)
            )
        undo_bundle = _capture_bundle(
            ctx, runtime.clean_layer, u"after_undo"
        )
        after_undo_sysvars = _read_sysvars(ctx)
        entry["sysvars"]["after_undo"] = after_undo_sysvars

        actual_after_payload = _snapshot_payload(
            after_bundle, dwg_name, u"after"
        )
        actual_after_payload["bh_execution"] = {
            "best_color": best_color,
            "error": u"" if execution_status_ok else (
                send_error or u"PURECS_BH failed"
            ),
            "executed": True,
            "region_count": len(region_handles),
            "result": copy.deepcopy(bh_result)
            if isinstance(bh_result, dict) else {},
        }
        actual_before_payload = _snapshot_payload(
            before_bundle, dwg_name, u"before"
        )
        undo_payload = _snapshot_payload(
            undo_bundle, dwg_name, u"after_undo"
        )

        before_dims_path = os.path.join(
            out_dir, u"bh_before_dims.json"
        )
        after_dims_path = os.path.join(
            out_dir, u"bh_after_dims.json"
        )
        undo_dims_path = os.path.join(
            out_dir, u"bh_after_undo_dims.json"
        )
        _write_json(before_dims_path, actual_before_payload)
        _write_json(after_dims_path, actual_after_payload)
        _write_json(undo_dims_path, undo_payload)
        _write_json(
            os.path.join(out_dir, u"bh_dimension_points_before.json"),
            before_bundle["dimension_points"],
        )
        _write_json(
            os.path.join(out_dir, u"bh_dimension_points_after.json"),
            after_bundle["dimension_points"],
        )
        _write_json(
            os.path.join(out_dir, u"bh_dimension_points_undo.json"),
            undo_bundle["dimension_points"],
        )
        _write_json(
            os.path.join(out_dir, u"bh_model_index_before.json"),
            before_bundle["model_index"],
        )
        _write_json(
            os.path.join(out_dir, u"bh_model_index_after.json"),
            after_bundle["model_index"],
        )
        _write_json(
            os.path.join(out_dir, u"bh_model_index_undo.json"),
            undo_bundle["model_index"],
        )

        dim_check = _compare_dimension_snapshots(
            before_bundle["snapshot"], after_bundle["snapshot"]
        )
        points_check = _compare_dimension_points(
            before_bundle["dimension_points"],
            after_bundle["dimension_points"],
        )
        closed_check = _compare_closed_state(
            before_bundle, after_bundle
        )
        sysvars_check = _compare_sysvars(
            before_run_sysvars, after_run_sysvars
        )
        sysvars_undo_check = _compare_sysvars(
            before_run_sysvars, after_undo_sysvars
        )
        undo_dims_check = _compare_dimension_snapshots(
            before_bundle["snapshot"], undo_bundle["snapshot"]
        )
        undo_points_check = _compare_dimension_points(
            before_bundle["dimension_points"],
            undo_bundle["dimension_points"],
        )
        undo_closed_check = _compare_closed_state(
            before_bundle, undo_bundle
        )
        undo_model_check = _compare_model_indexes(
            before_bundle["model_index"],
            undo_bundle["model_index"],
        )
        undo_closed_handles_ok = (
            set(before_bundle["closed_handles"])
            == set(undo_bundle["closed_handles"])
        )
        undo_ok = bool(
            undo_dims_check["ok"]
            and undo_points_check["ok"]
            and undo_closed_handles_ok
            and undo_closed_check["closed_added"] == 0
            and undo_closed_check["closed_handles_added"] == []
            and undo_closed_check["closed_handles_removed"] == []
            and undo_model_check["ok"]
            and not undo_error
        )
        focus = _focus_handle_report(
            before_bundle, after_bundle, undo_bundle
        )

        entry["checks"]["netload_ok"] = bool(netload.get("ok"))
        entry["checks"]["purcs_bh_status_ok"] = execution_status_ok
        entry["checks"]["dimensions_unchanged"] = bool(dim_check["ok"])
        entry["checks"]["dimension_points_zero_displacement"] = bool(
            points_check["ok"]
        )
        entry["checks"]["sysvars_restored"] = bool(sysvars_check["ok"])
        entry["checks"]["sysvars_restored_after_undo"] = bool(
            sysvars_undo_check["ok"]
        )
        entry["checks"]["single_undo_restored"] = undo_ok
        entry["dimensions"] = dim_check
        entry["dimension_points"] = points_check
        entry["focus_handle"] = focus
        entry["closed"] = closed_check
        entry["sysvars"]["comparison"] = sysvars_check
        entry["sysvars"]["undo_comparison"] = sysvars_undo_check
        entry["undo"] = {
            "error": undo_error,
            "ok": undo_ok,
            "dimensions": undo_dims_check,
            "dimension_points": undo_points_check,
            "closed_handles_equal": undo_closed_handles_ok,
            "closed": undo_closed_check,
            "model_index": undo_model_check,
        }

        focus_required = dwg_name == FOCUS_DWG
        focus_ok = bool(
            not focus_required
            or (
                focus["present_before"]
                and focus["present_after"]
                and focus["present_after_undo"]
                and focus["points_equal_before_after"]
                and focus["points_equal_before_undo"]
                and focus["dimension_equal_before_after"]
            )
        )
        entry["checks"]["focus_handle_zero_displacement"] = focus_ok
        if not focus_ok:
            entry["errors"].append(
                u"focus handle %s missing or changed" % FOCUS_HANDLE
            )
        if not dim_check["ok"]:
            entry["errors"].append(u"dimension snapshot changed")
        if not points_check["ok"]:
            entry["errors"].append(
                u"dimension definition points changed"
            )
        if not sysvars_check["ok"]:
            entry["errors"].append(u"system variables not restored")
        if not undo_ok:
            entry["errors"].append(u"single UNDO did not restore pre-run state")

        baseline_before_path = os.path.join(
            baseline_dir, folder, u"bh_before_dims.json"
        )
        baseline_after_path = os.path.join(
            baseline_dir, folder, u"bh_after_dims.json"
        )
        if os.path.isfile(baseline_after_path):
            baseline_after_payload = _load_json(baseline_after_path)
            baseline_before_payload = (
                _load_json(baseline_before_path)
                if os.path.isfile(baseline_before_path) else {}
            )
            closed_vs_v2 = _compare_closed_with_baseline(
                actual_after_payload,
                baseline_after_payload,
                before_bundle,
                baseline_before_payload,
            )
            result_vs_v2 = _compare_result_counts(
                (actual_after_payload.get("bh_execution") or {}).get("result"),
                (baseline_after_payload.get("bh_execution") or {}).get("result"),
            )
            entry["closed_vs_v2"] = closed_vs_v2
            entry["result_vs_v2"] = result_vs_v2
            entry["checks"]["closed_curves_match_v2"] = bool(
                closed_vs_v2["ok"]
            )
            entry["checks"]["result_counts_match_v2"] = bool(
                result_vs_v2["ok"]
            )
            if not closed_vs_v2["ok"]:
                entry["errors"].append(
                    u"closed_curves differ from V2 baseline"
                )
            if not result_vs_v2["ok"]:
                entry["errors"].append(
                    u"BH result counts differ from V2 baseline"
                )
        else:
            entry["errors"].append(
                u"V2 baseline after file missing: %s"
                % baseline_after_path
            )
            entry["checks"]["closed_curves_match_v2"] = False
            entry["checks"]["result_counts_match_v2"] = False

        after_diff = _run_golden_diff(
            baseline_after_path, after_dims_path
        )
        before_diff = _run_golden_diff(
            baseline_before_path, before_dims_path
        )
        entry["golden_diff"] = {
            "after": after_diff,
            "before": before_diff,
        }
        entry["checks"]["golden_diff_after_pass"] = bool(
            after_diff.get("ok")
        )
        entry["checks"]["golden_diff_before_pass"] = bool(
            before_diff.get("ok")
        )
        if not after_diff.get("ok"):
            entry["errors"].append(
                u"golden_diff after exit=%s"
                % after_diff.get("returncode")
            )
        if not before_diff.get("ok"):
            entry["errors"].append(
                u"golden_diff before exit=%s"
                % before_diff.get("returncode")
            )

        entry["ok"] = bool(
            not entry["errors"]
            and all(entry["checks"].values())
        )
        return entry

    try:
        result = _with_tracked_temp_doc(
            runtime,
            app,
            orig_path,
            u"purecs_bh_%s" % folder[:12],
            callback,
            entry["temp_close"],
        )
        if isinstance(result, dict):
            entry.update(result)
    except Exception as exc:
        entry["errors"].append(
            u"live verification exception: %s" % golden._exc_text(exc)
        )
    finally:
        entry["checks"]["temp_close_false_ok"] = bool(
            entry.get("temp_close", {}).get("ok")
        )
        if not entry["checks"]["temp_close_false_ok"]:
            entry["errors"].append(
                u"Close(False) did not cleanly close/remove temporary copy"
            )
        entry["ok"] = bool(
            not entry["errors"]
            and entry["checks"]
            and all(entry["checks"].values())
        )
        entry["timings"]["total_seconds"] = time.time() - started
        _write_json(
            os.path.join(out_dir, u"bh_live_result.json"), entry
        )
    return entry


def _build_parser():
    parser = argparse.ArgumentParser(
        description=(
            "Run PureCS PURECS_BH on temporary copies of the three real "
            "fixtures in AutoCAD 2007 and compare dimensions/counts to V2 "
            "golden snapshots."
        )
    )
    parser.add_argument(
        "--source-root",
        default=os.environ.get("CAD_V2_SOURCE_ROOT")
        or DEFAULT_SOURCE_ROOT,
        help="Read-only V2 source root",
    )
    parser.add_argument(
        "--fixture-dir",
        default=os.environ.get("CAD_PLUGIN_REAL_DWG_DIR")
        or DEFAULT_FIXTURE_DIR,
        help="Real DWG fixture directory",
    )
    parser.add_argument(
        "--baseline-dir",
        default=DEFAULT_BASELINE_DIR,
        help="V2 golden baseline directory",
    )
    parser.add_argument(
        "--out",
        default=DEFAULT_OUT_DIR,
        help="Output directory for live verification artifacts",
    )
    parser.add_argument(
        "--dwg",
        action="append",
        default=[],
        help="Optional DWG filename substring filter(s)",
    )
    parser.add_argument(
        "--timeout",
        type=float,
        default=600.0,
        help="Timeout in seconds for PURECS_BH",
    )
    parser.add_argument(
        "--mode",
        choices=("region", "full"),
        default="region",
        help=(
            "region: run interactive BH with the exact V2 golden "
            "best_color/region_handles scope; full: run PURECS_BH "
            "on the entire model space"
        ),
    )
    parser.add_argument(
        "--json",
        action="store_true",
        help="Accepted for compatibility; JSON is always written",
    )
    return parser


def _isolated_esc_recovery(runtime):
    """COM-only ESC for the isolated test instance; never touch other CADs."""
    try:
        ac = runtime.ac
        app = ac._COM_APP[0] if hasattr(ac, "_COM_APP") else None
        if app is None or not hasattr(app, "pid"):
            return
        doc = ac._COM_DOC[0] if hasattr(ac, "_COM_DOC") else None
        if doc is None:
            doc = app.get("ActiveDocument")
        if doc is not None:
            doc.call_timeout("SendCommand", [u"\x03\x03"], 5.0)
    except Exception as exc:
        runtime.warnings.append(
            u"isolated ESC recovery failed: %s" % golden._exc_text(exc)
        )
    time.sleep(0.2)


def main(argv=None):
    parser = _build_parser()
    args = parser.parse_args(argv)
    source_root = os.path.abspath(args.source_root)
    fixture_dir = os.path.abspath(args.fixture_dir)
    baseline_dir = os.path.abspath(args.baseline_dir)
    out_root = os.path.abspath(args.out)
    started = time.time()

    manifest = {
        "schema": u"purecs_bh_live_verify_v1",
        "generated_at": _utc_now(),
        "source_root": source_root,
        "fixture_dir": fixture_dir,
        "baseline_dir": baseline_dir,
        "out_dir": out_root,
        "ok": False,
        "errors": [],
        "warnings": [],
        "selfcheck": None,
        "engine_resolution": None,
        "original_files_before": [],
        "original_files_after": [],
        "user_original": {
            "path": USER_ORIGINAL_DWG,
            "before": None,
            "after": None,
            "unchanged": None,
            "windows_before": [],
            "windows_after": [],
            "windows_preserved": None,
        },
        "isolated_autocad": None,
        "open_documents_before": [],
        "open_documents_after": [],
        "open_documents_before_ok": False,
        "open_documents_after_ok": False,
        "entries": [],
        "elapsed_seconds": 0.0,
    }

    original_esc_recovery = golden._esc_recovery
    original_connect = None
    original_connect_any = None
    golden._esc_recovery = _isolated_esc_recovery
    try:
        selected = _select_fixture_paths(fixture_dir, args.dwg)
        if not selected:
            raise RuntimeError(u"no DWG fixtures selected")
        for path in selected:
            manifest["original_files_before"].append(
                _file_fingerprint(path)
            )
        if os.path.isfile(USER_ORIGINAL_DWG):
            manifest["user_original"]["before"] = _file_fingerprint(
                USER_ORIGINAL_DWG
            )
        manifest["user_original"]["windows_before"] = (
            _user_original_windows()
        )
        golden._ensure_dir(out_root)
        selfcheck = _run_selfcheck()
        manifest["selfcheck"] = selfcheck

        run_root = tempfile.mkdtemp(prefix="purecs_bh_live_")
        engine_info = _prepare_engine_dll(run_root, selfcheck)
        manifest["engine_resolution"] = engine_info
        if not engine_info.get("ok"):
            manifest["errors"].extend(
                engine_info.get("errors") or []
            )
            shutil.rmtree(run_root, ignore_errors=True)
            raise RuntimeError(
                u"engine DLL verification failed: %r"
                % (engine_info.get("errors"),)
            )
        if not selfcheck.get("ok"):
            manifest["warnings"].append(
                u"dist CAD插件.exe --selfcheck could not release the "
                u"engine into the shared cache; using SHA256-verified "
                u"copy of build\\PureCS.Engine.dll"
            )
        engine_dll = engine_info["engine_dll"]
        runtime = None
        app = None
        try:
            runtime = golden._load_runtime(source_root, run_root)
            original_connect = runtime.acom.connect
            original_connect_any = runtime.acom.connect_any

            def _refuse_existing_autocad(*_args, **_kwargs):
                raise RuntimeError(
                    u"refusing to connect to any pre-existing AutoCAD "
                    u"instance during isolated live verification"
                )

            runtime.acom.connect = _refuse_existing_autocad
            runtime.acom.connect_any = _refuse_existing_autocad
            app, isolated_info = _create_isolated_autocad(runtime)
            manifest["isolated_autocad"] = isolated_info
            _bind_runtime_to_isolated_app(runtime, app)
            (
                manifest["open_documents_before"],
                manifest["open_documents_before_ok"],
            ) = _open_document_paths_safe(
                app, runtime.warnings
            )
            if not manifest["open_documents_before_ok"]:
                manifest["errors"].append(
                    u"could not list isolated AutoCAD documents before run"
                )
            log_path = _purecs_log_path()
            engine_loaded = False
            for orig_path in selected:
                dwg_name = os.path.basename(orig_path)
                stem = os.path.splitext(dwg_name)[0]
                folder = golden._safe_folder_name(stem)
                _safe_print(u"[LIVE] %s" % dwg_name)
                entry = _verify_one_drawing(
                    runtime,
                    app,
                    orig_path,
                    dwg_name,
                    folder,
                    out_root,
                    baseline_dir,
                    engine_dll,
                    log_path,
                    args.timeout,
                    allow_already_loaded=engine_loaded,
                    mode=u"%s" % args.mode,
                )
                manifest["entries"].append(entry)
                if (entry.get("netload") or {}).get("ok"):
                    engine_loaded = True
                _safe_print(
                    u"[%s] %s elapsed=%.2fs"
                    % (
                        u"PASS" if entry.get("ok") else u"FAIL",
                        dwg_name,
                        entry["timings"].get("total_seconds", 0.0),
                    )
                )
            (
                manifest["open_documents_after"],
                manifest["open_documents_after_ok"],
            ) = _open_document_paths_safe(
                app, runtime.warnings
            )
            if manifest["open_documents_after_ok"]:
                before_docs = set(
                    golden._norm_path(path)
                    for path in manifest["open_documents_before"]
                )
                after_docs = set(
                    golden._norm_path(path)
                    for path in manifest["open_documents_after"]
                )
                vanished = sorted(before_docs - after_docs)
                if vanished:
                    manifest["errors"].append(
                        u"previously open documents were closed: %r"
                        % vanished
                    )
                temp_leaks = sorted(
                    path for path in manifest["open_documents_after"]
                    if golden._norm_path(path).startswith(
                        golden._norm_path(run_root) + os.sep.lower()
                    )
                )
                if temp_leaks:
                    manifest["errors"].append(
                        u"temporary documents left open: %r" % temp_leaks
                    )
            else:
                manifest["warnings"].append(
                    u"could not verify open documents after run"
                )
            shutdown = _shutdown_isolated_autocad(app)
            manifest["isolated_autocad"]["shutdown"] = shutdown
            app = None
            if not shutdown.get("ok"):
                manifest["errors"].append(
                    u"isolated AutoCAD shutdown was not clean"
                )
            manifest["warnings"].extend(
                item for item in runtime.warnings
                if item not in manifest["warnings"]
            )
        finally:
            if app is not None:
                shutdown = _shutdown_isolated_autocad(app)
                if manifest.get("isolated_autocad") is None:
                    manifest["isolated_autocad"] = {}
                manifest["isolated_autocad"]["shutdown_on_exception"] = (
                    shutdown
                )
                if not shutdown.get("ok"):
                    manifest["errors"].append(
                        u"isolated AutoCAD cleanup failed after exception"
                    )
            if runtime is not None:
                if original_connect is not None:
                    runtime.acom.connect = original_connect
                if original_connect_any is not None:
                    runtime.acom.connect_any = original_connect_any
                golden._safe_remove_path(
                    run_root, tempfile.gettempdir(), runtime.warnings
                )
            else:
                shutil.rmtree(run_root, ignore_errors=True)

        for path in selected:
            manifest["original_files_after"].append(
                _file_fingerprint(path)
            )
        if (
            manifest["original_files_before"]
            != manifest["original_files_after"]
        ):
            manifest["errors"].append(
                u"original fixture file fingerprint changed"
            )
        if os.path.isfile(USER_ORIGINAL_DWG):
            manifest["user_original"]["after"] = _file_fingerprint(
                USER_ORIGINAL_DWG
            )
        manifest["user_original"]["windows_after"] = (
            _user_original_windows()
        )
        user_before = manifest["user_original"].get("before")
        if user_before is not None:
            manifest["user_original"]["unchanged"] = bool(
                user_before == manifest["user_original"].get("after")
            )
            if not manifest["user_original"]["unchanged"]:
                manifest["errors"].append(
                    u"user original DWG fingerprint changed"
                )
        windows_before = manifest["user_original"].get(
            "windows_before"
        ) or []
        windows_after = manifest["user_original"].get(
            "windows_after"
        ) or []
        if windows_before:
            after_keys = set(
                (
                    int(item.get("hwnd") or 0),
                    int(item.get("pid") or 0),
                )
                for item in windows_after
            )
            before_keys = set(
                (
                    int(item.get("hwnd") or 0),
                    int(item.get("pid") or 0),
                )
                for item in windows_before
            )
            preserved = before_keys.issubset(after_keys)
            manifest["user_original"]["windows_preserved"] = preserved
            if not preserved:
                manifest["errors"].append(
                    u"user original AutoCAD window disappeared: %r"
                    % sorted(before_keys - after_keys)
                )
        entry_ok = bool(
            manifest["entries"]
            and all(entry.get("ok") for entry in manifest["entries"])
        )
        manifest["ok"] = bool(
            not manifest["errors"]
            and entry_ok
            and engine_info.get("ok")
        )
    except Exception as exc:
        manifest["errors"].append(
            u"fatal: %s" % golden._exc_text(exc)
        )
        _safe_print(u"[FATAL] %s" % golden._exc_text(exc))
    finally:
        golden._esc_recovery = original_esc_recovery
        manifest["elapsed_seconds"] = time.time() - started
        _write_json(os.path.join(out_root, u"manifest.json"), manifest)

    for entry in manifest["entries"]:
        max_disp = (entry.get("dimension_points") or {}).get(
            "max_displacement"
        )
        max_bbox = (entry.get("dimensions") or {}).get(
            "max_bbox_displacement"
        )
        focus_disp = (entry.get("focus_handle") or {}).get(
            "points_max_displacement_after"
        )
        _safe_print(
            u"[SUMMARY] %s ok=%s dims=%s points=%s max_disp=%.3e "
            u"max_bbox=%.3e focus_disp=%s sysvars=%s undo=%s gd_after=%s"
            % (
                entry.get("dwg"),
                entry.get("ok"),
                entry.get("checks", {}).get("dimensions_unchanged"),
                entry.get("checks", {}).get(
                    "dimension_points_zero_displacement"
                ),
                float(max_disp) if max_disp is not None else -1.0,
                float(max_bbox) if max_bbox is not None else -1.0,
                (u"%.3e" % float(focus_disp))
                if focus_disp is not None else u"None",
                entry.get("checks", {}).get("sysvars_restored"),
                entry.get("checks", {}).get("single_undo_restored"),
                entry.get("checks", {}).get("golden_diff_after_pass"),
            )
        )
    _safe_print(
        u"[DONE] ok=%s drawings=%d elapsed=%.2fs out=%s"
        % (
            manifest["ok"],
            len(manifest["entries"]),
            manifest["elapsed_seconds"],
            out_root,
        )
    )
    return 0 if manifest["ok"] else 1


if __name__ == "__main__":
    sys.exit(main())
