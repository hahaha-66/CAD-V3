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

sys.path.insert(0, os.path.join(V2_ROOT, "src"))
import acut_geometry as geo
from core.cut import curves_and_hits as ch
from core.cut import offset_and_paths as op

TOL = 1e-6


def _r(v):
    return repr(float(v))


def _fp(p):
    return "%s,%s" % (_r(p[0]), _r(p[1]))


def _fpts(pts):
    return ";".join(_fp(p) for p in pts)


def _fdbls(vals):
    return ";".join(_r(v) for v in vals)


def _fbools(vals):
    return ";".join("1" if v else "0" for v in vals)


def _ftie(t):
    bb = t.get("bb")
    bbs = "%s,%s,%s,%s" % (_r(bb[0]), _r(bb[1]), _r(bb[2]), _r(bb[3])) if bb is not None else ""
    path = t.get("path")
    ps = _fpts(path) if path else ""
    return "%s|%s|%s|%s|%s|%s" % (
        _fp(t["p0"]), _fp(t["p1"]), bbs, _r(t.get("bulge") or 0.0), t.get("h", ""), ps)


def _fcurve(c):
    if c["kind"] == "line":
        return "L,%s,%s,%s,%s" % (_r(c["p0"][0]), _r(c["p0"][1]), _r(c["p1"][0]), _r(c["p1"][1]))
    ref = c.get("ref")
    if ref is not None:
        return "C,%s,%s,%s,1,%s,%s" % (_r(c["c"][0]), _r(c["c"][1]), _r(c["r"]), _r(ref[0]), _r(ref[1]))
    return "C,%s,%s,%s,0,0,0" % (_r(c["c"][0]), _r(c["c"][1]), _r(c["r"]))


def _parse_d(s):
    return float(s)


def _parse_pt(s):
    a, b = s.split(",")
    return (float(a), float(b))


def _parse_pts(s):
    if not s:
        return []
    return [_parse_pt(x) for x in s.split(";") if x]


def _parse_dbls(s):
    if not s:
        return []
    return [float(x) for x in s.split(";") if x]


def _parse_bb(s):
    a, b, c, d = s.split(",")
    return (float(a), float(b), float(c), float(d))


def _parse_hits(s):
    if not s:
        return []
    out = []
    for item in s.split(";"):
        t, u, x, y = item.split(",")
        out.append((float(t), float(u), (float(x), float(y))))
    return out


def _close(a, b, tol=TOL):
    return abs(a - b) <= tol


def _cmp_vals(exp, got, tol=TOL):
    if isinstance(exp, bool):
        return exp == got
    if isinstance(exp, int) and isinstance(got, int):
        return exp == got
    if isinstance(exp, str) or isinstance(got, str):
        return exp == got
    if exp is None or got is None:
        return exp is None and got is None
    if isinstance(exp, (int, float)) and isinstance(got, (int, float)):
        return _close(float(exp), float(got), tol)
    if isinstance(exp, (list, tuple)) and isinstance(got, (list, tuple)):
        if len(exp) != len(got):
            return False
        for e, g in zip(exp, got):
            if not _cmp_vals(e, g, tol):
                return False
        return True
    return exp == got


