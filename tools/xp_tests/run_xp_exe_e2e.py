# -*- coding: utf-8 -*-
r"""V3.0 PureCS single-file CAD插件.exe end-to-end driver for Windows XP SP3.

Pure Python 3.4 standard library only; zero src/ imports and zero third-party
packages (no pywin32).  Runs inside Guest C:\xp_python\python.exe.

Covers >= 18 assertions across:
  1) File, --selfcheck, version, embedded engine DLL cache & log directory
  2) GUI launch, Win32 window probe & 4 host screenshot handshakes
  3) JDPaint 5.21 process/window probe & config isolation
  4) AutoCAD 2007 COM linkage (via cscript/VBScript), real DWG open/close
     without saving, 7 sysvars check, engine NETLOAD & Undo check
  5) Graceful GUI exit & temporary artifact cleanup
"""
from __future__ import print_function

import argparse
import ctypes
from ctypes import wintypes
import hashlib
import os
import re
import shutil
import subprocess
import sys
import tempfile
import time
import traceback


DEFAULT_OUT_DIR = r"C:\xp_test_out"
SHOT_TIMEOUT = 60.0
GUI_READY_TIMEOUT = 30.0
ACAD_READY_TIMEOUT = 90.0
CSCRIPT_EXE = r"C:\WINDOWS\system32\cscript.exe"
ACAD_PATHS = (
    r"C:\Program Files\AutoCAD 2007\acad.exe",
    r"C:\Program Files (x86)\AutoCAD 2007\acad.exe",
    r"D:\Program Files\AutoCAD 2007\acad.exe",
    r"D:\AutoCAD 2007\acad.exe",
)
JDPAINT_PATHS = (
    r"C:\Program Files\JDPaint\JDPaint 5.21 Ultimate\JDPaint.exe",
    r"C:\JDPaint5.21\JDPaint.exe",
    r"C:\Program Files\JDPaint5.21\JDPaint.exe",
    r"C:\Program Files (x86)\JDPaint\JDPaint 5.21 Ultimate\JDPaint.exe",
    r"D:\JDPaint5.21\JDPaint.exe",
)
SYSVARS_7 = (
    "OSMODE",
    "CMDECHO",
    "HIGHLIGHT",
    "CLAYER",
    "PEDITACCEPT",
    "REGENAUTO",
    "DIMZIN",
)
SHOT_NAMES = ("cad_home", "jd_home", "jd_toggled", "settings")

WM_CLOSE = 0x0010
WM_KEYDOWN = 0x0100
WM_KEYUP = 0x0101
VK_CONTROL = 0x11
VK_TAB = 0x09
VK_OEM_COMMA = 0xBC
VK_ESCAPE = 0x1B
SW_RESTORE = 9
BM_CLICK = 0x00F5


class _RECT(ctypes.Structure):
    _fields_ = [
        ("left", wintypes.LONG),
        ("top", wintypes.LONG),
        ("right", wintypes.LONG),
        ("bottom", wintypes.LONG),
    ]


class _RunState(object):
    def __init__(self, out_dir):
        self.out_dir = out_dir
        self.log_path = os.path.join(out_dir, "xp_exe_e2e.log")
        self.done_path = os.path.join(out_dir, "xp_exe_e2e.done")
        self.results = []

    def log(self, msg):
        line = u"%s" % msg
        try:
            enc = getattr(sys.stdout, "encoding", None) or "gbk"
            sys.stdout.write(
                line.encode(enc, "replace").decode(enc, "replace") + "\n"
            )
            sys.stdout.flush()
        except Exception as exc:
            sys.stderr.write("[run_xp_exe_e2e] stdout warn: %r\n" % (exc,))
        try:
            with open(self.log_path, "ab") as fh:
                fh.write((line + u"\r\n").encode("utf-8", "replace"))
        except Exception as exc:
            sys.stderr.write("[run_xp_exe_e2e] log write warn: %r\n" % (exc,))

    def record(self, name, ok, detail=u""):
        tag = u"PASS" if ok else u"FAIL"
        suffix = (u" -> " + (u"%s" % detail)) if detail else u""
        self.log(u"[%s] %s%s" % (tag, name, suffix))
        self.results.append((name, bool(ok), u"%s" % detail))

    def write_done(self):
        passed = sum(1 for _n, ok, _d in self.results if ok)
        total = len(self.results)
        self.log(u"=== XP EXE E2E SUMMARY: %d/%d PASSED ===" % (passed, total))
        with open(self.done_path, "wb") as fh:
            fh.write(("DONE %d/%d\n" % (passed, total)).encode("ascii"))
        return passed, total


def _sha256_file(path):
    h = hashlib.sha256()
    with open(path, "rb") as fh:
        while True:
            chunk = fh.read(65536)
            if not chunk:
                break
            h.update(chunk)
    return h.hexdigest().lower()


def _plugin_data_dir():
    local_app = os.environ.get("LOCALAPPDATA") or ""
    if not local_app:
        local_app = tempfile.gettempdir()
    return os.path.join(local_app, "AutoCutCADPlugin")


