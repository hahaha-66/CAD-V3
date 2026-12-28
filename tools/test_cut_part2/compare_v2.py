# -*- coding: utf-8 -*-
"""Compile src/Core/Cut/*.cs with .NET 2.0 csc.exe (/warn:4 /warnaserror+) and verify 1:1 parity against V2 Python."""
import math
import os
import random
import subprocess
import sys

HERE = os.path.dirname(os.path.abspath(__file__))
PURECS_ROOT = os.path.dirname(os.path.dirname(HERE))
V2_ROOT = os.path.join(os.path.dirname(PURECS_ROOT), "CAD\u63d2\u4ef6_V1.7.16_T3\u4ea4\u63a5\u72ec\u7acb\u7248")
CSC_EXE = r"C:\Windows\Microsoft.NET\Framework\v2.0.50727\csc.exe"
CUT_DIR = os.path.join(PURECS_ROOT, "src", "Core", "Cut")
RUNNER_CS = os.path.join(HERE, "CutPart2CompareRunner.cs")
RUNNER_EXE = os.path.join(HERE, "_cut_part2_compare.exe")

sys.path.insert(0, os.path.join(V2_ROOT, "src"))
import acut_geometry as geo
from core.cut import curves_and_hits as ch
from core.cut import offset_and_paths as op
from core.cut import faces_and_planning as fp

TOL = 1e-6


def _r(v):
    return repr(float(v))


def _fp(p):
    return "%s,%s" % (_r(p[0]), _r(p[1]))


def _fpts(pts):
    return ";".join(_fp(p) for p in pts) if pts else ""


def _fdbls(vals):
    return ";".join(_r(v) for v in vals) if vals else ""


def _fent(h, e):
    return "%s|%s|%s|%s|%s" % (
        h, e.get("layer", "0"), "1" if e.get("closed", True) else "0",
        _fpts(e["pts"]), _fdbls(e["bul"]))


def _fents(ents):
    return "~".join(_fent(h, e) for h, e in ents.items())


def _floop(L):
    return "%s|%s|%s|%s" % (
        L.get("h", ""), _fpts(L["V"]), _fdbls(L["B"]), _r(L.get("area", 0.0)))


def _floops(loops):
    return "~".join(_floop(L) for L in loops)


def _ftie(t):
    if isinstance(t, dict):
        p0, p1, bb = t["p0"], t["p1"], t.get("bb")
        bul = float(t.get("bulge") or 0.0)
        tup = "0"
        h = t.get("handle", t.get("h", ""))
        path = t.get("path")
    else:
        p0, p1, bb = t[0], t[1], t[2]
        bul = 0.0
        tup = "1"
        h = ""
        path = t[3] if len(t) > 3 else None
    bbs = "%s,%s,%s,%s" % (_r(bb[0]), _r(bb[1]), _r(bb[2]), _r(bb[3])) if bb is not None else ""
    return "%s|%s|%s|%s|%s|%s|%s" % (_fp(p0), _fp(p1), bbs, _r(bul), tup, h, _fpts(path))


def _fties(ties):
    return "~".join(_ftie(t) for t in ties)


def _fedge(e):
    return "%d|%d|%s|%s|%s" % (
        e["a"], e["b"], _r(e.get("bulge") or 0.0),
        "1" if e.get("cut") else "0", _fpts(e.get("path")))


def _fedges(edges):
    return "~".join(_fedge(e) for e in edges)


def _fbox(b):
    return "%s,%s,%s,%s" % (_r(b[0]), _r(b[1]), _r(b[2]), _r(b[3]))


def _rect_pts(x0, y0, x1, y1):
    return [(x0, y0), (x1, y0), (x1, y1), (x0, y1)]


def _rect_ent(h, x0, y0, x1, y1, layer="0", closed=True):
    return {"h": h, "layer": layer, "closed": closed,
            "pts": _rect_pts(x0, y0, x1, y1), "bul": [0.0, 0.0, 0.0, 0.0]}


def _circle_ent(h, cx, cy, r, layer="0", ccw=True):
    b = 1.0 if ccw else -1.0
    return {"h": h, "layer": layer, "closed": True,
            "pts": [(cx - r, cy), (cx + r, cy)], "bul": [b, b]}


def _regular_poly(cx, cy, r, n):
    return [(cx + r * math.cos(2.0 * math.pi * i / n),
             cy + r * math.sin(2.0 * math.pi * i / n)) for i in range(n)]


def _make_tie(p0, p1, path=None, bulge=0.0, handle="T", tuple_style=False):
    if abs(bulge) >= 1e-12:
        bb = geo.seg_bbox_exact(p0, p1, bulge)
    elif path and len(path) >= 2:
        bb = (min(p[0] for p in path), min(p[1] for p in path),
              max(p[0] for p in path), max(p[1] for p in path))
    else:
        bb = (min(p0[0], p1[0]), min(p0[1], p1[1]),
              max(p0[0], p1[0]), max(p0[1], p1[1]))
    if tuple_style:
        return (p0, p1, bb, path) if path is not None else (p0, p1, bb)
    return {"p0": p0, "p1": p1, "bb": bb, "path": path, "bulge": bulge, "handle": handle}


