# -*- coding: utf-8 -*-
"""Compile GdiTextPolylines.cs with .NET 2.0 csc (/warn:4 /warnaserror+) and compare 1:1 with V2 Python."""
from __future__ import print_function

import io
import math
import os
import subprocess
import sys

sys.dont_write_bytecode = True

HERE = os.path.dirname(os.path.abspath(__file__))
PURECS_ROOT = os.path.dirname(os.path.dirname(HERE))
CSC = r"C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"
TOLERANCE = 1.0e-4


def _find_v2_root():
    parent = os.path.dirname(PURECS_ROOT)
    candidates = []
    for name in os.listdir(parent):
        root = os.path.join(parent, name)
        target = os.path.join(root, "src", "layout_cad_text.py")
        if os.path.isfile(target):
            candidates.append(root)
    if not candidates:
        raise RuntimeError("Cannot find V2 project containing src/layout_cad_text.py")
    for root in candidates:
        if os.path.basename(root).startswith("CAD") and not root.endswith("PureCS"):
            return root
    return candidates[0]


V2_ROOT = _find_v2_root()
sys.path.insert(0, os.path.join(V2_ROOT, "src"))

import layout_cad_text  # noqa: E402


def _escape_text(value):
    return (
        value.replace(u"\\", u"\\\\")
        .replace(u"\t", u"\\t")
        .replace(u"\n", u"\\n")
        .replace(u"\r", u"\\r")
    )


def _build_cases():
    return [
        # (case_id, text, x, y, height, align, max_width, font_name, curve_steps, rotation_deg)
        ("A1_h12_r0_tc", u"A1", 100.0, 200.0, 12.0, "top_center", None, u"SimSun", 4, 0.0),
        ("A1_h12_r90_tc", u"A1", 100.0, 200.0, 12.0, "top_center", None, u"SimSun", 4, 90.0),
        ("A1_h25_r0_c", u"A1", 50.0, -30.0, 25.0, "center", None, u"SimSun", 4, 0.0),
        ("Z11_h15_r0_tc", u"Z11", 0.0, 0.0, 15.0, "top_center", None, u"SimSun", 4, 0.0),
        ("Z11_h15_r90_c", u"Z11", 12.5, 34.5, 15.0, "center", None, u"SimSun", 4, 90.0),
        ("Z11_h8_r0_bl", u"Z11", -10.0, 5.0, 8.0, "bottom_left", None, u"SimSun", 4, 0.0),
        ("board1_h18_r0_tc", u"1#\u677f", 300.0, 400.0, 18.0, "top_center", None, u"SimSun", 4, 0.0),
        ("board1_h18_r90_tc", u"1#\u677f", 300.0, 400.0, 18.0, "top_center", None, u"SimSun", 4, 90.0),
        ("board1_h30_r0_bl", u"1#\u677f", 0.0, 0.0, 30.0, "bottom_left", None, u"SimSun", 4, 0.0),
        ("qty4_h10_r0_tc", u"4\u4ef6", 500.0, 600.0, 10.0, "top_center", None, u"SimSun", 4, 0.0),
        ("qty4_h10_r90_c", u"4\u4ef6", 500.0, 600.0, 10.0, "center", None, u"SimSun", 4, 90.0),
        ("qty4_h22_r45_c", u"4\u4ef6", 20.0, 20.0, 22.0, "center", None, u"SimSun", 4, 45.0),
        ("dim_h12_r0_bl", u"1200x2400", 10.0, 20.0, 12.0, "bottom_left", None, u"SimSun", 4, 0.0),
        ("dim_h12_r90_bl", u"1200x2400", 10.0, 20.0, 12.0, "bottom_left", None, u"SimSun", 4, 90.0),
        ("dim_h20_mw50_tc", u"1200x2400", 100.0, 100.0, 20.0, "top_center", 50.0, u"SimSun", 4, 0.0),
        ("dim_h6_r-90_c", u"1200x2400", -40.0, 80.0, 6.0, "center", None, u"SimSun", 4, -90.0),
        ("mixed_h14_s6_r0", u"A1-1#\u677f 4\u4ef6", 0.0, 0.0, 14.0, "center", 120.0, u"SimSun", 6, 0.0),
        ("mixed_h5_r0", u"A1 1#\u677f", 1.0, 2.0, 5.0, "top_center", None, u"SimSun", 4, 0.0),
        ("empty_text", u"", 0.0, 0.0, 12.0, "top_center", None, u"SimSun", 4, 0.0),
        ("space_only", u"   ", 0.0, 0.0, 12.0, "top_center", None, u"SimSun", 4, 0.0),
        ("zero_height", u"A1", 0.0, 0.0, 0.0, "top_center", None, u"SimSun", 4, 0.0),
    ]


def _parse_cs_output(path):
    results = {}
    current_id = None
    current_polys = None
    with io.open(path, "r", encoding="utf-8") as handle:
        for raw_line in handle:
            line = raw_line.rstrip("\r\n")
            if not line:
                continue
            parts = line.split("\t")
            if parts[0] == "CASE":
                current_id = parts[1]
                expected_count = int(parts[2])
                current_polys = []
                results[current_id] = (expected_count, current_polys)
            elif parts[0] == "POLY":
                vcount = int(parts[2])
                pts = []
                for idx in range(3, 3 + vcount):
                    sx, sy = parts[idx].split(",")
                    pts.append((float(sx), float(sy)))
                current_polys.append(pts)
    final = {}
    for cid, (expected_count, polys) in results.items():
        if len(polys) != expected_count:
            raise RuntimeError("Output parse mismatch for %s: %d != %d" % (cid, len(polys), expected_count))
        final[cid] = polys
    return final