def _remove_stale_markers(out_dir):
    for name in SHOT_NAMES:
        for ext in (".ready", ".ack"):
            p = os.path.join(out_dir, "shot_%s%s" % (name, ext))
            if os.path.isfile(p):
                try:
                    os.remove(p)
                except OSError as exc:
                    sys.stderr.write("[run_xp_exe_e2e] rm %s: %r\n" % (p, exc))


def _screenshot_handshake(out_dir, name, timeout=SHOT_TIMEOUT):
    ready_path = os.path.join(out_dir, "shot_%s.ready" % name)
    ack_path = os.path.join(out_dir, "shot_%s.ack" % name)
    if os.path.isfile(ack_path):
        os.remove(ack_path)
    with open(ready_path, "wb") as fh:
        fh.write(("READY %s\n" % name).encode("ascii"))
    deadline = time.time() + float(timeout)
    while time.time() < deadline:
        if os.path.isfile(ack_path):
            return True
        time.sleep(0.25)
    raise RuntimeError("Timed out waiting for %s" % ack_path)


def _run_capture(cmd, env=None, timeout=60.0):
    """Python 3.4 compatible subprocess output capture with timeout."""
    proc = subprocess.Popen(
        cmd,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        env=env,
    )
    deadline = time.time() + float(timeout)
    while proc.poll() is None:
        if time.time() >= deadline:
            try:
                proc.kill()
            except Exception as exc:
                sys.stderr.write("[run_xp_exe_e2e] kill warn: %r\n" % (exc,))
            raise RuntimeError("Command timed out: %r" % (cmd,))
        time.sleep(0.1)
    out_b, err_b = proc.communicate()
    out_s = (out_b or b"").decode("utf-8", "replace")
    err_s = (err_b or b"").decode("utf-8", "replace")
    return proc.returncode, out_s, err_s


def _parse_kv_lines(text):
    data = {}
    for line in (text or "").splitlines():
        line = line.strip()
        if "=" in line:
            k, v = line.split("=", 1)
            data[k.strip()] = v.strip()
    return data


def _find_visible_windows(predicate):
    user32 = ctypes.windll.user32
    found = []
    cb_type = ctypes.WINFUNCTYPE(ctypes.c_bool, wintypes.HWND, wintypes.LPARAM)

    def _cb(hwnd, _lp):
        if not user32.IsWindowVisible(hwnd):
            return True
        length = user32.GetWindowTextLengthW(hwnd)
        if length <= 0:
            return True
        buf = ctypes.create_unicode_buffer(length + 2)
        user32.GetWindowTextW(hwnd, buf, length + 2)
        title = buf.value or u""
        rect = _RECT()
        user32.GetWindowRect(hwnd, ctypes.byref(rect))
        w = int(rect.right - rect.left)
        h = int(rect.bottom - rect.top)
        pid = wintypes.DWORD(0)
        user32.GetWindowThreadProcessId(hwnd, ctypes.byref(pid))
        if predicate(int(hwnd), int(pid.value), title, w, h, rect):
            found.append((int(hwnd), int(pid.value), title, w, h,
                          int(rect.left), int(rect.top),
                          int(rect.right), int(rect.bottom)))
        return True

    user32.EnumWindows(cb_type(_cb), 0)
    return found


def _find_main_gui_window(expected_version, target_pid=None):
    prefix = u"CAD插件 %s" % expected_version
    fallback_prefix = u"CAD插件"

    def _match_exact(_hwnd, pid, title, w, h, _rect):
        if target_pid is not None and pid != target_pid:
            return False
        return title.startswith(prefix) and w >= 200 and h >= 150

    hits = _find_visible_windows(_match_exact)
    if hits:
        return hits[0]

    def _match_fb(_hwnd, pid, title, w, h, _rect):
        if target_pid is not None and pid != target_pid:
            return False
        return title.startswith(fallback_prefix) and w >= 200 and h >= 150

    hits = _find_visible_windows(_match_fb)
    return hits[0] if hits else None


def _find_settings_window(target_pid=None):
    def _match(_hwnd, pid, title, w, h, _rect):
        if target_pid is not None and pid != target_pid:
            return False
        return title == u"参数设置" and w >= 300 and h >= 200

    hits = _find_visible_windows(_match)
    return hits[0] if hits else None


def _focus_window(hwnd):
    user32 = ctypes.windll.user32
    if user32.IsIconic(hwnd):
        user32.ShowWindow(hwnd, SW_RESTORE)
    user32.SetForegroundWindow(hwnd)
    time.sleep(0.25)


def _send_ctrl_key(hwnd, vk_key):
    user32 = ctypes.windll.user32
    _focus_window(hwnd)
    user32.keybd_event(VK_CONTROL, 0, 0, 0)
    time.sleep(0.05)
    user32.keybd_event(vk_key, 0, 0, 0)
    time.sleep(0.05)
    user32.keybd_event(vk_key, 0, 2, 0)
    time.sleep(0.05)
    user32.keybd_event(VK_CONTROL, 0, 2, 0)
    time.sleep(0.5)


