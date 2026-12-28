# -*- coding: utf-8 -*-
import os
import sys
import time

os.environ["ACUT_COM"] = "direct"
V2_SRC = r"C:\Users\HaHa\Desktop\ge\CAD插件_V1.7.16_T3交接独立版\src"
sys.path.insert(0, V2_SRC)

import acom
import autocut as ac
import cad_runtime as cr

PROBE_DIR = os.path.dirname(os.path.abspath(__file__))
EXE_PATH = os.path.join(PROBE_DIR, "SingleExeProbe.exe")
MARKER_PATH = os.path.join(PROBE_DIR, "probe_result.txt")

def retry(fn, tries=20, delay=0.25):
    last = None
    for _ in range(tries):
        try:
            return fn()
        except Exception as e:
            last = e
            time.sleep(delay)
    raise last

def main():
    # Send ESC to clear any stuck interactive prompt without touching user's drawing
    try:
        cr.clear_cad_command()
        time.sleep(0.4)
    except Exception as e:
        print("clear_cad_command note:", e)

    app = acom.connect_any(("AutoCAD.Application.17", "AutoCAD.Application"), timeout=10.0)
    print("Connected! Version:", retry(lambda: app.get("Version")))
    docs = retry(lambda: app.get("Documents"))
    cnt = retry(lambda: docs.get("Count"))
    print("Docs count:", cnt)
    for i in range(cnt):
        d = retry(lambda: docs.call("Item", i))
        print("  Doc[%d]: name=%s" % (i, retry(lambda: d.get("Name"))))

    new_doc = retry(lambda: docs.call("Add"))
    time.sleep(1.0)
    print("Created temp doc:", retry(lambda: new_doc.get("Name")))

    if os.path.exists(MARKER_PATH):
        os.remove(MARKER_PATH)

    exe_lisp = EXE_PATH.replace("\\", "/")
    cmd1 = '(setvar "CMDECHO" 0)(command "_.NETLOAD" "%s")(princ)\n' % exe_lisp
    print("Sending NETLOAD:", cmd1.strip())
    retry(lambda: new_doc.call("SendCommand", cmd1))
    time.sleep(2.5)

    print("Sending PURECS_PROBE...")
    retry(lambda: new_doc.call("SendCommand", "PURECS_PROBE\n"))
    time.sleep(2.0)

    try:
        print("LASTPROMPT:", repr(retry(lambda: new_doc.call("GetVariable", "LASTPROMPT"))))
    except Exception as e:
        print("LASTPROMPT err:", e)

    if os.path.exists(MARKER_PATH):
        with open(MARKER_PATH, "r", encoding="utf-8", errors="replace") as f:
            print("=== probe_result.txt ===")
            print(f.read())
    else:
        print("probe_result.txt NOT CREATED!")

    try:
        retry(lambda: new_doc.call("Close", False))
        print("Closed temp doc safely.")
    except Exception as e:
        print("Close temp doc err:", e)

if __name__ == "__main__":
    main()