def main():
    exe_path = os.path.join(HERE, "GdiTextCompareRunner.exe")
    cases_path = os.path.join(HERE, "_cases_tmp.tsv")
    out_path = os.path.join(HERE, "_out_tmp.tsv")
    gdi_src = os.path.join(PURECS_ROOT, "src", "Infra", "Graphics", "GdiTextPolylines.cs")
    runner_src = os.path.join(HERE, "GdiTextCompareRunner.cs")

    try:
        # 1) Compile with csc.exe /platform:x86 /warn:4 /warnaserror+
        cmd = [
            CSC,
            "/nologo",
            "/target:exe",
            "/platform:x86",
            "/warn:4",
            "/warnaserror+",
            "/codepage:65001",
            "/r:System.dll",
            "/out:" + exe_path,
            gdi_src,
            runner_src,
        ]
        proc = subprocess.Popen(cmd, cwd=PURECS_ROOT, stdout=subprocess.PIPE, stderr=subprocess.STDOUT)
        comp_out, _ = proc.communicate()
        if not isinstance(comp_out, str):
            comp_out = comp_out.decode("utf-8", "replace")
        print("[compile] cmd=%s" % " ".join(cmd))
        print("[compile] exit=%d" % proc.returncode)
        if comp_out.strip():
            print(comp_out.rstrip())
        else:
            print("[compile] 0 warnings, 0 errors")
        if proc.returncode != 0:
            return 1

        # 2) Write test cases
        cases = _build_cases()
        with io.open(cases_path, "w", encoding="utf-8", newline="\n") as handle:
            for item in cases:
                cid, text, x, y, h, align, mw, font, steps, rot = item
                mw_s = u"" if mw is None else (u"%.17g" % mw)
                row = u"\t".join([
                    cid,
                    _escape_text(text),
                    u"%.17g" % x,
                    u"%.17g" % y,
                    u"%.17g" % h,
                    align,
                    mw_s,
                    font,
                    u"%d" % steps,
                    u"%.17g" % rot,
                ])
                handle.write(row + u"\n")

        # 3) Run C# runner
        run_proc = subprocess.Popen(
            [exe_path, cases_path, out_path],
            cwd=HERE,
            stdout=subprocess.PIPE,
            stderr=subprocess.STDOUT,
        )
        run_out, _ = run_proc.communicate()
        if not isinstance(run_out, str):
            run_out = run_out.decode("utf-8", "replace")
        print("[run_cs] exit=%d %s" % (run_proc.returncode, run_out.strip()))
        if run_proc.returncode != 0:
            return 1

        cs_results = _parse_cs_output(out_path)

        # 4) Compare against V2 Python layout_cad_text.text_to_polylines
        passed = 0
        failed = 0
        global_max_err = 0.0
        for item in cases:
            cid, text, x, y, h, align, mw, font, steps, rot = item
            py_polys = layout_cad_text.text_to_polylines(
                text, x, y, h,
                align=align,
                max_width=mw,
                font_name=font,
                curve_steps=steps,
                rotation_deg=rot,
            )
            cs_polys = cs_results.get(cid)
            if cs_polys is None:
                print("FAIL %s: missing C# result" % cid)
                failed += 1
                continue
            if len(py_polys) != len(cs_polys):
                print("FAIL %s: contour count py=%d cs=%d" % (cid, len(py_polys), len(cs_polys)))
                failed += 1
                continue

            case_ok = True
            case_max_err = 0.0
            total_pts = 0
            for c_idx in range(len(py_polys)):
                pp = py_polys[c_idx]
                cp = cs_polys[c_idx]
                if len(pp) != len(cp):
                    print("FAIL %s: contour[%d] vertex count py=%d cs=%d" % (cid, c_idx, len(pp), len(cp)))
                    case_ok = False
                    break
                total_pts += len(pp)
                for p_idx in range(len(pp)):
                    ex = abs(pp[p_idx][0] - cp[p_idx][0])
                    ey = abs(pp[p_idx][1] - cp[p_idx][1])
                    err = max(ex, ey)
                    if err > case_max_err:
                        case_max_err = err
                    if err > TOLERANCE:
                        print("FAIL %s: contour[%d][%d] py=(%.6f,%.6f) cs=(%.6f,%.6f) err=%.3e" % (
                            cid, c_idx, p_idx, pp[p_idx][0], pp[p_idx][1], cp[p_idx][0], cp[p_idx][1], err))
                        case_ok = False
                        break
                if not case_ok:
                    break

            if case_max_err > global_max_err:
                global_max_err = case_max_err
            if case_ok:
                print("PASS %-20s contours=%-3d verts=%-4d max_err=%.3e" % (
                    cid, len(py_polys), total_pts, case_max_err))
                passed += 1
            else:
                failed += 1

        print("SUMMARY total=%d passed=%d failed=%d global_max_err=%.3e tol=%.1e" % (
            len(cases), passed, failed, global_max_err, TOLERANCE))
        return 0 if failed == 0 else 1
    finally:
        for p in (exe_path, cases_path, out_path):
            if os.path.isfile(p):
                os.remove(p)


if __name__ == "__main__":
    sys.exit(main())