def _click_screen_pt(x, y):
    user32 = ctypes.windll.user32
    user32.SetCursorPos(int(x), int(y))
    time.sleep(0.08)
    user32.mouse_event(0x0002, 0, 0, 0, 0)  # MOUSEEVENTF_LEFTDOWN
    time.sleep(0.05)
    user32.mouse_event(0x0004, 0, 0, 0, 0)  # MOUSEEVENTF_LEFTUP
    time.sleep(0.4)


def _close_hwnd(hwnd):
    if hwnd:
        ctypes.windll.user32.PostMessageW(hwnd, WM_CLOSE, 0, 0)


def _terminate_proc(proc, timeout=10.0):
    if proc is None:
        return
    try:
        if proc.poll() is not None:
            return
        proc.terminate()
        deadline = time.time() + float(timeout)
        while time.time() < deadline:
            if proc.poll() is not None:
                return
            time.sleep(0.2)
        if proc.poll() is None:
            proc.kill()
            proc.wait()
    except Exception as exc:
        sys.stderr.write("[run_xp_exe_e2e] terminate warn: %r\n" % (exc,))


def _find_jdpaint_window():
    def _match(_hwnd, _pid, title, w, h, _rect):
        low = title.lower()
        return ((u"jdpaint" in low or u"精雕" in title) and
                (u"cad插件" not in low) and w >= 200 and h >= 150)

    hits = _find_visible_windows(_match)
    return hits[0] if hits else None


def _find_first_existing(paths):
    for p in paths:
        if os.path.isfile(p):
            return p
    return None


def _dismiss_acad_startup_dialogs():
    user32 = ctypes.windll.user32
    keywords = (u"新功能专题研习", u"指定字体给样式", u"工作空间")
    cb_type = ctypes.WINFUNCTYPE(ctypes.c_bool, wintypes.HWND, wintypes.LPARAM)

    def _click_buttons(parent_hwnd):
        def _child(chwnd, _lp):
            buf = ctypes.create_unicode_buffer(128)
            user32.GetWindowTextW(chwnd, buf, 128)
            txt = buf.value or u""
            if txt in (u"确定", u"OK", u"关闭", u"否(&N)", u"稍后"):
                user32.SendMessageW(chwnd, BM_CLICK, 0, 0)
                return False
            return True
        user32.EnumChildWindows(parent_hwnd, cb_type(_child), 0)

    def _match(_hwnd, _pid, title, w, h, _rect):
        for kw in keywords:
            if kw in title:
                return True
        return False

    for hit in _find_visible_windows(_match):
        _click_buttons(hit[0])


def _com_env():
    env = dict(os.environ)
    env["SystemRoot"] = r"C:\WINDOWS"
    env["WINDIR"] = r"C:\WINDOWS"
    env["PROCESSOR_ARCHITEW6432"] = ""
    com_tmp = r"C:\WINDOWS\Temp\xp_purecs_com"
    if not os.path.isdir(com_tmp):
        try:
            os.makedirs(com_tmp)
        except OSError as exc:
            sys.stderr.write("[run_xp_exe_e2e] mkdir com_tmp warn: %r\n" % (exc,))
    env["TEMP"] = com_tmp
    env["TMP"] = com_tmp
    return env


def _vbs_quote(text):
    return '"' + (text or "").replace('"', '""') + '"'


def _run_vbs(vbs_lines, work_dir, name, timeout=60.0):
    vbs_path = os.path.join(work_dir, name)
    body = "\r\n".join(vbs_lines) + "\r\n"
    with open(vbs_path, "wb") as fh:
        fh.write(body.encode("mbcs", "replace"))
    cscript = CSCRIPT_EXE if os.path.isfile(CSCRIPT_EXE) else "cscript.exe"
    rc, out_b, err_b = _run_capture_raw(
        [cscript, "//Nologo", vbs_path],
        env=_com_env(),
        timeout=timeout,
    )
    out_s = (out_b or b"").decode("gbk", "replace")
    err_s = (err_b or b"").decode("gbk", "replace")
    return rc, out_s, err_s


def _run_capture_raw(cmd, env=None, timeout=60.0):
    proc = subprocess.Popen(
        cmd,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
        env=env,
    )
    deadline = time.time() + float(timeout)
    while proc.poll() is None:
        if time.time() >= deadline:
            try:
                proc.kill()
            except Exception as exc:
                sys.stderr.write("[run_xp_exe_e2e] kill warn: %r\n" % (exc,))
            raise RuntimeError("Command timed out: %r" % (cmd,))
        time.sleep(0.15)
    out_b, err_b = proc.communicate()
    return proc.returncode, out_b, err_b