def _pp_pt(s):
    x, y = s.split(",")
    return (float(x), float(y))


def _pp_pts(s):
    return [_pp_pt(item) for item in s.split(";") if item] if s else []


def _pp_dbls(s):
    return [float(item) for item in s.split(";") if item] if s else []


def _pt_dist(a, b):
    return math.hypot(a[0] - b[0], a[1] - b[1])


def _piece_sig(pts, bl):
    """Canonical signature for comparing a piece independent of starting vertex/winding."""
    area = geo.area_exact(pts, bl)
    xs = [p[0] for p in pts]
    ys = [p[1] for p in pts]
    cx = sum(xs) / float(len(pts))
    cy = sum(ys) / float(len(pts))
    return (len(pts), area, cx, cy, min(xs), min(ys), max(xs), max(ys))


def compile_runner():
    cs_files = sorted(
        os.path.join(CUT_DIR, fn) for fn in os.listdir(CUT_DIR) if fn.endswith(".cs"))
    cs_files.append(RUNNER_CS)
    cmd = [
        CSC_EXE,
        "/nologo",
        "/target:exe",
        "/platform:x86",
        "/warn:4",
        "/warnaserror+",
        "/codepage:65001",
        "/out:" + RUNNER_EXE,
    ] + cs_files
    proc = subprocess.Popen(cmd, stdout=subprocess.PIPE, stderr=subprocess.PIPE)
    out, err = proc.communicate()
    stdout_s = out.decode("mbcs", errors="replace").strip()
    stderr_s = err.decode("mbcs", errors="replace").strip()
    if stdout_s:
        print("CSC STDOUT:", stdout_s)
    if stderr_s:
        print("CSC STDERR:", stderr_s)
    if proc.returncode != 0:
        raise RuntimeError("csc.exe failed with exit %d" % proc.returncode)
    print("CSC COMPILE OK: %d source files, 0 warnings, 0 errors" % len(cs_files))