def build_cases():
    cases = []

    def add(name, cmd, py_fn, parse_fn, tol=TOL):
        cases.append((name, cmd, py_fn(), parse_fn, tol))

    # --- acut_geometry.py ---
    for i, (p, q) in enumerate([
        ((0.0, 0.0), (3.0, 4.0)),
        ((-1234.56, 789.12), (4321.09, -56.78)),
        ((5.0, 5.0), (5.0, 5.0)),
        ((1e8, 2e8), (1e8 + 3.0, 2e8 + 4.0)),
    ]):
        add("dist_%d" % i, "dist\t%s\t%s\t%s\t%s" % (_r(p[0]), _r(p[1]), _r(q[0]), _r(q[1])),
            lambda p=p, q=q: geo.dist(p, q), _parse_d)

    for i, (p0, p1, b) in enumerate([
        ((0.0, 0.0), (100.0, 0.0), 1.0),
        ((0.0, 0.0), (100.0, 0.0), -0.5),
        ((10.0, 20.0), (80.0, 60.0), 0.25),
        ((0.0, 0.0), (4000.0, 0.0), 1e-5),
        ((0.0, 0.0), (10.0, 0.0), 0.0),
        ((0.0, 0.0), (1e-13, 0.0), 0.5),
        ((0.0, 0.0), (10.0, 0.0), 2.5),
    ]):
        def _ap(p0=p0, p1=p1, b=b):
            r = geo.arc_params(p0, p1, b)
            if r is None:
                return None
            return (r[0][0], r[0][1], r[1], r[2], r[3])
        def _parse_ap(s):
            return None if s == "NONE" else tuple(float(x) for x in s.split(","))
        add("arc_params_%d" % i, "arc_params\t%s\t%s\t%s\t%s\t%s" % (
            _r(p0[0]), _r(p0[1]), _r(p1[0]), _r(p1[1]), _r(b)), _ap, _parse_ap)

    for i, (ang, a0, sw, tol) in enumerate([
        (0.1, 0.0, 1.0, 1e-9),
        (-1e-10, 0.0, 1.0, 1e-9),
        (1e-10, 0.0, -1.0, 1e-9),
        (0.5 * math.pi, 0.0, math.pi, 1e-9),
        (-0.5 * math.pi, math.pi, -math.pi, 1e-9),
        (math.pi * 1.9, 0.1, 0.5, 1e-9),
    ]):
        add("arc_sweep_delta_%d" % i, "arc_sweep_delta\t%s\t%s\t%s\t%s" % (
            _r(ang), _r(a0), _r(sw), _r(tol)),
            lambda ang=ang, a0=a0, sw=sw, tol=tol: geo.arc_sweep_delta(ang, a0, sw, tol), _parse_d)

    rect = [(0.0, 0.0), (100.0, 0.0), (100.0, 50.0), (0.0, 50.0)]
    circle2 = [(0.0, 0.0), (100.0, 0.0)]
    dshape = [(0.0, 0.0), (100.0, 0.0)]
    tiny_arc = [(0.0, 0.0), (1000.0, 0.0), (1000.0, 10.0), (0.0, 10.0)]
    far_rect = [(1e6, 2e6), (1e6 + 80.0, 2e6), (1e6 + 80.0, 2e6 + 30.0), (1e6, 2e6 + 30.0)]
    for name, pts, bul in [
        ("rect", rect, [0.0, 0.0, 0.0, 0.0]),
        ("rect_cw", list(reversed(rect)), [0.0, 0.0, 0.0, 0.0]),
        ("circle2", circle2, [1.0, 1.0]),
        ("dshape", dshape, [1.0, 0.0]),
        ("tiny_arc", tiny_arc, [1e-4, 0.0, -1e-4, 0.0]),
        ("far_rect", far_rect, [0.0, 0.0, 0.0, 0.0]),
        ("zero_line", [(0.0, 0.0), (100.0, 0.0)], [0.0, 0.0]),
    ]:
        add("signed_area_" + name, "signed_area\t%s\t%s" % (_fpts(pts), _fdbls(bul)),
            lambda pts=pts, bul=bul: geo.signed_area(pts, bul), _parse_d)
        add("area_exact_" + name, "area_exact\t%s\t%s" % (_fpts(pts), _fdbls(bul)),
            lambda pts=pts, bul=bul: geo.area_exact(pts, bul), _parse_d)
        add("closed_has_area_" + name, "closed_has_area\t%s\t%s\t%s" % (_fpts(pts), _fdbls(bul), _r(1e-6)),
            lambda pts=pts, bul=bul: geo.closed_has_area(pts, bul, 1e-6), lambda s: s == "1")

    for i, (p0, p1, b, t) in enumerate([
        ((0.0, 0.0), (1000.0, 0.0), 1e-11, 0.5),
        ((0.0, 0.0), (1000.0, 0.0), 1e-6, 0.3),
        ((0.0, 0.0), (100.0, 0.0), 1.0, 0.5),
        ((0.0, 0.0), (100.0, 0.0), -2.0, 0.25),
        ((0.0, 0.0), (100.0, 0.0), 0.0, 0.7),
        ((0.0, 0.0), (100.0, 0.0), 0.5, 0.0),
        ((0.0, 0.0), (100.0, 0.0), 0.5, 1.0),
    ]):
        add("arc_point_at_%d" % i, "arc_point_at\t%s\t%s\t%s\t%s\t%s\t%s" % (
            _r(p0[0]), _r(p0[1]), _r(p1[0]), _r(p1[1]), _r(b), _r(t)),
            lambda p0=p0, p1=p1, b=b, t=t: geo.arc_point_at(p0, p1, b, t), _parse_pt, tol=1e-9)

    for i, (b, t0, t1) in enumerate([
        (1.0, 0.0, 0.5), (0.5, 0.2, 0.8), (-1.5, 0.1, 0.9), (0.0, 0.0, 0.5), (0.5, 0.3, 0.3)
    ]):
        add("arc_sub_bulge_%d" % i, "arc_sub_bulge\t%s\t%s\t%s" % (_r(b), _r(t0), _r(t1)),
            lambda b=b, t0=t0, t1=t1: geo.arc_sub_bulge(b, t0, t1), _parse_d)

    for i, (p0, p1, b) in enumerate([
        ((0.0, 0.0), (10.0, 5.0), 0.0),
        ((10.0, 0.0), (-10.0, 0.0), 1.0),
        ((10.0, 0.0), (0.0, 10.0), -2.0),
        ((0.0, 0.0), (100.0, 0.0), 0.4),
    ]):
        add("seg_bbox_exact_%d" % i, "seg_bbox_exact\t%s\t%s\t%s\t%s\t%s" % (
            _r(p0[0]), _r(p0[1]), _r(p1[0]), _r(p1[1]), _r(b)),
            lambda p0=p0, p1=p1, b=b: geo.seg_bbox_exact(p0, p1, b), _parse_bb)

    for i, (a0, a1, b0, b1, tol) in enumerate([
        ((0.0, 0.0), (10.0, 10.0), (0.0, 10.0), (10.0, 0.0), 1e-7),
        ((0.0, 0.0), (10.0, 0.0), (0.0, 1.0), (10.0, 1.0), 1e-7),
        ((0.0, 0.0), (10.0, 0.0), (5.0, 0.0), (15.0, 0.0), 1e-7),
        ((0.0, 0.0), (10.0, 0.0), (10.0, 0.0), (10.0, 10.0), 1e-7),
        ((0.0, 0.0), (0.0, 0.0), (0.0, 0.0), (1.0, 1.0), 1e-7),
    ]):
        add("seg_seg_hits_%d" % i, "seg_seg_hits\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s" % (
            _r(a0[0]), _r(a0[1]), _r(a1[0]), _r(a1[1]), _r(b0[0]), _r(b0[1]), _r(b1[0]), _r(b1[1]), _r(tol)),
            lambda a0=a0, a1=a1, b0=b0, b1=b1, tol=tol: geo.seg_seg_hits(a0, a1, b0, b1, tol), _parse_hits)

    for i, (p0, p1, a0, a1, b, tol) in enumerate([
        ((4005.0, -10.0), (4005.0, 10.0), (0.0, 0.0), (4000.0, 0.0), 1e-5, 1e-6),
        ((0.0, -5.0), (0.0, 20.0), (-10.0, 0.0), (10.0, 0.0), 1.0, 1e-7),
        ((-20.0, 5.0), (20.0, 5.0), (-10.0, 0.0), (10.0, 0.0), -1.0, 1e-7),
        ((-20.0, 10.0), (20.0, 10.0), (-10.0, 0.0), (10.0, 0.0), -1.0, 1e-7),
        ((0.0, 0.0), (10.0, 10.0), (0.0, 10.0), (10.0, 0.0), 0.0, 1e-7),
        ((-20.0, 50.0), (20.0, 50.0), (-10.0, 0.0), (10.0, 0.0), 1.0, 1e-7),
    ]):
        add("line_arc_hits_%d" % i, "line_arc_hits\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s" % (
            _r(p0[0]), _r(p0[1]), _r(p1[0]), _r(p1[1]), _r(a0[0]), _r(a0[1]), _r(a1[0]), _r(a1[1]), _r(b), _r(tol)),
            lambda p0=p0, p1=p1, a0=a0, a1=a1, b=b, tol=tol: geo.line_arc_hits(p0, p1, a0, a1, b, tol), _parse_hits)

    for i, (a0, a1, ba, b0, b1, bb, tol) in enumerate([
        ((-10.0, 0.0), (10.0, 0.0), 1.0, (0.0, -10.0), (20.0, -10.0), 1.0, 1e-7),
        ((-10.0, 0.0), (10.0, 0.0), 1.0, (0.0, 0.0), (-10.0, 0.0), -0.5, 1e-7),
        ((0.0, 0.0), (20.0, 0.0), 1.0, (10.0, -10.0), (10.0, 10.0), 0.0, 1e-7),
        ((10.0, -10.0), (10.0, 10.0), 0.0, (0.0, 0.0), (20.0, 0.0), 1.0, 1e-7),
        ((0.0, 0.0), (10.0, 0.0), 0.0, (5.0, -5.0), (5.0, 5.0), 0.0, 1e-7),
        ((0.0, 0.0), (20.0, 0.0), 1.0, (50.0, 0.0), (70.0, 0.0), 1.0, 1e-7),
    ]):
        add("arc_arc_hits_%d" % i, "arc_arc_hits\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s" % (
            _r(a0[0]), _r(a0[1]), _r(a1[0]), _r(a1[1]), _r(ba),
            _r(b0[0]), _r(b0[1]), _r(b1[0]), _r(b1[1]), _r(bb), _r(tol)),
            lambda a0=a0, a1=a1, ba=ba, b0=b0, b1=b1, bb=bb, tol=tol: geo.arc_arc_hits(a0, a1, ba, b0, b1, bb, tol),
            _parse_hits)

    add("points_bbox_0", "points_bbox\t%s" % _fpts([(3.0, -2.0), (-5.0, 7.0), (12.0, 1.0)]),
        lambda: geo.points_bbox([(3.0, -2.0), (-5.0, 7.0), (12.0, 1.0)]), _parse_bb)

    for name, tag, val, py_val in [
        ("null", "null\t", None, None),
        ("dbl", "dbl\t3.14159", 3.14159, 3.14159),
        ("int", "int\t42", 42, 42),
        ("str_ok", "str\t12.5", "12.5", "12.5"),
        ("str_bad", "str\tabc", "abc", "abc"),
        ("nan", "nan\t", float("nan"), float("nan")),
        ("inf", "inf\t", float("inf"), float("inf")),
        ("ninf", "ninf\t", float("-inf"), float("-inf")),
    ]:
        add("finite_or_none_" + name, "finite_or_none\t" + tag,
            lambda pv=py_val: geo.finite_or_none(pv),
            lambda s: None if s == "NONE" else float(s))

    for i, (px, py, p0, p1, eps) in enumerate([
        (5.0, 3.0, (0.0, 0.0), (10.0, 0.0), 1e-12),
        (-3.0, 4.0, (0.0, 0.0), (10.0, 0.0), 1e-12),
        (13.0, 4.0, (0.0, 0.0), (10.0, 0.0), 1e-12),
        (3.0, 4.0, (0.0, 0.0), (0.0, 0.0), 1e-12),
    ]):
        add("point_to_seg_dist_%d" % i, "point_to_seg_dist\t%s\t%s\t%s\t%s\t%s\t%s\t%s" % (
            _r(px), _r(py), _r(p0[0]), _r(p0[1]), _r(p1[0]), _r(p1[1]), _r(eps)),
            lambda px=px, py=py, p0=p0, p1=p1, eps=eps: geo.point_to_seg_dist(px, py, p0, p1, eps), _parse_d)

    for name, pts, bul, closed in [
        ("rect_closed", rect, [0.0] * 4, True),
        ("rect_open", rect, [0.0] * 4, False),
        ("circle2", circle2, [1.0, 1.0], True),
        ("mixed_arc", [(0.0, 0.0), (20.0, 0.0), (20.0, 10.0)], [0.5, 0.0, -0.3], True),
    ]:
        add("polyline_perimeter_" + name, "polyline_perimeter\t%s\t%s\t%s" % (
            _fpts(pts), _fdbls(bul), "1" if closed else "0"),
            lambda pts=pts, bul=bul, closed=closed: geo.polyline_perimeter(pts, bul, closed), _parse_d)

    for name, pts, bul, closed, min_seg in [
        ("dups", [(0.0, 0.0), (0.01, 0.0), (10.0, 0.0), (10.0, 10.0), (0.0, 10.0), (0.0, 0.01)],
         [0.0, 0.5, 0.0, 0.0, 0.0, 0.0], True, 0.05),
        ("keep_circle2", [(0.0, 0.0), (10.0, 0.0)], [1.0, 1.0], True, 0.05),
        ("open_strip", [(0.0, 0.0), (0.02, 0.0), (5.0, 0.0)], [0.0, 0.0, 0.0], False, 0.05),
    ]:
        def _parse_cp(s):
            a, b = s.split("|")
            return (_parse_pts(a), _parse_dbls(b))
        add("clean_poly_" + name, "clean_polyline_vertices\t%s\t%s\t%s\t%s" % (
            _fpts(pts), _fdbls(bul), "1" if closed else "0", _r(min_seg)),
            lambda pts=pts, bul=bul, closed=closed, min_seg=min_seg: geo.clean_polyline_vertices(
                pts, bul, closed, min_seg), _parse_cp)

    # --- curves_and_hits.py ---
    for i, (b, f) in enumerate([(0.5, 0.0), (0.5, 1.0), (0.5, 0.5), (-1.2, 0.25), (0.0, 0.4)]):
        add("bulge_frac_%d" % i, "bulge_frac\t%s\t%s" % (_r(b), _r(f)),
            lambda b=b, f=f: ch.bulge_frac(b, f), _parse_d)

    for i, (p, p0, p1, b) in enumerate([
        ((5.0, 3.0), (0.0, 0.0), (10.0, 0.0), 0.0),
        ((0.0, 10.0), (-10.0, 0.0), (10.0, 0.0), -1.0),
        ((-12.0, 2.0), (-10.0, 0.0), (10.0, 0.0), -1.0),
        ((12.0, 2.0), (-10.0, 0.0), (10.0, 0.0), -1.0),
        ((5.0, -5.0), (0.0, 0.0), (10.0, 0.0), 0.5),
        ((1.0, 1.0), (0.0, 0.0), (0.0, 0.0), 0.0),
    ]):
        add("nearest_t_%d" % i, "nearest_t\t%s\t%s\t%s\t%s\t%s\t%s\t%s" % (
            _r(p[0]), _r(p[1]), _r(p0[0]), _r(p0[1]), _r(p1[0]), _r(p1[1]), _r(b)),
            lambda p=p, p0=p0, p1=p1, b=b: ch.nearest_t(p, p0, p1, b),
            lambda s: tuple(float(x) for x in s.split(",")))

    for i, (p0, p1, b) in enumerate([
        ((0.0, 0.0), (10.0, 0.0), 0.0),
        ((-10.0, 0.0), (10.0, 0.0), 1.0),
        ((-10.0, 0.0), (10.0, 0.0), -1.0),
        ((0.0, 0.0), (0.0, 0.0), 0.0),
        ((1.0, 2.0), (15.0, 9.0), 0.35),
    ]):
        add("tang_start_%d" % i, "tang_start\t%s\t%s\t%s\t%s\t%s" % (
            _r(p0[0]), _r(p0[1]), _r(p1[0]), _r(p1[1]), _r(b)),
            lambda p0=p0, p1=p1, b=b: ch.tang_start(p0, p1, b), _parse_pt)
        add("tang_end_%d" % i, "tang_end\t%s\t%s\t%s\t%s\t%s" % (
            _r(p0[0]), _r(p0[1]), _r(p1[0]), _r(p1[1]), _r(b)),
            lambda p0=p0, p1=p1, b=b: ch.tang_end(p0, p1, b), _parse_pt)

    for i, (p, q, a, b2) in enumerate([
        ((0.0, 5.0), (10.0, 5.0), (5.0, 0.0), (5.0, 10.0)),
        ((0.0, 0.0), (10.0, 0.0), (0.0, 1.0), (10.0, 1.0)),
        ((0.0, 0.0), (1.0, 0.0), (5.0, 0.0), (5.0, 10.0)),
    ]):
        add("seg_line_hits_%d" % i, "seg_line_hits\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s" % (
            _r(p[0]), _r(p[1]), _r(q[0]), _r(q[1]), _r(a[0]), _r(a[1]), _r(b2[0]), _r(b2[1])),
            lambda p=p, q=q, a=a, b2=b2: ch.seg_line_hits(p, q, a, b2), _parse_dbls)

    for i, (p, q, a, b2, bul) in enumerate([
        ((0.0, -5.0), (0.0, 20.0), (-10.0, 0.0), (10.0, 0.0), 1.0),
        ((0.0, 5.0), (10.0, 5.0), (5.0, 0.0), (5.0, 10.0), 0.0),
    ]):
        add("seg_arc_hits_%d" % i, "seg_arc_hits\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s" % (
            _r(p[0]), _r(p[1]), _r(q[0]), _r(q[1]), _r(a[0]), _r(a[1]), _r(b2[0]), _r(b2[1]), _r(bul)),
            lambda p=p, q=q, a=a, b2=b2, bul=bul: ch.seg_arc_hits(p, q, a, b2, bul), _parse_dbls)

    r_in, r_out = 5000.0, 5020.0
    b_q = math.tan(math.pi / 8.0)
    curved_strip = [(r_out, 0.0), (0.0, r_out), (-r_out, 0.0), (-r_in, 0.0), (r_in, 0.0)]
    curved_buls = [b_q, b_q, 0.0, -1.0, 0.0]

    add("tie_hits_rect", "tie_hits\t-10\t25\t110\t25\t%s\t%s" % (_fpts(rect), _fdbls([0.0] * 4)),
        lambda: ch.tie_hits((-10.0, 25.0), (110.0, 25.0), rect, [0.0] * 4), _parse_pts)
    add("tie_hits_curved", "tie_hits\t0\t4990\t0\t5030\t%s\t%s" % (_fpts(curved_strip), _fdbls(curved_buls)),
        lambda: ch.tie_hits((0.0, 4990.0), (0.0, 5030.0), curved_strip, curved_buls), _parse_pts)

    chain = [(-10.0, 20.0), (50.0, 20.0), (50.0, 60.0)]
    def _parse_ch(s):
        if not s:
            return []
        res = []
        for item in s.split(";"):
            sv, x, y = item.split(",")
            res.append((float(sv), (float(x), float(y))))
        return res
    add("chain_hits_rect", "chain_hits\t%s\t%s\t%s" % (_fpts(chain), _fpts(rect), _fdbls([0.0] * 4)),
        lambda: ch.chain_hits(chain, rect, [0.0] * 4), _parse_ch)
    chain_c = [(0.0, 4990.0), (0.0, 5030.0), (100.0, 5030.0)]
    add("chain_hits_curved", "chain_hits\t%s\t%s\t%s" % (_fpts(chain_c), _fpts(curved_strip), _fdbls(curved_buls)),
        lambda: ch.chain_hits(chain_c, curved_strip, curved_buls), _parse_ch)

    add("bbox_exact_rect", "bbox_exact\t%s\t%s" % (_fpts(rect), _fdbls([0.0] * 4)),
        lambda: ch.bbox_exact(rect, [0.0] * 4), _parse_bb)
    add("bbox_exact_curved", "bbox_exact\t%s\t%s" % (_fpts(curved_strip), _fdbls(curved_buls)),
        lambda: ch.bbox_exact(curved_strip, curved_buls), _parse_bb)

    for i, pt in enumerate([(50.0, 25.0), (120.0, 25.0), (0.0, 0.0)]):
        add("dist_to_outline_rect_%d" % i, "dist_to_outline\t%s\t%s\t%s\t%s" % (
            _r(pt[0]), _r(pt[1]), _fpts(rect), _fdbls([0.0] * 4)),
            lambda pt=pt: ch.dist_to_outline(pt, rect, [0.0] * 4), _parse_d)
    add("dist_to_outline_curved", "dist_to_outline\t0\t5010\t%s\t%s" % (_fpts(curved_strip), _fdbls(curved_buls)),
        lambda: ch.dist_to_outline((0.0, 5010.0), curved_strip, curved_buls), _parse_d)

    for i, (p0, p1, b) in enumerate([
        ((0.0, 0.0), (100.0, 0.0), 1.0),
        ((0.0, 0.0), (100.0, 0.0), -0.5),
        ((0.0, 0.0), (1000.0, 0.0), 1e-8),
        ((0.0, 0.0), (100.0, 0.0), 2.5),
        ((5.0, 5.0), (5.0, 5.0), 1.0),
    ]):
        add("arc_mid_%d" % i, "arc_mid\t%s\t%s\t%s\t%s\t%s" % (
            _r(p0[0]), _r(p0[1]), _r(p1[0]), _r(p1[1]), _r(b)),
            lambda p0=p0, p1=p1, b=b: ch.arc_mid(p0, p1, b), _parse_pt)

    for name, pt, V, B in [
        ("rect_in", (50.0, 25.0), rect, [0.0] * 4),
        ("rect_out", (150.0, 25.0), rect, [0.0] * 4),
        ("circle_in", (50.0, 0.0), circle2, [1.0, 1.0]),
        ("circle_in_y", (50.0, 40.0), circle2, [1.0, 1.0]),
        ("circle_out", (50.0, 60.0), circle2, [1.0, 1.0]),
        ("curved_in", (0.0, 5010.0), curved_strip, curved_buls),
        ("curved_out_hole", (0.0, 4900.0), curved_strip, curved_buls),
        ("curved_out_top", (0.0, 5030.0), curved_strip, curved_buls),
    ]:
        add("inside_poly_" + name, "inside_poly\t%s\t%s\t%s\t%s\t16" % (
            _r(pt[0]), _r(pt[1]), _fpts(V), _fdbls(B)),
            lambda pt=pt, V=V, B=B: ch.inside_poly(pt, V, B, 16), lambda s: s == "1")

    # --- offset_and_paths.py ---
    add("line_line_hit", "line_line\t0\t0\t10\t10\t0\t10\t10\t0",
        lambda: op._line_line((0.0, 0.0), (10.0, 10.0), (0.0, 10.0), (10.0, 0.0)),
        lambda s: None if s == "NONE" else _parse_pt(s))
    add("line_line_par", "line_line\t0\t0\t10\t0\t0\t5\t10\t5",
        lambda: op._line_line((0.0, 0.0), (10.0, 0.0), (0.0, 5.0), (10.0, 5.0)),
        lambda s: None if s == "NONE" else _parse_pt(s))

    add("line_circle_2", "line_circle\t-20\t0\t20\t0\t0\t0\t10\t0\t0\t0",
        lambda: op._line_circle((-20.0, 0.0), (20.0, 0.0), (0.0, 0.0), 10.0), _parse_pts)
    add("line_circle_ref", "line_circle\t-20\t6\t20\t6\t0\t0\t10\t1\t0\t10",
        lambda: op._line_circle((-20.0, 6.0), (20.0, 6.0), (0.0, 0.0), 10.0, (0.0, 10.0)), _parse_pts)
    add("line_circle_miss", "line_circle\t-20\t20\t20\t20\t0\t0\t10\t0\t0\t0",
        lambda: op._line_circle((-20.0, 20.0), (20.0, 20.0), (0.0, 0.0), 10.0), _parse_pts)

    for i, (a1, a2) in enumerate([(0.1, -0.1), (math.pi - 0.1, -math.pi + 0.1), (-math.pi + 0.1, math.pi - 0.1)]):
        add("ang_diff_%d" % i, "ang_diff\t%s\t%s" % (_r(a1), _r(a2)),
            lambda a1=a1, a2=a2: op._ang_diff(a1, a2), _parse_d)

    add("cc_near_hit", "circle_circle_near\t0\t0\t10\t12\t0\t10\t6\t9",
        lambda: op._circle_circle_near((0.0, 0.0), 10.0, (12.0, 0.0), 10.0, (6.0, 9.0)),
        lambda s: None if s == "NONE" else _parse_pt(s))
    add("cc_near_miss", "circle_circle_near\t0\t0\t5\t20\t0\t5\t10\t0",
        lambda: op._circle_circle_near((0.0, 0.0), 5.0, (20.0, 0.0), 5.0, (10.0, 0.0)),
        lambda s: None if s == "NONE" else _parse_pt(s))

    cl1 = {"kind": "line", "p0": (0.0, 0.0), "p1": (10.0, 0.0)}
    cl2 = {"kind": "line", "p0": (5.0, -5.0), "p1": (5.0, 5.0)}
    cc1 = {"kind": "circle", "c": (0.0, 0.0), "r": 10.0, "ref": (10.0, 0.0)}
    cc2 = {"kind": "circle", "c": (12.0, 0.0), "r": 10.0, "ref": (2.0, 0.0)}
    for name, ca, cb, near in [
        ("ll", cl1, cl2, (5.0, 0.0)),
        ("lc", cl1, cc1, (10.0, 0.0)),
        ("cl", cc1, cl2, (5.0, 8.6)),
        ("cc", cc1, cc2, (6.0, -8.0)),
    ]:
        add("ioc_" + name, "intersect_offset_curves\t%s\t%s\t%s\t%s" % (
            _fcurve(ca), _fcurve(cb), _r(near[0]), _r(near[1])),
            lambda ca=ca, cb=cb, near=near: op._intersect_offset_curves(ca, cb, near),
            lambda s: None if s == "NONE" else _parse_pt(s))

    # grow_piece
    def _parse_gr(s):
        bad, ps, bs = s.split("|")
        return (int(bad), _parse_pts(ps), _parse_dbls(bs))

    for name, pts, bul, cut, d in [
        ("rect_pos", rect, [0.0] * 4, [False, True, False, False], 5.0),
        ("rect_neg", rect, [0.0] * 4, [True, True, False, False], -3.0),
        ("rect_all", rect, [0.0] * 4, [True, True, True, True], 2.0),
        ("rect_zero", rect, [0.0] * 4, [True, False, False, False], 0.0),
        ("arc_cut", [(0.0, 0.0), (100.0, 0.0), (100.0, 50.0), (0.0, 50.0)],
         [0.3, 0.0, 0.0, 0.0], [True, False, True, False], 4.0),
        ("curved_strip_grow", curved_strip, curved_buls,
         [True, False, True, False, False], 3.0),
        ("semi2", [(0.0, 0.0), (100.0, 0.0)], [1.0, 0.0], [True, False], 5.0),
        ("keyhole", [(0, 0), (100, 0), (100, 100), (50, 100), (50, 80), (70, 80), (70, 20), (50, 20), (50, 100), (0, 100)],
         [0.0] * 10, [True] * 10, 5.0),
        ("huge_shrink_rollback", rect, [0.0] * 4, [True, True, True, True], -40.0),
    ]:
        def _gp(pts=pts, bul=bul, cut=cut, d=d):
            np, nb, bad = op.grow_piece(pts, bul, cut, d)
            return (bad, np, nb)
        add("grow_piece_" + name, "grow_piece\t%s\t%s\t%s\t%s" % (
            _fpts(pts), _fdbls(bul), _fbools(cut), _r(d)), _gp, _parse_gr)

    p_chain = [(0.0, 0.0), (30.0, 0.0), (30.0, 40.0), (100.0, 40.0)]
    add("resample_path_9", "resample_path\t%s\t9" % _fpts(p_chain),
        lambda: op._resample_path(p_chain, 9), _parse_pts)
    add("resample_path_1", "resample_path\t%s\t1" % _fpts(p_chain),
        lambda: op._resample_path(p_chain, 1), _parse_pts)

    add("same_path_fwd", "same_path\t%s\t%s\t0.01" % (_fpts([(0, 0), (10, 0)]), _fpts([(0, 0), (5, 0), (10, 0)])),
        lambda: op._same_path([(0, 0), (10, 0)], [(0, 0), (5, 0), (10, 0)], 0.01), lambda s: s == "1")
    add("same_path_rev", "same_path\t%s\t%s\t0.01" % (_fpts([(0, 0), (10, 0)]), _fpts([(10, 0), (0, 0)])),
        lambda: op._same_path([(0, 0), (10, 0)], [(10, 0), (0, 0)], 0.01), lambda s: s == "1")
    add("same_path_no", "same_path\t%s\t%s\t0.01" % (_fpts([(0, 0), (10, 0)]), _fpts([(0, 1), (10, 1)])),
        lambda: op._same_path([(0, 0), (10, 0)], [(0, 1), (10, 1)], 0.01), lambda s: s == "1")

    ties_dup = [
        {"h": "T1", "p0": (0.0, 50.0), "p1": (100.0, 50.0), "path": None, "bulge": 0.0},
        {"h": "T2", "p0": (100.0, 50.0), "p1": (0.0, 50.0), "path": None, "bulge": 0.0},
        {"h": "T3", "p0": (0.0, 50.0), "p1": (100.0, 50.0), "path": None, "bulge": 0.3},
        {"h": "T4", "p0": (0.0, 50.0), "p1": (50.0, 0.0), "path": None, "bulge": 0.0},
    ]
    def _parse_dd(s):
        dr, ids = s.split("|")
        return (int(dr), [x for x in ids.split(",") if x])
    add("dedupe_ties", "dedupe_ties\t%s\t0.01" % "^".join(_ftie(t) for t in ties_dup),
        lambda: (lambda k, d: (d, [x["h"] for x in k]))(*op._dedupe_ties(ties_dup, 0.01)), _parse_dd)

    def _parse_se(s):
        if not s:
            return []
        return [tuple(int(v) for v in x.split(",")) for x in s.split(";")]
    add("shared_ends", "shared_ends\t%s\t0.01" % "^".join(_ftie(t) for t in [
        {"h": "A", "p0": (0.0, 0.0), "p1": (10.0, 0.0)},
        {"h": "B", "p0": (10.0, 0.0), "p1": (20.0, 10.0)},
        {"h": "C", "p0": (50.0, 50.0), "p1": (60.0, 60.0)},
    ]), lambda: [(a[0], b[0]) for a, b in op._shared_ends([
        {"h": "A", "p0": (0.0, 0.0), "p1": (10.0, 0.0)},
        {"h": "B", "p0": (10.0, 0.0), "p1": (20.0, 10.0)},
        {"h": "C", "p0": (50.0, 50.0), "p1": (60.0, 60.0)},
    ], 0.01)], _parse_se)

    add("arc_poly_d2", "arc_poly\t0\t0\t100\t0\t1\t2",
        lambda: op._arc_poly((0.0, 0.0), (100.0, 0.0), 1.0, 2), _parse_pts)
    add("arc_poly_tol", "arc_poly_tol\t0\t0\t100\t0\t0.5\t0.02\t10",
        lambda: op._arc_poly_tol((0.0, 0.0), (100.0, 0.0), 0.5, 0.02, 10), _parse_pts)

    add("path_from_polyline_open", "path_from_polyline\t%s\t%s\t0" % (
        _fpts([(0.0, 0.0), (50.0, 0.0), (100.0, 0.0)]), _fdbls([0.0, 0.5, 0.0])),
        lambda: op.path_from_polyline([(0.0, 0.0), (50.0, 0.0), (100.0, 0.0)], [0.0, 0.5, 0.0], False), _parse_pts)
    add("path_from_polyline_closed", "path_from_polyline\t%s\t%s\t1" % (
        _fpts(rect), _fdbls([0.0] * 4)),
        lambda: op.path_from_polyline(rect, [0.0] * 4, True), _parse_pts)

    add("outline_crossings_curved", "outline_crossings\t%s\t%s\t4" % (
        _fpts(curved_strip), _fdbls(curved_buls)),
        lambda: op._outline_crossings(curved_strip, curved_buls, 4), int)
    bowtie = [(0.0, 0.0), (10.0, 10.0), (10.0, 0.0), (0.0, 10.0)]
    add("outline_crossings_bowtie", "outline_crossings\t%s\t%s\t4" % (
        _fpts(bowtie), _fdbls([0.0] * 4)),
        lambda: op._outline_crossings(bowtie, [0.0] * 4, 4), int)
    add("outline_crossings_rect", "outline_crossings\t%s\t%s\t4" % (
        _fpts(rect), _fdbls([0.0] * 4)),
        lambda: op._outline_crossings(rect, [0.0] * 4, 4), int)

    def _run_ni():
        ni = op._NodeIndex([(0.0, 0.0), (1.0, 0.0)], tol=1e-4, cell=1e-3)
        ids = [ni.get_or_add(p) for p in [(5e-5, 0.0), (0.99995, 0.0), (2.0, 0.0), (2.0, 5e-5)]]
        return (ni.added, len(ni.nodes), ids)
    def _parse_ni(s):
        a, b, c = s.split("|")
        return (int(a), int(b), [int(x) for x in c.split(",")])
    add("node_index", "node_index\t%s\t%s\t0.0001\t0.001" % (
        _fpts([(0.0, 0.0), (1.0, 0.0)]), _fpts([(5e-5, 0.0), (0.99995, 0.0), (2.0, 0.0), (2.0, 5e-5)])),
        _run_ni, _parse_ni)

    for i, (p1, p2, p3, p4) in enumerate([
        ((0.0, 5.0), (10.0, 5.0), (5.0, 0.0), (5.0, 10.0)),
        ((0.0, 5.0), (10.0, 5.0), (5.0, 5.0), (5.0, 10.0)),
        ((0.0, 0.0), (10.0, 0.0), (10.0, 0.0), (10.0, 10.0)),
        ((0.0, 0.0), (10.0, 0.0), (0.0, 2.0), (10.0, 2.0)),
    ]):
        for fn_name, fn in [
            ("seg_cross_ties", op._seg_cross_ties),
            ("seg_cross", op._seg_cross),
            ("seg_cross_ties_inclusive", op._seg_cross_ties_inclusive),
        ]:
            eps = 1e-4 if fn_name == "seg_cross_ties_inclusive" else 1e-7
            add("%s_%d" % (fn_name, i), "%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s" % (
                fn_name, _r(p1[0]), _r(p1[1]), _r(p2[0]), _r(p2[1]),
                _r(p3[0]), _r(p3[1]), _r(p4[0]), _r(p4[1]), _r(eps)),
                lambda fn=fn, p1=p1, p2=p2, p3=p3, p4=p4, eps=eps: fn(p1, p2, p3, p4, eps),
                lambda s: None if s == "NONE" else _parse_pt(s))

    pl_sp = [(0.0, 0.0), (10.0, 0.0), (20.0, 0.0)]
    marks_py = {0: [(0.5, 10), (0.2, 11)], 1: [(0.5, 12)]}
    marks_s = "0,0.5,10;0,0.2,11;1,0.5,12"
    def _parse_sp(s):
        out = []
        for part in s.split("|"):
            a, b, ps = part.split(":")
            out.append((int(a), int(b), _parse_pts(ps)))
        return out
    add("split_polyline", "split_polyline\t%s\t%s\t0\t1" % (_fpts(pl_sp), marks_s),
        lambda: op._split_polyline(pl_sp, marks_py, 0, 1), _parse_sp)

    edges_euler = [{"a": 0, "b": 1}, {"a": 1, "b": 2}, {"a": 2, "b": 3}, {"a": 3, "b": 0}, {"a": 0, "b": 2}]
    add("euler_faces", "euler_expected_faces\t%s" % ";".join("%d,%d,0" % (e["a"], e["b"]) for e in edges_euler),
        lambda: op._euler_expected_faces(None, edges_euler), int)

    edges_prune = [
        {"a": 0, "b": 1, "cut": False, "tag": "b0"},
        {"a": 1, "b": 2, "cut": False, "tag": "b1"},
        {"a": 2, "b": 3, "cut": False, "tag": "b2"},
        {"a": 3, "b": 0, "cut": False, "tag": "b3"},
        {"a": 0, "b": 4, "cut": True, "tag": "dang1"},
        {"a": 4, "b": 5, "cut": True, "tag": "dang2"},
        {"a": 6, "b": 7, "cut": True, "tag": "iso1"},
        {"a": 7, "b": 8, "cut": True, "tag": "iso2"},
        {"a": 8, "b": 6, "cut": True, "tag": "iso3"},
        {"a": 0, "b": 2, "cut": True, "tag": "real"},
    ]
    add("prune_dangle_edges", "prune_dangle_edges\t%s\t4" % ";".join(
        "%d,%d,%d,%s" % (e["a"], e["b"], 1 if e["cut"] else 0, e["tag"]) for e in edges_prune),
        lambda: [e["tag"] for e in op._prune_dangle_edges(edges_prune, 4)],
        lambda s: [x for x in s.split(",") if x])

    # tie grid: <24 (None) and >=24 (grid)
    small_ties = [{"h": "S%d" % i, "p0": (i * 10.0, 0.0), "p1": (i * 10.0, 100.0),
                   "bb": (i * 10.0, 0.0, i * 10.0, 100.0), "bulge": 0.0} for i in range(5)]
    def _parse_tg(s):
        tag, ids = s.split("|")
        return (tag, [x for x in ids.split(",") if x])
    add("tie_grid_small", "tie_grid_query\t%s\t500\t0,0,50,50\t10" % "^".join(_ftie(t) for t in small_ties),
        lambda: ("NULL", [t["h"] for t in op._query_tie_grid(small_ties, op._build_tie_grid(small_ties, 500.0), (0, 0, 50, 50), 10)]),
        _parse_tg)

    big_ties = [{"h": "B%d" % i, "p0": (i * 300.0, 0.0), "p1": (i * 300.0, 100.0),
                 "bb": (i * 300.0, 0.0, i * 300.0, 100.0), "bulge": 0.0} for i in range(30)]
    big_ties.append({"h": "WIDE", "p0": (-100000.0, -100000.0), "p1": (100000.0, 100000.0),
                     "bb": (-100000.0, -100000.0, 100000.0, 100000.0), "bulge": 0.0})
    add("tie_grid_big", "tie_grid_query\t%s\t500\t200,0,700,100\t20" % "^".join(_ftie(t) for t in big_ties),
        lambda: ("GRID", [t["h"] for t in op._query_tie_grid(big_ties, op._build_tie_grid(big_ties, 500.0), (200, 0, 700, 100), 20)]),
        _parse_tg)

    # sanitize_closed_contour
    dirty = [(0.0, 0.0), (0.0, 0.0), (50.0, 0.0), (50.0005, 0.0), (50.0, 0.0), (100.0, 0.0), (100.0, 50.0), (0.0, 50.0)]
    dirty_b = [0.0] * len(dirty)
    def _parse_san(s):
        cnt, ps, bs = s.split("|")
        return (int(cnt), _parse_pts(ps), _parse_dbls(bs))
    add("sanitize_closed_contour", "sanitize_closed_contour\t%s\t%s\t0.0001\t0.001" % (_fpts(dirty), _fdbls(dirty_b)),
        lambda: (lambda v, b, c: (c, v, b))(*op._sanitize_closed_contour(dirty, dirty_b, 1e-4, 1e-3)), _parse_san)

    add("extend_seg_ends", "extend_seg_ends\t0\t0\t10\t0\t2",
        lambda: list(op._extend_seg_ends((0.0, 0.0), (10.0, 0.0), 2.0)), _parse_pts)
    add("extend_path_ends", "extend_path_ends\t%s\t2" % _fpts(p_chain),
        lambda: op._extend_path_ends(p_chain, 2.0), _parse_pts)
    add("point_to_seg_dist_tight", "point_to_seg_dist_tight\t5\t3\t0\t0\t10\t0",
        lambda: op._point_to_seg_dist((5.0, 3.0), (0.0, 0.0), (10.0, 0.0)), _parse_d)

    st = [{"h": "T1", "p0": (100000.0, 200000.0), "p1": (100050.0, 200010.0),
           "bb": (100000.0, 200000.0, 100050.0, 200010.0), "path": [(100000.0, 200000.0), (100025.0, 200005.0), (100050.0, 200010.0)], "bulge": 0.0}]
    def _parse_shift_ties(s):
        items = []
        for item in s.split("|"):
            p0, p1, bb, ps = item.split(";", 3)
            items.append((_parse_pt(p0), _parse_pt(p1), _parse_bb(bb), _parse_pts(ps)))
        return items
    add("shift_ties_local", "shift_ties_local\t%s\t100000\t200000" % "^".join(_ftie(t) for t in st),
        lambda: [(t["p0"], t["p1"], t["bb"], t["path"]) for t in op._shift_ties_local(st, 100000.0, 200000.0)],
        _parse_shift_ties)

    def _run_spr():
        r = {"pieces": [("p1", [(0.0, 0.0), (10.0, 5.0)], [0.0, 0.2])]}
        op._shift_plan_result(r, 100000.0, 200000.0)
        return r["pieces"][0]
    def _parse_spr(s):
        nm, ps, bs = s.split("|")
        return (nm, _parse_pts(ps), _parse_dbls(bs))
    add("shift_plan_result", "shift_plan_result\tp1\t%s\t%s\t100000\t200000" % (
        _fpts([(0.0, 0.0), (10.0, 5.0)]), _fdbls([0.0, 0.2])), _run_spr, _parse_spr)

    add("path_at", "path_at\t%s\t45" % _fpts(p_chain),
        lambda: op._path_at(p_chain, 45.0), _parse_pt)
    add("path_slice", "path_slice\t%s\t10\t90" % _fpts(p_chain),
        lambda: op._path_slice(p_chain, 10.0, 90.0), _parse_pts)

    # Randomized fuzz across core hit / distance / arc primitives
    rng = random.Random(20261228)
    for k in range(30):
        a0 = (rng.uniform(-50, 50), rng.uniform(-50, 50))
        a1 = (a0[0] + rng.uniform(5, 40), a0[1] + rng.uniform(-20, 20))
        b0 = (rng.uniform(-50, 50), rng.uniform(-50, 50))
        b1 = (b0[0] + rng.uniform(5, 40), b0[1] + rng.uniform(-20, 20))
        ba = rng.choice([0.0, rng.uniform(-1.5, 1.5)])
        bb = rng.choice([0.0, rng.uniform(-1.5, 1.5)])
        add("fuzz_arc_arc_%d" % k, "arc_arc_hits\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t%s\t1e-7" % (
            _r(a0[0]), _r(a0[1]), _r(a1[0]), _r(a1[1]), _r(ba),
            _r(b0[0]), _r(b0[1]), _r(b1[0]), _r(b1[1]), _r(bb)),
            lambda a0=a0, a1=a1, ba=ba, b0=b0, b1=b1, bb=bb: geo.arc_arc_hits(a0, a1, ba, b0, b1, bb, 1e-7),
            _parse_hits)

    return cases