def _vbs_get_acad_header():
    return [
        "Option Explicit",
        "On Error Resume Next",
        "Function GetAcad()",
        "  Dim a",
        "  Set a = Nothing",
        '  Set a = GetObject(, "AutoCAD.Application.17")',
        "  If a Is Nothing Then",
        "    Err.Clear",
        '    Set a = GetObject(, "AutoCAD.Application")',
        "  End If",
        "  Set GetAcad = a",
        "End Function",
    ]


def _probe_acad_com(work_dir):
    lines = _vbs_get_acad_header() + [
        "Dim app",
        "Set app = GetAcad()",
        "If app Is Nothing Then",
        '  WScript.Echo "ACAD_ERR=NOT_RUNNING"',
        "  WScript.Quit 1",
        "End If",
        'WScript.Echo "ACAD_OK=" & app.Version',
        'WScript.Echo "DOC_COUNT=" & app.Documents.Count',
        "WScript.Quit 0",
    ]
    return _run_vbs(lines, work_dir, "probe_acad.vbs", timeout=25.0)


def _ensure_acad_ready(work_dir, state, timeout=ACAD_READY_TIMEOUT):
    rc, out, _err = _probe_acad_com(work_dir)
    if rc == 0 and "ACAD_OK=" in out:
        return True, None, out.strip()
    acad_exe = _find_first_existing(ACAD_PATHS)
    if not acad_exe:
        return False, None, "acad.exe not found in standard XP paths"
    state.log(u"Starting AutoCAD 2007: %s" % acad_exe)
    proc = subprocess.Popen(
        [acad_exe, "/nologo"],
        cwd=os.path.dirname(acad_exe),
    )
    deadline = time.time() + float(timeout)
    while time.time() < deadline:
        _dismiss_acad_startup_dialogs()
        rc, out, _err = _probe_acad_com(work_dir)
        if rc == 0 and "ACAD_OK=" in out:
            return True, proc, out.strip()
        if proc.poll() is not None:
            return False, proc, "acad.exe exited early rc=%s" % proc.returncode
        time.sleep(2.0)
    return False, proc, "timed out waiting for AutoCAD 2007 COM"


def _acad_open_dwg(work_dir, dwg_path):
    lines = _vbs_get_acad_header() + [
        "Dim app, doc, cnt",
        "Set app = GetAcad()",
        "If app Is Nothing Then",
        '  WScript.Echo "OPEN_ERR=NO_ACAD"',
        "  WScript.Quit 1",
        "End If",
        "Err.Clear",
        "Set doc = app.Documents.Open(%s, False)" % _vbs_quote(dwg_path),
        "If Err.Number <> 0 Or doc Is Nothing Then",
        '  WScript.Echo "OPEN_ERR=" & Err.Description',
        "  WScript.Quit 2",
        "End If",
        "cnt = doc.ModelSpace.Count",
        'WScript.Echo "OPEN_OK=" & doc.Name',
        'WScript.Echo "ENTITY_COUNT=" & cnt',
        "WScript.Quit 0",
    ]
    return _run_vbs(lines, work_dir, "open_dwg.vbs", timeout=90.0)


def _acad_close_dwg_nosave(work_dir):
    lines = _vbs_get_acad_header() + [
        "Dim app, doc",
        "Set app = GetAcad()",
        "If app Is Nothing Then",
        '  WScript.Echo "CLOSE_OK=NO_ACAD"',
        "  WScript.Quit 0",
        "End If",
        "If app.Documents.Count > 0 Then",
        "  Set doc = app.ActiveDocument",
        "  Err.Clear",
        "  doc.Close False",
        "  If Err.Number <> 0 Then",
        '    WScript.Echo "CLOSE_ERR=" & Err.Description',
        "    WScript.Quit 1",
        "  End If",
        "End If",
        'WScript.Echo "CLOSE_OK=TRUE"',
        "WScript.Quit 0",
    ]
    return _run_vbs(lines, work_dir, "close_dwg.vbs", timeout=45.0)


def _acad_send_lisp(work_dir, lisp_code, wait_file=None, wait_timeout=20.0):
    if wait_file and os.path.isfile(wait_file):
        os.remove(wait_file)
    lsp_path = os.path.join(work_dir, "xp_probe.lsp")
    with open(lsp_path, "wb") as fh:
        fh.write(lisp_code.encode("mbcs", "replace"))
    lsp_posix = lsp_path.replace("\\", "/")
    cmd_str = '(load "%s")' % lsp_posix
    lines = _vbs_get_acad_header() + [
        "Dim app, doc",
        "Set app = GetAcad()",
        "If app Is Nothing Then",
        '  WScript.Echo "LISP_ERR=NO_ACAD"',
        "  WScript.Quit 1",
        "End If",
        "Set doc = app.ActiveDocument",
        "If doc Is Nothing Then",
        '  WScript.Echo "LISP_ERR=NO_DOC"',
        "  WScript.Quit 2",
        "End If",
        "doc.SendCommand %s & vbCr" % _vbs_quote(cmd_str),
        'WScript.Echo "LISP_SENT=OK"',
        "WScript.Quit 0",
    ]
    rc, out, err = _run_vbs(lines, work_dir, "send_lisp.vbs", timeout=30.0)
    if rc != 0 or "LISP_SENT=OK" not in out:
        return False, "send_lisp failed rc=%s out=%s err=%s" % (rc, out.strip(), err.strip())
    if wait_file:
        deadline = time.time() + float(wait_timeout)
        while time.time() < deadline:
            if os.path.isfile(wait_file) and os.path.getsize(wait_file) > 0:
                time.sleep(0.15)
                with open(wait_file, "rb") as fh:
                    return True, fh.read().decode("gbk", "replace")
            time.sleep(0.25)
        return False, "timeout waiting for lisp probe output: %s" % wait_file
    return True, out.strip()