def run_suite():
    compile_runner()
    proc = subprocess.Popen(
        [RUNNER_EXE],
        stdin=subprocess.PIPE,
        stdout=subprocess.PIPE,
        stderr=subprocess.PIPE,
    )
    passed = [0]
    failed = [0]

    def send(line):
        proc.stdin.write((line + "\n").encode("utf-8"))
        proc.stdin.flush()
        resp = proc.stdout.readline().decode("utf-8").rstrip("\r\n")
        if not resp:
            err = proc.stderr.read().decode("utf-8", errors="replace")
            raise RuntimeError("Runner EOF on %r; stderr=%s" % (line[:80], err))
        return resp

    def check(name, ok, detail=""):
        if ok:
            passed[0] += 1
        else:
            failed[0] += 1
            print("FAIL [%s]: %s" % (name, detail))

    def check_close(name, a, b, tol=TOL):
        diff = abs(a - b)
        check(name, diff <= tol, "py=%r cs=%r diff=%r" % (a, b, diff))

    def check_pt(name, a, b, tol=TOL):
        d = _pt_dist(a, b)
        check(name, d <= tol, "py=%r cs=%r dist=%r" % (a, b, d))

    def check_ring_plan(name, outer, holes, ents, ties, over_mm=0.0, use_grid=False, use_local=False, expect_err=False):
        grid = op._build_tie_grid(ties) if use_grid else None
        py_err = None
        py_res = None
        py_fault = [False, []]

        def py_hook(uncut, _outer, _ents):
            py_fault[0] = True
            py_fault[1] = list(uncut)

        try:
            fn = fp._plan_ring_local if use_local else fp.plan_ring
            py_res = fn(
                {"outer": outer, "holes": holes}, ents, ties,
                verbose=False, tie_grid=grid,
                over_mm_fn=lambda: over_mm, fault_hook=py_hook)
        except Exception as exc:
            py_err = str(exc)

        cmd = "\t".join([
            "PLAN_RING", outer, ",".join(holes),
            _fents(ents), _fties(ties), _r(over_mm),
            "1" if use_grid else "0", "1" if use_local else "0"
        ])
        resp = send(cmd)
        if expect_err or py_err is not None:
            parts = resp.split("\t", 3)
            ok = (py_err is not None and parts[0] == "ERR" and (parts[1] == "1") == py_fault[0])
            check(name + ".err", ok, "py_err=%r py_fault=%r cs=%r" % (py_err, py_fault, resp))
            return
        if py_res is None:
            check(name + ".none", resp == "NONE", "cs=%r" % resp)
            return
        parts = resp.split("\t")
        if parts[0] != "OK":
            check(name + ".ok", False, "cs=%r" % resp)
            return
        check(name + ".handle", parts[1] == py_res["handle"], "%r vs %r" % (parts[1], py_res["handle"]))
        cs_holes = [h for h in parts[2].split(",") if h]
        check(name + ".holes", cs_holes == list(py_res["holes"]), "%r vs %r" % (cs_holes, py_res["holes"]))
        check(name + ".ring", parts[3] == "1" and py_res["ring"], parts[3])
        check(name + ".layer", parts[4] == py_res["layer"], "%r vs %r" % (parts[4], py_res["layer"]))
        check_close(name + ".a_orig", py_res["a_orig"], float(parts[5]))
        check_close(name + ".a_outer", py_res["a_outer"], float(parts[6]))
        check_close(name + ".a_hole", py_res["a_hole"], float(parts[7]))
        check_close(name + ".a_sum", py_res["a_sum"], float(parts[8]))
        check_close(name + ".over", py_res["over"], float(parts[9]))
        check(name + ".bad", int(parts[10]) == py_res["bad"], "%r vs %r" % (parts[10], py_res["bad"]))

        cs_pieces = []
        for item in parts[11].split("~"):
            if not item:
                continue
            pnm, parea, ppts_s, pbl_s = item.split("|")
            cs_pieces.append((pnm, float(parea), _pp_pts(ppts_s), _pp_dbls(pbl_s)))
        py_pieces = py_res["pieces"]
        check(name + ".count", len(cs_pieces) == len(py_pieces),
              "py=%d cs=%d" % (len(py_pieces), len(cs_pieces)))
        if len(cs_pieces) != len(py_pieces):
            return
        # Match pieces strictly (order should match 1:1; also assert vertex/bulge/area/coord tolerance)
        for i in range(len(py_pieces)):
            py_nm, py_pts, py_bl = py_pieces[i]
            cs_nm, cs_area, cs_pts, cs_bl = cs_pieces[i]
            check(name + ".p%d.nm" % i, py_nm == cs_nm, "%r vs %r" % (py_nm, cs_nm))
            check(name + ".p%d.npts" % i, len(py_pts) == len(cs_pts),
                  "py=%d cs=%d" % (len(py_pts), len(cs_pts)))
            check_close(name + ".p%d.area" % i, geo.area_exact(py_pts, py_bl), cs_area)
            if len(py_pts) == len(cs_pts):
                for j in range(len(py_pts)):
                    check_pt(name + ".p%d.v%d" % (i, j), py_pts[j], cs_pts[j])
                    check_close(name + ".p%d.b%d" % (i, j), py_bl[j], cs_bl[j])

    try:
        # 1. DEFAULT_CFG & _noop_log
        r = send("DEFAULT_CFG").split("\t")
        check_close("cfg.bbox_margin", fp.DEFAULT_CFG["bbox_margin"], float(r[0]))
        check_close("cfg.area_tol_rel", fp.DEFAULT_CFG["area_tol_rel"], float(r[1]))
        check_close("cfg.sum_tol_rel", fp.DEFAULT_CFG["sum_tol_rel"], float(r[2]))

        # 2. _nearest_loop / _loop_of / _in_material / _dist_loops
        outer_v = _regular_poly(0.0, 0.0, 100.0, 24)
        hole_v = _regular_poly(0.0, 0.0, 40.0, 16)
        poly_loops = [
            {"h": "OUT", "V": outer_v, "B": [0.0] * len(outer_v), "area": geo.area_exact(outer_v, [0.0] * len(outer_v))},
            {"h": "HOL", "V": hole_v, "B": [0.0] * len(hole_v), "area": geo.area_exact(hole_v, [0.0] * len(hole_v))},
        ]
        arc_loops = [
            {"h": "O", "V": [(-100.0, 0.0), (100.0, 0.0)], "B": [1.0, 1.0], "area": math.pi * 100.0 ** 2},
            {"h": "H", "V": [(-40.0, 0.0), (40.0, 0.0)], "B": [1.0, 1.0], "area": math.pi * 40.0 ** 2},
        ]
        rng = random.Random(42)
        for idx in range(30):
            pt = (rng.uniform(-130.0, 130.0), rng.uniform(-130.0, 130.0))
            for label, lps in [("poly", poly_loops), ("arc", arc_loops)]:
                nl_py = fp._nearest_loop(pt, lps[0])
                nl_cs = send("\t".join(["NEAREST_LOOP", _r(pt[0]), _r(pt[1]), _floop(lps[0]), "1"])).split("\t")
                check("nearest.%s.%d.i" % (label, idx), nl_py[0] == int(nl_cs[0]))
                check_close("nearest.%s.%d.t" % (label, idx), nl_py[1], float(nl_cs[1]))
                check_close("nearest.%s.%d.d" % (label, idx), nl_py[2], float(nl_cs[2]))

                lo_py = fp._loop_of(pt, lps)
                lo_cs = send("\t".join(["LOOP_OF", _r(pt[0]), _r(pt[1]), _floops(lps), "1"])).split("\t")
                check("loop_of.%s.%d.li" % (label, idx), lo_py[0] == int(lo_cs[0]))
                check("loop_of.%s.%d.si" % (label, idx), lo_py[1] == int(lo_cs[1]))
                check_close("loop_of.%s.%d.t" % (label, idx), lo_py[2], float(lo_cs[2]))
                check_close("loop_of.%s.%d.d" % (label, idx), lo_py[3], float(lo_cs[3]))

                im_py = fp._in_material(pt, lps)
                im_cs = send("\t".join(["IN_MATERIAL", _r(pt[0]), _r(pt[1]), _floops(lps), "64"])) == "1"
                check("in_mat.%s.%d" % (label, idx), im_py == im_cs, "py=%r cs=%r pt=%r" % (im_py, im_cs, pt))

                dl_py = fp._dist_loops(pt, lps)
                dl_cs = float(send("\t".join(["DIST_LOOPS", _r(pt[0]), _r(pt[1]), _floops(lps)])))
                check_close("dist_loops.%s.%d" % (label, idx), dl_py, dl_cs)

        # 3. _path_hits
        for pidx, path in enumerate([
            [(-120.0, 0.0), (120.0, 0.0)],
            [(-120.0, 15.0), (0.0, 25.0), (120.0, -15.0)],
            [(-110.0, -110.0), (0.0, 10.0), (110.0, 110.0)],
        ]):
            for label, lps in [("poly", poly_loops), ("arc", arc_loops)]:
                ph_py = fp._path_hits(path, lps)
                ph_cs_raw = send("\t".join(["PATH_HITS", _fpts(path), _floops(lps)]))
                ph_cs = []
                if ph_cs_raw:
                    for item in ph_cs_raw.split("~"):
                        s_val, pt_s = item.split("|")
                        ph_cs.append((float(s_val), _pp_pt(pt_s)))
                check("path_hits.%s.%d.len" % (label, pidx), len(ph_py) == len(ph_cs),
                      "py=%d cs=%d" % (len(ph_py), len(ph_cs)))
                for k in range(min(len(ph_py), len(ph_cs))):
                    check_close("path_hits.%s.%d.%d.s" % (label, pidx, k), ph_py[k][0], ph_cs[k][0])
                    check_pt("path_hits.%s.%d.%d.p" % (label, pidx, k), ph_py[k][1], ph_cs[k][1])

        # 4. ring_chords (straight, polyline, arc, tuple-style, dedupe, short-extend)
        rc_ties = [
            _make_tie((-120.0, 0.0), (120.0, 0.0), handle="T1"),
            _make_tie((0.0, -120.0), (0.0, 120.0), handle="T2", tuple_style=True),
            _make_tie((-120.0, 20.0), (120.0, 20.0), path=[(-120.0, 20.0), (0.0, 50.0), (120.0, 20.0)], handle="T3"),
            _make_tie((-120.0, -10.0), (120.0, -10.0), bulge=0.25, handle="T4"),
            # duplicate of T1 reversed
            _make_tie((120.0, 0.0), (-120.0, 0.0), handle="T1dup"),
            # duplicate of T4 arc with different bulge -> must NOT dedupe
            _make_tie((-120.0, -10.0), (120.0, -10.0), bulge=-0.25, handle="T4b"),
            # short tie strictly inside material -> auto-extend test
            _make_tie((40.5, 0.0), (99.5, 0.0), handle="T5ext"),
            # grazing hole boundary -> skipped
            _make_tie((-120.0, 40.0), (120.0, 40.0), handle="T6graze"),
        ]
        for use_grid in [False, True]:
            grid = op._build_tie_grid(rc_ties) if use_grid else None
            rc_py = fp.ring_chords(rc_ties, arc_loops, verbose=False, tie_grid=grid)
            rc_cs_raw = send("\t".join(["RING_CHORDS", _fties(rc_ties), _floops(arc_loops), "1" if use_grid else "0"]))
            rc_cs = [item.split("|") for item in rc_cs_raw.split("~") if item]
            check("ring_chords.g%d.len" % (1 if use_grid else 0), len(rc_py) == len(rc_cs),
                  "py=%d cs=%d" % (len(rc_py), len(rc_cs)))
            for k in range(min(len(rc_py), len(rc_cs))):
                c_py = rc_py[k]
                c_cs = rc_cs[k]
                check_pt("ring_chords.g%d.%d.p0" % (use_grid, k), c_py["p0"], _pp_pt(c_cs[0]))
                check_pt("ring_chords.g%d.%d.p1" % (use_grid, k), c_py["p1"], _pp_pt(c_cs[1]))
                check_close("ring_chords.g%d.%d.bul" % (use_grid, k), float(c_py.get("bulge") or 0.0), float(c_cs[2]))
                cs_path = _pp_pts(c_cs[3])
                py_path = c_py.get("path") or []
                check("ring_chords.g%d.%d.plen" % (use_grid, k), len(py_path) == len(cs_path))
                for m in range(min(len(py_path), len(cs_path))):
                    check_pt("ring_chords.g%d.%d.pp%d" % (use_grid, k, m), py_path[m], cs_path[m])

        # 5. _edge_dirs & _edge_curvatures
        ed_nodes = [(0.0, 0.0), (100.0, 0.0), (50.0, 50.0)]
        for eidx, e in enumerate([
            {"a": 0, "b": 1, "bulge": 0.0, "cut": False, "path": None},
            {"a": 0, "b": 1, "bulge": 0.5, "cut": False, "path": None},
            {"a": 0, "b": 1, "bulge": -1.0, "cut": True, "path": None},
            {"a": 0, "b": 1, "bulge": 0.0, "cut": True, "path": [(0.0, 0.0), (0.0, 0.0), (20.0, 30.0), (80.0, 10.0), (100.0, 0.0)]},
        ]):
            d_py = fp._edge_dirs(e, ed_nodes)
            d_cs = send("\t".join(["EDGE_DIRS", _fpts(ed_nodes), _fedge(e)])).split("\t")
            check_pt("edge_dirs.%d.0" % eidx, d_py[0], _pp_pt(d_cs[0]))
            check_pt("edge_dirs.%d.1" % eidx, d_py[1], _pp_pt(d_cs[1]))

            k_py = fp._edge_curvatures(e, ed_nodes)
            k_cs = send("\t".join(["EDGE_CURVATURES", _fpts(ed_nodes), _fedge(e)])).split("\t")
            check_close("edge_curv.%d.0" % eidx, k_py[0], float(k_cs[0]))
            check_close("edge_curv.%d.1" % eidx, k_py[1], float(k_cs[1]))

        # 6. _sort_vertex_halfedges (curvature tie-break + +-pi wrap)
        for sidx, entries in enumerate([
            [(0, 0, (1, 0), 0.0, 0.02), (1, 0, (1, 0), 1e-6, -0.02), (2, 0, (1, 0), 0.0, 0.0), (3, 0, (0, 1), math.pi / 2, 0.0)],
            [(0, 0, (-1, 0), math.pi - 1e-6, 0.01), (1, 0, (-1, 0), -math.pi + 1e-6, -0.01),
             (2, 0, (-1, 0), math.pi, 0.0), (3, 0, (0, -1), -math.pi / 2, 0.0), (4, 0, (1, 0), 0.0, 0.0)],
            [(0, 0, (-1, 0), math.pi - 1e-7, 0.05), (1, 0, (-1, 0), -math.pi + 1e-7, -0.05)],
        ]):
            lst_py = list(entries)
            fp._sort_vertex_halfedges(lst_py)
            enc = "~".join("%d|%d|%s|%s" % (t[0], t[1], _r(t[3]), _r(t[4])) for t in entries)
            cs_out = send("SORT_HE\t" + enc)
            py_out = ";".join("%d,%d" % (t[0], t[1]) for t in lst_py)
            check("sort_he.%d" % sidx, py_out == cs_out, "py=%s cs=%s" % (py_out, cs_out))

        # 7. _graph_faces & _face_poly (concentric circles + square cross + tangent arc)
        gf_cases = [
            # concentric circles (2-vertex semicircles)
            ([(-100.0, 0.0), (100.0, 0.0), (-40.0, 0.0), (40.0, 0.0)],
             [{"a": 0, "b": 1, "bulge": 1.0, "cut": False, "path": None},
              {"a": 1, "b": 0, "bulge": 1.0, "cut": False, "path": None},
              {"a": 2, "b": 3, "bulge": 1.0, "cut": False, "path": None},
              {"a": 3, "b": 2, "bulge": 1.0, "cut": False, "path": None}]),
            # square with polyline diagonal cut
            ([(0.0, 0.0), (100.0, 0.0), (100.0, 100.0), (0.0, 100.0)],
             [{"a": 0, "b": 1, "bulge": 0.0, "cut": False, "path": None},
              {"a": 1, "b": 2, "bulge": 0.0, "cut": False, "path": None},
              {"a": 2, "b": 3, "bulge": 0.0, "cut": False, "path": None},
              {"a": 3, "b": 0, "bulge": 0.0, "cut": False, "path": None},
              {"a": 0, "b": 2, "bulge": 0.0, "cut": True, "path": [(0.0, 0.0), (60.0, 40.0), (100.0, 100.0)]}]),
            # tangent lens (arc + chord + reverse arc)
            ([(0.0, 0.0), (100.0, 0.0)],
             [{"a": 0, "b": 1, "bulge": 0.4, "cut": False, "path": None},
              {"a": 0, "b": 1, "bulge": 0.0, "cut": True, "path": None},
              {"a": 0, "b": 1, "bulge": -0.4, "cut": False, "path": None}]),
        ]
        for gidx, (nodes, edges) in enumerate(gf_cases):
            faces_py = fp._graph_faces(nodes, edges)
            cs_raw = send("\t".join(["GRAPH_FACES", _fpts(nodes), _fedges(edges)]))
            py_raw = "~".join(";".join("%d,%d" % (he[0], he[1]) for he in cyc) for cyc in faces_py)
            check("graph_faces.%d" % gidx, py_raw == cs_raw, "py=%s cs=%s" % (py_raw, cs_raw))
            for fidx, cyc in enumerate(faces_py):
                pts_py, bl_py, cut_py = fp._face_poly(cyc, edges, nodes)
                cyc_s = ";".join("%d,%d" % (he[0], he[1]) for he in cyc)
                r = send("\t".join(["FACE_POLY", _fpts(nodes), _fedges(edges), cyc_s])).split("\t")
                pts_cs = _pp_pts(r[0])
                bl_cs = _pp_dbls(r[1])
                cut_cs = [x == "1" for x in r[2].split(";") if x]
                check("face_poly.%d.%d.n" % (gidx, fidx), len(pts_py) == len(pts_cs) and cut_py == cut_cs)
                for k in range(len(pts_py)):
                    check_pt("face_poly.%d.%d.p%d" % (gidx, fidx, k), pts_py[k], pts_cs[k])
                    check_close("face_poly.%d.%d.b%d" % (gidx, fidx, k), bl_py[k], bl_cs[k])

        # 8. _is_drawing_frame_loop
        frame_ents = [
            _rect_ent("BIG", -5000, -5000, 15000, 15000),      # 400 m^2 -> True
            _rect_ent("MED", 20000, 0, 32500, 7500),           # 93.75 m^2 with 2 enclosed -> True
            _rect_ent("PA", 21000, 1000, 23000, 2000),
            _rect_ent("PB", 24000, 1000, 26000, 2000),
            _rect_ent("RING", 0, 0, 5000, 2800),               # 14 m^2 -> False
        ]
        flps = [{"h": e["h"], "V": e["pts"], "B": e["bul"], "area": geo.area_exact(e["pts"], e["bul"])} for e in frame_ents]
        fbbs = [ch.bbox_exact(L["V"], L["B"]) for L in flps]
        fbbs_s = "~".join(_fbox(b) for b in fbbs)
        for i in range(len(flps)):
            py_f = fp._is_drawing_frame_loop(flps[i], fbbs[i], fbbs)
            cs_f = send("\t".join(["IS_FRAME", _floop(flps[i]), str(i), fbbs_s])) == "1"
            check("is_frame.%s" % flps[i]["h"], py_f == cs_f, "py=%r cs=%r" % (py_f, cs_f))

        # 9. group_shapes (all key V2 cases)
        def check_groups(name, handles, ents):
            py_g = fp.group_shapes(handles, ents, verbose=False)
            cs_raw = send("\t".join(["GROUP_SHAPES", ",".join(handles), _fents(ents)]))
            cs_g = []
            if cs_raw:
                for item in cs_raw.split("~"):
                    outer, holes_s = item.split("|")
                    cs_g.append({"outer": outer, "holes": [h for h in holes_s.split(",") if h]})
            check("group.%s" % name, py_g == cs_g, "py=%r cs=%r" % (py_g, cs_g))

        # 9a. concentric circles + degenerate zero-area line
        check_groups("concentric_and_degen", ["CO", "CI", "DZ"], {
            "CO": _circle_ent("CO", 0, 0, 100),
            "CI": _circle_ent("CI", 0, 0, 40),
            "DZ": {"h": "DZ", "layer": "0", "closed": True, "pts": [(0, 0), (50, 0)], "bul": [0.0, 0.0]},
        })
        # 9b. nested depth-2 island inside hole
        check_groups("depth2_island", ["O", "H", "I"], {
            "O": _rect_ent("O", 0, 0, 1000, 1000),
            "H": _rect_ent("H", 100, 100, 900, 900),
            "I": _rect_ent("I", 300, 300, 700, 700),
        })
        # 9c. vertex-only exit rejection
        check_groups("vertex_only_exit", ["B", "A"], {
            "B": {"h": "B", "layer": "0", "closed": True,
                  "pts": [(0, 0), (100, 0), (100, 50), (50, 50), (50, 100), (0, 100)],
                  "bul": [0.0] * 6},
            "A": {"h": "A", "layer": "0", "closed": True,
                  "pts": [(10, 10), (70, 70), (50, 100), (10, 70)],
                  "bul": [0.0] * 4},
        })
        # 9d. borders filtered while keeping large ceiling rings
        check_groups("borders_and_large_rings",
                     ["FRAME1", "FRAME2", "PART_A", "PART_B", "RING_OUT", "RING_IN"], {
                         "FRAME1": _rect_ent("FRAME1", -5000, -5000, 15000, 15000),
                         "FRAME2": _rect_ent("FRAME2", 20000, 0, 32500, 7500),
                         "PART_A": _rect_ent("PART_A", 21000, 1000, 23000, 2000),
                         "PART_B": _rect_ent("PART_B", 24000, 1000, 26000, 2000),
                         "RING_OUT": _rect_ent("RING_OUT", 0, 0, 5000, 2800),
                         "RING_IN": _rect_ent("RING_IN", 100, 100, 4900, 2700),
                     })
        # 9e. large coord origin shift (rect + arc ring)
        ox, oy = 12345.0, -24494419.0
        check_groups("large_coord_rect", ["OUT", "HOL"], {
            "OUT": _rect_ent("OUT", ox, oy, ox + 1000, oy + 800),
            "HOL": _rect_ent("HOL", ox + 200, oy + 200, ox + 800, oy + 600),
        })
        check_groups("large_coord_arc", ["OUT", "HOL"], {
            "OUT": _circle_ent("OUT", ox, oy, 500.0),
            "HOL": _circle_ent("HOL", ox, oy, 200.0),
        })

        # 10. plan_ring / _plan_ring_local
        # 10a. concentric circle ring cut by 2 diameters (4 sectors), over=0 and over=3
        circ_ents = {"O": _circle_ent("O", 0, 0, 200.0, layer="WALL"), "H": _circle_ent("H", 0, 0, 100.0, layer="WALL")}
        circ_ties = [
            _make_tie((-220.0, 0.0), (220.0, 0.0), handle="D1"),
            _make_tie((0.0, -220.0), (0.0, 220.0), handle="D2"),
        ]
        check_ring_plan("circ_4_over0", "O", ["H"], circ_ents, circ_ties, over_mm=0.0, use_grid=False)
        check_ring_plan("circ_4_over3", "O", ["H"], circ_ents, circ_ties, over_mm=3.0, use_grid=True)

        # 10b. large-radius curved arc strip with curved arc tie
        strip_ents = {
            "SO": {"h": "SO", "layer": "ARC", "closed": True,
                   "pts": [(0.0, 0.0), (1000.0, 0.0), (1000.0, 300.0), (0.0, 300.0)],
                   "bul": [0.15, 0.0, -0.15, 0.0]},
            "SH": {"h": "SH", "layer": "ARC", "closed": True,
                   "pts": [(250.0, 100.0), (750.0, 100.0), (750.0, 200.0), (250.0, 200.0)],
                   "bul": [0.08, 0.0, -0.08, 0.0]},
        }
        strip_ties = [
            _make_tie((500.0, -150.0), (500.0, 450.0), handle="S1"),
            _make_tie((400.0, -150.0), (600.0, 450.0), bulge=0.12, handle="SA1"),
            _make_tie((600.0, -150.0), (400.0, 450.0), bulge=-0.12, handle="SA2"),
        ]
        check_ring_plan("arc_strip_over0", "SO", ["SH"], strip_ents, strip_ties, over_mm=0.0)
        check_ring_plan("arc_strip_over2", "SO", ["SH"], strip_ents, strip_ties, over_mm=2.0)

        # 10c. equal-area cut piece NOT mistaken for hole (test_item6)
        eq_ents = {
            "OUT": _rect_ent("OUT", 0, 0, 30, 30),
            "HOL": _rect_ent("HOL", 10, 10, 20, 20),
        }
        eq_ties = [
            _make_tie((10, -5), (10, 35), path=[(10, -5), (10, 35)], handle="T1"),
            _make_tie((20, -5), (20, 35), path=[(20, -5), (20, 35)], handle="T2"),
            _make_tie((-5, 10), (35, 10), path=[(-5, 10), (35, 10)], handle="T3"),
            _make_tie((-5, 20), (35, 20), path=[(-5, 20), (35, 20)], handle="T4"),
        ]
        check_ring_plan("eq_area_8pcs", "OUT", ["HOL"], eq_ents, eq_ties, over_mm=0.0, use_local=True)

        # 10d. square with hole + crossing/polyline ties (test_autocut_loop_of_and_ring_plan)
        sq_ents = {
            "O": _rect_ent("O", 0, 0, 100, 100),
            "H": _rect_ent("H", 30, 30, 70, 70),
        }
        sq_ties = [
            _make_tie((50, -5), (50, 105), path=[(50, -5), (50, 50), (50, 105)], handle="T1"),
            _make_tie((-5, 50), (105, 50), path=[(-5, 50), (50, 50), (105, 50)], handle="T2"),
            _make_tie((15, -5), (15, 105), handle="T3"),
        ]
        check_ring_plan("sq_ring_6pcs", "O", ["H"], sq_ents, sq_ties, over_mm=3.0)

        # 10e. partial uncut bolt hole preserved while cut hole ring-planned
        part_ents = {
            "O": _rect_ent("O", 0, 0, 200, 100),
            "H_CUT": _rect_ent("H_CUT", 40, 20, 100, 80),
            "H_BOLT": _rect_ent("H_BOLT", 150, 40, 170, 60),
        }
        part_ties = [
            _make_tie((70, -10), (70, 110), handle="C1"),
            _make_tie((-10, 50), (120, 50), handle="C2"),
        ]
        check_ring_plan("partial_uncut_hole", "O", ["H_CUT", "H_BOLT"], part_ents, part_ties, over_mm=0.0)

        # 10f. all holes uncut -> error + fault_hook
        check_ring_plan(
            "all_uncut_err", "O", ["H_BOLT"],
            {"O": _rect_ent("O", 0, 0, 200, 100), "H_BOLT": _rect_ent("H_BOLT", 150, 40, 170, 60)},
            [_make_tie((70, -10), (70, 110), handle="C1")],
            expect_err=True)

        # 10g. large coordinate origin shift in plan_ring
        far_ents = {
            "O": _circle_ent("O", ox, oy, 300.0, layer="FAR"),
            "H": _circle_ent("H", ox, oy, 120.0, layer="FAR"),
        }
        far_ties = [
            _make_tie((ox - 320.0, oy), (ox + 320.0, oy), handle="FD1"),
            _make_tie((ox, oy - 320.0), (ox, oy + 320.0), handle="FD2"),
            _make_tie((ox - 320.0, oy - 320.0), (ox + 320.0, oy + 320.0), handle="FD3"),
            # far-away tie to confirm margin filtering
            _make_tie((ox + 5000.0, oy), (ox + 5200.0, oy), handle="FAR_SKIP"),
        ]
        check_ring_plan("far_circ_ring_over0", "O", ["H"], far_ents, far_ties, over_mm=0.0, use_grid=True)
        check_ring_plan("far_circ_ring_over3", "O", ["H"], far_ents, far_ties, over_mm=3.0, use_grid=False)

        # 10h. 6-tie dense radial ring (12 sectors)
        dense_ties = [
            _make_tie((250.0 * math.cos(i * math.pi / 6.0), 250.0 * math.sin(i * math.pi / 6.0)),
                      (-250.0 * math.cos(i * math.pi / 6.0), -250.0 * math.sin(i * math.pi / 6.0)),
                      handle="R%d" % i)
            for i in range(6)
        ]
        check_ring_plan("dense_12_sectors", "O", ["H"], circ_ents, dense_ties, over_mm=1.5, use_grid=True)

        # 10i. ring_chords zero matching ties -> returns None
        check_ring_plan("no_chords_none", "O", ["H"], circ_ents,
                        [_make_tie((1000, 1000), (1200, 1200), handle="MISS")])

        # 11. plan() wrapper (normal + large coord shift + errors)
        for label, h, ents, ties, use_grid in [
            ("normal", "N1", {"N1": _rect_ent("N1", 0, 0, 100, 50)},
             [_make_tie((50, -5), (50, 55))], True),
            ("far", "F1", {"F1": _rect_ent("F1", ox, oy, ox + 1200, oy + 600)},
             [_make_tie((ox + 600, oy - 5), (ox + 600, oy + 605)),
              _make_tie((ox + 9000, oy), (ox + 9500, oy))], True),
            ("missing", "NOPE", {}, [], False),
            ("open", "OP", {"OP": _rect_ent("OP", 0, 0, 100, 50, closed=False)}, [], False),
        ]:
            cap_py = {}

            def py_local(hh, le, lt, verbose=True, tie_grid=None):
                cap_py["h"] = hh
                cap_py["grid"] = tie_grid is not None
                cap_py["nt"] = len(lt)
                cap_py["p0"] = le[hh]["pts"][0]
                return {"pieces": [("p0", list(le[hh]["pts"]), list(le[hh]["bul"]))]}

            grid = op._build_tie_grid(ties) if use_grid and ties else None
            py_err = None
            py_res = None
            try:
                py_res = fp.plan(h, ents, ties, verbose=False, tie_grid=grid, plan_local_fn=py_local)
            except Exception as exc:
                py_err = str(exc)

            resp = send("\t".join(["PLAN_WRAP", h, _fents(ents), _fties(ties), "1" if (grid is not None) else "0"]))
            parts = resp.split("\t")
            if py_err is not None:
                check("plan.%s.err" % label, parts[0] == "ERR", "py=%r cs=%r" % (py_err, resp))
            else:
                check("plan.%s.ok" % label, parts[0] == "OK", resp)
                check("plan.%s.h" % label, parts[1] == cap_py["h"])
                check("plan.%s.grid" % label, (parts[2] == "1") == cap_py["grid"])
                check("plan.%s.nt" % label, int(parts[3]) == cap_py["nt"], "%s vs %d" % (parts[3], cap_py["nt"]))
                check_pt("plan.%s.local_p0" % label, cap_py["p0"], _pp_pt(parts[4]))
                py_pts = py_res["pieces"][0][1]
                cs_pts = _pp_pts(parts[5])
                check("plan.%s.npts" % label, len(py_pts) == len(cs_pts))
                for k in range(len(py_pts)):
                    check_pt("plan.%s.p%d" % (label, k), py_pts[k], cs_pts[k])
    finally:
        if proc.stdin is not None and not proc.stdin.closed:
            proc.stdin.close()
        proc.wait()
        if os.path.exists(RUNNER_EXE):
            os.remove(RUNNER_EXE)

    print("SUMMARY: passed=%d failed=%d" % (passed[0], failed[0]))
    if failed[0] != 0:
        sys.exit(1)


if __name__ == "__main__":
    run_suite()