def main():
    exe = os.path.join(HERE, "CutPart1CompareRunner.exe")
    in_tsv = os.path.join(HERE, "cases.tsv")
    out_tsv = os.path.join(HERE, "out.tsv")
    cs_files = [
        os.path.join(CUT_DIR, "CutModels.cs"),
        os.path.join(CUT_DIR, "AcutGeometry.cs"),
        os.path.join(CUT_DIR, "CurvesAndHits.cs"),
        os.path.join(CUT_DIR, "OffsetAndPaths.cs"),
        os.path.join(CUT_DIR, "OffsetAndPaths.Part2.cs"),
        os.path.join(HERE, "CutPart1CompareRunner.cs"),
    ]
    try:
        comp = subprocess.Popen(
            [CSC_EXE, "/nologo", "/platform:x86", "/warn:4", "/warnaserror+", "/codepage:65001", "/out:" + exe] + cs_files,
            stdout=subprocess.PIPE,
            stderr=subprocess.PIPE,
        )
        out, err = comp.communicate()
        out_s = out.decode("gbk", "replace").strip()
        err_s = err.decode("gbk", "replace").strip()
        print("CSC_EXIT=%d" % comp.returncode)
        if out_s:
            print("CSC_OUT=" + out_s)
        if err_s:
            print("CSC_ERR=" + err_s)
        if comp.returncode != 0:
            return 1

        cases = build_cases()
        with open(in_tsv, "wb") as fp:
            for _, cmd, _, _, _ in cases:
                fp.write((cmd + "\n").encode("utf-8"))

        run = subprocess.Popen([exe, in_tsv, out_tsv], stdout=subprocess.PIPE, stderr=subprocess.PIPE)
        ro, re = run.communicate()
        if run.returncode != 0:
            print("RUN_EXIT=%d ERR=%s" % (run.returncode, re.decode("gbk", "replace")))
            return 1

        with open(out_tsv, "rb") as fp:
            got_lines = [ln.decode("utf-8").strip() for ln in fp.read().splitlines()]

        if len(got_lines) != len(cases):
            print("COUNT MISMATCH: expected %d got %d" % (len(cases), len(got_lines)))
            return 1

        passed = 0
        failed = 0
        for (name, _, exp, parse_fn, tol), raw in zip(cases, got_lines):
            got = parse_fn(raw)
            if _cmp_vals(exp, got, tol):
                passed += 1
            else:
                failed += 1
                print("FAIL %s:\n  cmd=%s\n  raw=%r\n  exp=%r\n  got=%r" % (name, cases[passed + failed - 1][1], raw, exp, got))

        print("SUMMARY: total=%d passed=%d failed=%d tol=%g" % (len(cases), passed, failed, TOL))
        return 0 if failed == 0 else 1
    finally:
        for p in (exe, in_tsv, out_tsv):
            if os.path.exists(p):
                try:
                    os.remove(p)
                except OSError:
                    pass


if __name__ == "__main__":
    sys.exit(main())