def _read_sysvars_7(work_dir, tag):
    out_file = os.path.join(work_dir, "sysvars_%s.txt" % tag)
    out_posix = out_file.replace("\\", "/")
    parts = [
        '(progn (setq __f (open "%s" "w"))' % out_posix,
    ]
    for sv in SYSVARS_7:
        parts.append(
            '(setq __v (vl-catch-all-apply (quote getvar) (list "%s")))' % sv
        )
        parts.append(
            '(write-line (strcat "%s=" (if (vl-catch-all-error-p __v) "ERR" (vl-princ-to-string __v))) __f)' % sv
        )
    parts.append("(close __f) (princ))")
    ok, txt = _acad_send_lisp(work_dir, "\n".join(parts), wait_file=out_file, wait_timeout=20.0)
    if not ok:
        return False, txt, {}
    vals = _parse_kv_lines(txt)
    missing = [k for k in SYSVARS_7 if k not in vals or vals[k] == "ERR"]
    if missing:
        return False, "missing/err sysvars: %r raw=%r" % (missing, vals), vals
    return True, "ok", vals


def _find_fixture_dwg(fixtures_dir):
    if not os.path.isdir(fixtures_dir):
        return None
    dwgs = []
    for fn in sorted(os.listdir(fixtures_dir)):
        if fn.lower().endswith(".dwg"):
            dwgs.append(os.path.join(fixtures_dir, fn))
    return dwgs[0] if dwgs else None


def main(argv=None):
    parser = argparse.ArgumentParser(
        description="V3.0 PureCS single-file CAD插件.exe XP SP3 E2E driver"
    )
    parser.add_argument("--app-exe", required=True, help="Path to CAD插件.exe")
    parser.add_argument("--fixtures-dir", required=True, help="Directory holding real DWG fixtures")
    parser.add_argument("--out-dir", default=DEFAULT_OUT_DIR, help="Output directory for logs/markers")
    parser.add_argument("--expected-version", required=True, help="Expected VERSION (e.g. V3.0.0)")
    parser.add_argument("--expected-product-version", required=True, help="Expected PRODUCT_VERSION (e.g. 3.0.0)")
    args = parser.parse_args(argv)

    out_dir = os.path.abspath(args.out_dir)
    if not os.path.isdir(out_dir):
        os.makedirs(out_dir)
    state = _RunState(out_dir)
    for old_p in (state.log_path, state.done_path):
        if os.path.isfile(old_p):
            os.remove(old_p)
    _remove_stale_markers(out_dir)

    app_exe = os.path.abspath(args.app_exe)
    app_dir = os.path.dirname(app_exe)
    state.log(u"=== V3.0 PURECS XP EXE E2E START version=%s prod=%s ===" % (
        args.expected_version, args.expected_product_version))
    state.log(u"EXE: %s" % app_exe)

    gui_proc = None
    acad_proc = None
    main_hwnd = 0
    settings_hwnd = 0
    engine_dll = ""
    dwg_opened = False
    work_dwg = ""
    fixture_src = ""
    fixture_sha_before = ""
    temp_files = []

    try:
        # ===== Group 1: File, --selfcheck, Engine DLL & Log Dir (6 cases) =====
        exe_ok = os.path.isfile(app_exe) and os.path.getsize(app_exe) > 100 * 1024
        exe_sz = os.path.getsize(app_exe) if os.path.isfile(app_exe) else -1
        state.record("A1 app_exe_exists", exe_ok, u"bytes=%d path=%s" % (exe_sz, app_exe))

        sc_kv = {}
        sc_out = ""
        try:
            rc, sc_out, sc_err = _run_capture([app_exe, "--selfcheck"], timeout=60.0)
            sc_kv = _parse_kv_lines(sc_out)
            ok_a2 = (rc == 0 and sc_kv.get("PURECS_HOST_SELFCHECK") == "OK")
            state.record("A2 selfcheck_exit_zero", ok_a2,
                         u"rc=%d marker=%r err=%s" % (
                             rc, sc_kv.get("PURECS_HOST_SELFCHECK"), sc_err.strip()[:120]))
        except Exception as exc:
            state.record("A2 selfcheck_exit_zero", False, repr(exc))

        actual_ver = sc_kv.get("VERSION", "")
        state.record("A3 selfcheck_version_match",
                     actual_ver == args.expected_version,
                     u"expected=%r actual=%r" % (args.expected_version, actual_ver))

        engine_dll = sc_kv.get("ENGINE_DLL", "")
        engine_sha = sc_kv.get("ENGINE_SHA256", "")
        engine_ro = sc_kv.get("ENGINE_READONLY", "")
        sha_rx = re.compile(r"^[0-9a-fA-F]{64}$")
        ok_a4 = (
            bool(engine_dll) and
            os.path.isfile(engine_dll) and
            engine_ro.lower() == "true" and
            bool(sha_rx.match(engine_sha))
        )
        state.record("A4 selfcheck_engine_dll", ok_a4,
                     u"dll=%s ro=%s sha256=%s" % (engine_dll, engine_ro, engine_sha[:16]))

        ok_a5 = (
            sc_kv.get("WIZARD_BRIDGE") == "OK" and
            sc_kv.get("CAD_HOTKEY_CTRL") == "OK"
        )
        state.record("A5 selfcheck_bridge_and_hotkey", ok_a5,
                     u"bridge=%r hotkey=%r" % (
                         sc_kv.get("WIZARD_BRIDGE"), sc_kv.get("CAD_HOTKEY_CTRL")))

        data_dir = _plugin_data_dir()
        logs_dir = os.path.join(data_dir, "logs")
        try:
            if not os.path.isdir(logs_dir):
                os.makedirs(logs_dir)
            probe_f = os.path.join(logs_dir, ".xp_e2e_write_probe")
            with open(probe_f, "wb") as fh:
                fh.write(b"OK")
            os.remove(probe_f)
            state.record("A6 local_data_and_log_dir", True, u"logs_dir=%s" % logs_dir)
        except Exception as exc:
            state.record("A6 local_data_and_log_dir", False, repr(exc))

        # ===== Group 2: Launch GUI, Win32 Probe & 4 Screenshot Handshakes (6 cases) =====
        try:
            gui_proc = subprocess.Popen([app_exe], cwd=app_dir)
            time.sleep(2.5)
            alive = (gui_proc.poll() is None)
            state.record("B1 gui_launch_process", alive,
                         u"pid=%s rc=%s" % (gui_proc.pid, gui_proc.poll()))
        except Exception as exc:
            state.record("B1 gui_launch_process", False, repr(exc))

        main_info = None
        if gui_proc is not None and gui_proc.poll() is None:
            deadline = time.time() + GUI_READY_TIMEOUT
            while time.time() < deadline:
                main_info = _find_main_gui_window(args.expected_version, gui_proc.pid)
                if main_info is not None:
                    break
                if gui_proc.poll() is not None:
                    break
                time.sleep(0.5)
        if main_info is not None:
            main_hwnd = main_info[0]
            mw, mh = main_info[3], main_info[4]
            ok_b2 = (mw >= 700 and mh >= 480)
            state.record("B2 gui_main_window_probe", ok_b2,
                         u"hwnd=%d title=%r size=%dx%d" % (main_hwnd, main_info[2], mw, mh))
        else:
            state.record("B2 gui_main_window_probe", False, u"main window not found")

        try:
            if main_hwnd:
                _focus_window(main_hwnd)
            _screenshot_handshake(out_dir, "cad_home")
            state.record("B3 shot_cad_home", bool(main_hwnd), u"handshake_ack=True")
        except Exception as exc:
            state.record("B3 shot_cad_home", False, repr(exc))

        try:
            if main_hwnd:
                _send_ctrl_key(main_hwnd, VK_TAB)
                time.sleep(0.5)
            _screenshot_handshake(out_dir, "jd_home")
            state.record("B4 shot_jd_home", bool(main_hwnd), u"ctrl_tab_sent + ack=True")
        except Exception as exc:
            state.record("B4 shot_jd_home", False, repr(exc))

        try:
            if main_info is not None:
                # Click card 2 ("2 模板悬浮窗") approximate center in right half of JDPaint home panel
                left, top, right, bottom = main_info[5], main_info[6], main_info[7], main_info[8]
                w = right - left
                h = bottom - top
                _focus_window(main_hwnd)
                _click_screen_pt(left + int(w * 0.72), top + int(h * 0.24))
                time.sleep(0.5)
            _screenshot_handshake(out_dir, "jd_toggled")
            if main_info is not None:
                # Click again to restore floating bar state before opening settings
                left, top, right, bottom = main_info[5], main_info[6], main_info[7], main_info[8]
                _click_screen_pt(left + int((right - left) * 0.72), top + int((bottom - top) * 0.24))
            state.record("B5 shot_jd_toggled", bool(main_hwnd), u"toggled + ack=True")
        except Exception as exc:
            state.record("B5 shot_jd_toggled", False, repr(exc))

        try:
            if main_hwnd:
                _send_ctrl_key(main_hwnd, VK_OEM_COMMA)
                deadline = time.time() + 10.0
                while time.time() < deadline:
                    s_info = _find_settings_window(gui_proc.pid if gui_proc else None)
                    if s_info is not None:
                        settings_hwnd = s_info[0]
                        break
                    time.sleep(0.3)
            _screenshot_handshake(out_dir, "settings")
            ok_b6 = bool(settings_hwnd)
            if settings_hwnd:
                _close_hwnd(settings_hwnd)
                settings_hwnd = 0
                time.sleep(0.3)
            state.record("B6 shot_settings", ok_b6, u"settings_window_found=%s" % ok_b6)
        except Exception as exc:
            state.record("B6 shot_settings", False, repr(exc))

        # ===== Group 3: JDPaint 5.21 Probe & Config Isolation (2 cases) =====
        jd_win = _find_jdpaint_window()
        jd_exe = _find_first_existing(JDPAINT_PATHS)
        if jd_win is not None:
            state.record("C1 jdpaint_probe", True,
                         u"running title=%r size=%dx%d" % (jd_win[2], jd_win[3], jd_win[4]))
        elif jd_exe:
            state.record("C1 jdpaint_probe", True, u"installed path=%s" % jd_exe)
        else:
            state.record("C1 jdpaint_probe", False, u"JDPaint 5.21 not running or installed in known paths")

        try:
            polluted = []
            if os.path.isdir(app_dir):
                for fn in os.listdir(app_dir):
                    if fn.lower().startswith("gui_settings_") and fn.lower().endswith(".json"):
                        polluted.append(fn)
            ok_c2 = (len(polluted) == 0 and os.path.normcase(data_dir) != os.path.normcase(app_dir))
            state.record("C2 config_isolation_check", ok_c2,
                         u"data_dir=%s app_dir=%s polluted=%r" % (data_dir, app_dir, polluted))
        except Exception as exc:
            state.record("C2 config_isolation_check", False, repr(exc))

        # ===== Group 4: AutoCAD 2007 COM + Real DWG + 7 Sysvars + Engine + Undo (5 cases) =====
        acad_ok, acad_proc, acad_det = _ensure_acad_ready(out_dir, state)
        state.record("D1 autocad_com_ready", acad_ok, acad_det)

        fixture_src = _find_fixture_dwg(args.fixtures_dir)
        sysvars_before = {}
        if acad_ok and fixture_src:
            fixture_sha_before = _sha256_file(fixture_src)
            work_dwg = os.path.join(out_dir, "work_xp_e2e.dwg")
            temp_files.append(work_dwg)
            shutil.copyfile(fixture_src, work_dwg)
            rc_o, out_o, err_o = _acad_open_dwg(out_dir, work_dwg)
            kv_o = _parse_kv_lines(out_o)
            ent_cnt = 0
            try:
                ent_cnt = int(kv_o.get("ENTITY_COUNT", "0"))
            except ValueError:
                ent_cnt = 0
            dwg_opened = (rc_o == 0 and "OPEN_OK" in kv_o and ent_cnt > 0)
            state.record("D2 real_dwg_open_nosave", dwg_opened,
                         u"fixture=%s entities=%d err=%s" % (
                             os.path.basename(fixture_src), ent_cnt, err_o.strip()[:100]))
        else:
            state.record("D2 real_dwg_open_nosave", False,
                         u"acad_ok=%s fixture=%r" % (acad_ok, fixture_src))

        if dwg_opened:
            sv_ok, sv_msg, sysvars_before = _read_sysvars_7(out_dir, "before")
            state.record("D3 sysvars_baseline_readable", sv_ok,
                         u"%s keys=%r" % (sv_msg, sorted(sysvars_before.keys())))
        else:
            state.record("D3 sysvars_baseline_readable", False, u"skipped: DWG not open")

        if dwg_opened and engine_dll:
            dll_posix = engine_dll.replace("\\", "/")
            probe_out = os.path.join(out_dir, "engine_undo_probe.txt")
            temp_files.append(probe_out)
            probe_posix = probe_out.replace("\\", "/")
            lisp = "\n".join([
                "(progn",
                '  (setq __f (open "%s" "w"))' % probe_posix,
                '  (setq __nl (vl-catch-all-apply (quote command) (list "_.NETLOAD" "%s")))' % dll_posix,
                '  (setq __c0 (sslength (ssget "_X")))',
                '  (entmakex (list (cons 0 "LINE") (cons 10 (list 99000.0 99000.0 0.0)) (cons 11 (list 99010.0 99000.0 0.0))))',
                '  (setq __c1 (sslength (ssget "_X")))',
                '  (vl-catch-all-apply (quote command) (list "_.UNDO" "_1"))',
                '  (setq __c2 (sslength (ssget "_X")))',
                '  (write-line (strcat "NETLOAD_ERR=" (if (vl-catch-all-error-p __nl) (vl-catch-all-error-message __nl) "NONE")) __f)',
                '  (write-line (strcat "C0=" (itoa __c0)) __f)',
                '  (write-line (strcat "C1=" (itoa __c1)) __f)',
                '  (write-line (strcat "C2=" (itoa __c2)) __f)',
                "  (close __f)",
                "  (princ))",
            ])
            ok_l, l_txt = _acad_send_lisp(out_dir, lisp, wait_file=probe_out, wait_timeout=30.0)
            l_kv = _parse_kv_lines(l_txt) if ok_l else {}
            try:
                c0 = int(l_kv.get("C0", "-1"))
                c1 = int(l_kv.get("C1", "-1"))
                c2 = int(l_kv.get("C2", "-1"))
            except ValueError:
                c0, c1, c2 = -1, -1, -1
            sv_ok2, _sv_msg2, sysvars_after = _read_sysvars_7(out_dir, "after")
            sv_diff = {}
            if sysvars_before and sysvars_after:
                for k in SYSVARS_7:
                    if sysvars_before.get(k) != sysvars_after.get(k):
                        sv_diff[k] = (sysvars_before.get(k), sysvars_after.get(k))
            ok_d4 = (
                ok_l and
                l_kv.get("NETLOAD_ERR") == "NONE" and
                c0 > 0 and c1 == c0 + 1 and c2 == c0 and
                sv_ok2 and len(sv_diff) == 0
            )
            state.record("D4 engine_netload_undo_sysvars", ok_d4,
                         u"nl_err=%r c=%d->%d->%d sv_diff=%r" % (
                             l_kv.get("NETLOAD_ERR"), c0, c1, c2, sv_diff))
        else:
            state.record("D4 engine_netload_undo_sysvars", False,
                         u"skipped: dwg_opened=%s engine_dll=%r" % (dwg_opened, engine_dll))

        if dwg_opened:
            rc_c, out_c, err_c = _acad_close_dwg_nosave(out_dir)
            dwg_opened = False
            fixture_sha_after = _sha256_file(fixture_src) if fixture_src else ""
            ok_d5 = (rc_c == 0 and "CLOSE_OK=" in out_c and
                     fixture_sha_before == fixture_sha_after)
            state.record("D5 dwg_close_nosave_integrity", ok_d5,
                         u"rc=%d out=%s sha_unchanged=%s err=%s" % (
                             rc_c, out_c.strip(),
                             fixture_sha_before == fixture_sha_after,
                             err_c.strip()[:80]))
        else:
            state.record("D5 dwg_close_nosave_integrity", False, u"skipped: DWG not open")

        # ===== Group 5: Graceful Exit & Temp Cleanup (2 cases) =====
        if gui_proc is not None:
            try:
                if main_hwnd:
                    _close_hwnd(main_hwnd)
                deadline = time.time() + 10.0
                while time.time() < deadline and gui_proc.poll() is None:
                    time.sleep(0.25)
                clean_exit = (gui_proc.poll() is not None)
                if not clean_exit:
                    _terminate_proc(gui_proc)
                state.record("E1 gui_graceful_exit", clean_exit,
                             u"rc=%s" % gui_proc.poll())
                gui_proc = None
            except Exception as exc:
                state.record("E1 gui_graceful_exit", False, repr(exc))
        else:
            state.record("E1 gui_graceful_exit", False, u"gui_proc was not started")

        cleanup_errs = []
        for tf in temp_files:
            if tf and os.path.isfile(tf):
                try:
                    os.remove(tf)
                except OSError as exc:
                    cleanup_errs.append("%s:%s" % (os.path.basename(tf), exc))
        for fn in ("probe_acad.vbs", "open_dwg.vbs", "close_dwg.vbs",
                   "send_lisp.vbs", "xp_probe.lsp",
                   "sysvars_before.txt", "sysvars_after.txt"):
            fp = os.path.join(out_dir, fn)
            if os.path.isfile(fp):
                try:
                    os.remove(fp)
                except OSError as exc:
                    cleanup_errs.append("%s:%s" % (fn, exc))
        state.record("E2 temp_cleanup_ok", len(cleanup_errs) == 0,
                     u"errs=%r" % (cleanup_errs,))

    except Exception as exc:
        state.log(u"FATAL: %r" % (exc,))
        state.log(traceback.format_exc())
        state.record("Z_fatal_exception", False, repr(exc))
    finally:
        if dwg_opened:
            try:
                _acad_close_dwg_nosave(out_dir)
            except Exception as exc:
                state.log(u"finally close_dwg warn: %r" % (exc,))
        if settings_hwnd:
            _close_hwnd(settings_hwnd)
        if gui_proc is not None:
            _terminate_proc(gui_proc)
        if acad_proc is not None:
            _terminate_proc(acad_proc)
        state.write_done()

    passed = sum(1 for _n, ok, _d in state.results if ok)
    total = len(state.results)
    return 0 if (total >= 18 and passed == total) else 1


if __name__ == "__main__":
    sys.exit(main())
