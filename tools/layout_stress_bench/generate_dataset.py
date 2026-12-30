import json
import math
import os
import random

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
JSON_PATH = os.path.join(SCRIPT_DIR, "stress_shapes_v1.json")


def rot_pts(pts, deg):
    if abs(deg) < 1e-9:
        return [(round(x, 3), round(y, 3)) for x, y in pts]
    rad = math.radians(deg)
    c, s = math.cos(rad), math.sin(rad)
    cx = sum(x for x, _ in pts) / len(pts)
    cy = sum(y for _, y in pts) / len(pts)
    out = []
    for x, y in pts:
        dx, dy = x - cx, y - cy
        out.append((round(cx + dx * c - dy * s, 3), round(cy + dx * s + dy * c, 3)))
    return out


def normalize_origin(pts):
    minx = min(x for x, _ in pts)
    miny = min(y for _, y in pts)
    return [(round(x - minx, 3), round(y - miny, 3)) for x, y in pts]


def arc_strip_poly(h, thickness, bow, segments=16, rot_deg=0.0):
    """
    bow < 0 -> bows left (convex left); bow > 0 -> bows right.
    Starts along left curve so segment 0 is a short arc edge.
    """
    left_pts = []
    right_pts = []
    for i in range(segments + 1):
        t = i / float(segments)
        y = t * h
        x_bow = bow * math.sin(math.pi * t)
        left_pts.append((x_bow, y))
        right_pts.append((x_bow + thickness, y))
    pts = left_pts + list(reversed(right_pts))
    return normalize_origin(rot_pts(pts, rot_deg))


def s_wave_poly(h, thickness, amp, segments=24, rot_deg=0.0):
    left_pts = []
    right_pts = []
    for i in range(segments + 1):
        t = i / float(segments)
        y = t * h
        x_wave = -amp * math.sin(2.0 * math.pi * t)
        left_pts.append((x_wave, y))
        right_pts.append((x_wave + thickness, y))
    pts = left_pts + list(reversed(right_pts))
    return normalize_origin(rot_pts(pts, rot_deg))


def l_shape_poly(w, h, t, rot_deg=0.0):
    pts = [
        (0, 0),
        (t, 0),
        (t, h - t),
        (w, h - t),
        (w, h),
        (0, h),
    ]
    return normalize_origin(rot_pts(pts, rot_deg))


def u_channel_poly(w, h, t, rot_deg=0.0):
    pts = [
        (0, 0),
        (w, 0),
        (w, t),
        (t, t),
        (t, h - t),
        (w, h - t),
        (w, h),
        (0, h),
    ]
    return normalize_origin(rot_pts(pts, rot_deg))


def z_lightning_poly(arm_w, total_w, total_h, t, rot_deg=0.0):
    pts = [
        (0, 0),
        (arm_w, 0),
        (total_w - arm_w + t, total_h - t),
        (total_w, total_h - t),
        (total_w, total_h),
        (total_w - arm_w, total_h),
        (arm_w - t, t),
        (0, t),
    ]
    return normalize_origin(rot_pts(pts, rot_deg))


def rect_poly(w, h, rot_deg=0.0):
    pts = [(0, 0), (w, 0), (w, h), (0, h)]
    return normalize_origin(rot_pts(pts, rot_deg))


def circle_poly(diam, segments=36):
    r = diam / 2.0
    pts = []
    for i in range(segments):
        a = 2.0 * math.pi * i / segments
        pts.append((round(r + r * math.cos(a), 3), round(r + r * math.sin(a), 3)))
    return pts


def poly_bbox(pts):
    xs = [p[0] for p in pts]
    ys = [p[1] for p in pts]
    return min(xs), min(ys), max(xs), max(ys)


def poly_area(pts):
    a = 0.0
    n = len(pts)
    for i in range(n):
        x1, y1 = pts[i]
        x2, y2 = pts[(i + 1) % n]
        a += x1 * y2 - x2 * y1
    return abs(a) * 0.5


def _cross(o, a, b):
    return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])


def _on_seg(p, a, b, eps=1e-6):
    return (min(a[0], b[0]) - eps <= p[0] <= max(a[0], b[0]) + eps and
            min(a[1], b[1]) - eps <= p[1] <= max(a[1], b[1]) + eps)


def _segs_intersect(a, b, c, d, eps=1e-6):
    d1 = _cross(c, d, a)
    d2 = _cross(c, d, b)
    d3 = _cross(a, b, c)
    d4 = _cross(a, b, d)
    if ((d1 > eps and d2 < -eps) or (d1 < -eps and d2 > eps)) and \
       ((d3 > eps and d4 < -eps) or (d3 < -eps and d4 > eps)):
        return True
    if abs(d1) <= eps and _on_seg(a, c, d, eps):
        return True
    if abs(d2) <= eps and _on_seg(b, c, d, eps):
        return True
    if abs(d3) <= eps and _on_seg(c, a, b, eps):
        return True
    if abs(d4) <= eps and _on_seg(d, a, b, eps):
        return True
    return False


def is_simple_polygon(pts):
    n = len(pts)
    if n < 3:
        return False
    for i in range(n):
        a = pts[i]
        b = pts[(i + 1) % n]
        if math.hypot(b[0] - a[0], b[1] - a[1]) < 1e-4:
            return False
    for i in range(n):
        a1 = pts[i]
        a2 = pts[(i + 1) % n]
        for j in range(i + 2, n):
            if i == 0 and j == n - 1:
                continue
            b1 = pts[j]
            b2 = pts[(j + 1) % n]
            if _segs_intersect(a1, a2, b1, b2):
                return False
    return True


def build_shapes():
    shapes = []

    def add(label, name, cat, etype, pts, tag, note, diam=None, has_bulge=False, oversize_tall=False):
        if not is_simple_polygon(pts):
            raise ValueError(f"Self-intersecting or degenerate polygon: {label} ({name})")
        x0, y0, x1, y1 = poly_bbox(pts)
        w = round(x1 - x0, 1)
        h = round(y1 - y0, 1)
        area = round(poly_area(pts), 1)
        shapes.append({
            "label": label,
            "name": name,
            "category": cat,
            "etype": etype,
            "has_bulge": has_bulge,
            "oversize_tall": oversize_tall,
            "diameter": diam,
            "tag": tag,
            "note": note,
            "width": w,
            "height": h,
            "area": area,
            "points": [[round(p[0], 3), round(p[1], 3)] for p in pts],
        })

    # === 1. 圆弧 / 曲线件（26 件）===
    # 10 根长弧条（高 880~1140mm，厚 44~78mm，弓高 22~95mm，不同散图朝向）
    add("A01", "大长弧条(原右凸)", "curve", "AcDbPolyline",
        arc_strip_poly(1060, 56, +65, 16, 0),
        "圆弧锁左凸", "原始朝右凸，考自动翻正左凸", has_bulge=True)
    add("A02", "斜放长弧条-68°", "curve", "AcDbPolyline",
        arc_strip_poly(980, 52, -55, 16, 68),
        "圆弧锁左凸", "原图斜放 68°，考立正左凸", has_bulge=True)
    add("A03", "细长微弧条-1110", "curve", "AcDbPolyline",
        arc_strip_poly(1110, 46, -24, 16, 0),
        "微弧防误判", "高1110微弯，考细步长紧凑", has_bulge=True)
    add("A04", "粗长弧条(斜-28°)", "curve", "AcDbPolyline",
        arc_strip_poly(920, 78, +88, 16, -28),
        "圆弧锁左凸", "厚78强弯斜放", has_bulge=True)
    add("A05", "超长微弧条-1140", "curve", "AcDbPolyline",
        arc_strip_poly(1140, 44, +22, 16, 180),
        "微弧防误判", "最长微弧，倒放考左凸", has_bulge=True)
    add("A06", "中长强弧条-880", "curve", "AcDbPolyline",
        arc_strip_poly(880, 62, -95, 16, 90),
        "圆弧锁左凸", "弓高95横倒，考转正套排", has_bulge=True)
    add("A07", "中长弧条-1010", "curve", "AcDbPolyline",
        arc_strip_poly(1010, 58, +48, 16, 35),
        "圆弧锁左凸", "35°斜放右凸弧条", has_bulge=True)
    add("A08", "窄厚长弧条-950", "curve", "AcDbPolyline",
        arc_strip_poly(950, 70, -72, 16, -15),
        "圆弧锁左凸", "厚70中等曲率左凸", has_bulge=True)
    add("A09", "长弧条-1080(横)", "curve", "AcDbPolyline",
        arc_strip_poly(1080, 50, +38, 16, -90),
        "圆弧锁左凸", "-90°横放考立正左凸", has_bulge=True)
    add("A10", "长弧条-900(大倾)", "curve", "AcDbPolyline",
        arc_strip_poly(900, 54, -82, 16, 142),
        "圆弧锁左凸", "142°杂乱散图朝向", has_bulge=True)

    # 4 根大月牙弓（高 760~890mm，弓高 155~210mm）
    add("A11", "大月牙弓-1", "curve", "AcDbPolyline",
        arc_strip_poly(860, 62, -195, 18, 0),
        "大弧凹槽", "弓高195大凹口，考小件填坑", has_bulge=True)
    add("A12", "大月牙弓-2(横倒)", "curve", "AcDbPolyline",
        arc_strip_poly(780, 58, -160, 18, 90),
        "大弧凹槽", "原图横倒，考转正左凸+套排", has_bulge=True)
    add("A13", "大月牙弓-3(右凸)", "curve", "AcDbPolyline",
        arc_strip_poly(890, 66, +210, 18, 0),
        "大弧凹槽", "弓高210右凸大弓，考翻正", has_bulge=True)
    add("A14", "大月牙弓-4(斜)", "curve", "AcDbPolyline",
        arc_strip_poly(760, 54, +155, 18, -48),
        "大弧凹槽", "斜放小月牙弓", has_bulge=True)

    # 2 根超板高弧条（长 1340mm 与 1420mm，厚 60~66mm，弓高 80~90mm）
    add("A15", "超板高长弧条-1340", "curve", "AcDbPolyline",
        arc_strip_poly(1340, 60, -80, 18, 0),
        "超板高倾斜", "长1340超板高，考B1倾斜左凸", has_bulge=True, oversize_tall=True)
    add("A16", "超板高长弧条-1420", "curve", "AcDbPolyline",
        arc_strip_poly(1420, 66, +90, 18, 0),
        "超板高倾斜", "长1420超板高，原右凸考倾斜左凸", has_bulge=True, oversize_tall=True)

    # 2 根 S 形双弯波浪条（高 900~960mm）
    add("A17", "S形双弯波浪条-940", "curve", "AcDbPolyline",
        s_wave_poly(940, 54, 72, 24, 12),
        "S形多弧", "双段反弯曲线，锁左凸", has_bulge=True)
    add("A18", "S形双弯波浪条-900", "curve", "AcDbPolyline",
        s_wave_poly(900, 48, 58, 24, -22),
        "S形多弧", "紧凑反弯波浪条", has_bulge=True)

    # 8 个短弧弯头 / 扇环小弧块（高 240~420mm）
    add("A19", "短圆弧弯头-380", "curve", "AcDbPolyline",
        arc_strip_poly(380, 55, +75, 12, 180),
        "短弧填空", "适合钻进大件空腔", has_bulge=True)
    add("A20", "扇环小弧块-290", "curve", "AcDbPolyline",
        arc_strip_poly(290, 70, -48, 12, -40),
        "短弧填空", "小弧件钻缝测试", has_bulge=True)
    add("A21", "短弧弯头-420", "curve", "AcDbPolyline",
        arc_strip_poly(420, 52, -88, 12, 25),
        "短弧填空", "高420强弯短弧", has_bulge=True)
    add("A22", "短弧弯头-240", "curve", "AcDbPolyline",
        arc_strip_poly(240, 62, +36, 12, 90),
        "短弧填空", "最短小弧填空块", has_bulge=True)
    add("A23", "短弧弯头-340", "curve", "AcDbPolyline",
        arc_strip_poly(340, 48, -60, 12, 130),
        "短弧填空", "斜放短弧件", has_bulge=True)
    add("A24", "扇环小弧块-265", "curve", "AcDbPolyline",
        arc_strip_poly(265, 65, +42, 12, -75),
        "短弧填空", "横斜扇环小弧", has_bulge=True)
    add("A25", "短圆弧条-400", "curve", "AcDbPolyline",
        arc_strip_poly(400, 46, +52, 12, 0),
        "短弧填空", "细短弧右凸翻正", has_bulge=True)
    add("A26", "短弧弯头-310", "curve", "AcDbPolyline",
        arc_strip_poly(310, 58, -55, 12, 60),
        "短弧填空", "中短弧填空测试", has_bulge=True)

    # === 2. 纯直边非矩形大异形（26 件）===
    # 5 个大尺寸直边 L 形件
    add("L01", "大直边L形件-600", "straight", "AcDbPolyline",
        l_shape_poly(600, 600, 55, 0),
        "刚体90°套排", "600x600 ┌形，考转└套弧条")
    add("L02", "不等臂L形件-740", "straight", "AcDbPolyline",
        l_shape_poly(740, 460, 65, 180),
        "刚体旋转", "倒扣不等臂L形，凹口大")
    add("L03", "直边L形件-520", "straight", "AcDbPolyline",
        l_shape_poly(520, 520, 52, 90),
        "刚体旋转", "520x520 旋转90°姿态")
    add("L04", "不等臂L形件-680", "straight", "AcDbPolyline",
        l_shape_poly(680, 420, 68, -90),
        "刚体旋转", "厚68不等臂L形")
    add("L05", "直边L形件-580", "straight", "AcDbPolyline",
        l_shape_poly(580, 500, 58, 180),
        "刚体旋转", "倒扣580x500 L形件")

    # 2 个大开口 U/C 形槽框
    add("U01", "大开口U槽框-960", "straight", "AcDbPolyline",
        u_channel_poly(440, 960, 82, 0),
        "超大挖空腔", "内空358x796，考凹度优先填坑")
    add("U02", "开口U槽框-840", "straight", "AcDbPolyline",
        u_channel_poly(390, 840, 74, 180),
        "超大挖空腔", "朝左开口倒扣槽框")

    # 5 个大/中/细闪电 Z 形件
    add("Z01", "大闪电Z形件-1", "straight", "AcDbPolyline",
        z_lightning_poly(240, 520, 620, 60, 0),
        "OBB斜角拉直", "正交外框大，OBB可大幅省宽")
    add("Z02", "细长Z形折件-2", "straight", "AcDbPolyline",
        z_lightning_poly(170, 420, 480, 48, 0),
        "OBB斜角拉直", "斜向折线件，考OBB主轴角")
    add("Z03", "中号Z形折件-3", "straight", "AcDbPolyline",
        z_lightning_poly(210, 480, 560, 56, 15),
        "OBB斜角拉直", "斜放15° Z形折件")
    add("Z04", "大跨度Z形件-4", "straight", "AcDbPolyline",
        z_lightning_poly(220, 560, 460, 58, -10),
        "OBB斜角拉直", "宽跨度Z形，OBB省宽明显")
    add("Z05", "细闪电Z形件-5", "straight", "AcDbPolyline",
        z_lightning_poly(150, 380, 520, 44, 0),
        "OBB斜角拉直", "细长Z形考旋转嵌套")

    # 4 个大斜边直角梯形 + 2 个尖角直角三角形
    add("T01", "大斜边直角梯形-1", "straight", "AcDbPolyline",
        normalize_origin([(0, 0), (310, 0), (110, 680), (0, 680)]),
        "180°互补斜边", "斜边与T02/其他件互嵌")
    add("T02", "尖角直角三角形-1", "straight", "AcDbPolyline",
        normalize_origin([(0, 0), (280, 0), (0, 640)]),
        "斜边互嵌", "可旋转180°或OBB套排")
    add("T03", "大斜边直角梯形-2", "straight", "AcDbPolyline",
        normalize_origin([(0, 0), (340, 0), (150, 620), (0, 620)]),
        "180°互补斜边", "宽底梯形互补套排")
    add("T04", "直角梯形-3(倒扣)", "straight", "AcDbPolyline",
        normalize_origin(rot_pts([(0, 0), (290, 0), (120, 540), (0, 540)], 180)),
        "180°互补斜边", "倒扣直角梯形")
    add("T05", "斜边直角梯形-4", "straight", "AcDbPolyline",
        normalize_origin(rot_pts([(0, 0), (260, 0), (95, 480), (0, 480)], 90)),
        "180°互补斜边", "横放直角梯形考立正互嵌")
    add("T06", "尖角直角三角形-2", "straight", "AcDbPolyline",
        normalize_origin(rot_pts([(0, 0), (240, 0), (0, 520)], 180)),
        "斜边互嵌", "倒扣三角形互补斜边")

    # 2 个斜平行四边形（32° 与 38° 斜腰）
    # tan(32°) * 420 ≈ 262.4, tan(38°) * 460 ≈ 359.4
    p1_shift = round(420.0 * math.tan(math.radians(32.0)), 1)
    p2_shift = round(460.0 * math.tan(math.radians(38.0)), 1)
    add("P01", "32°斜平行四边形", "straight", "AcDbPolyline",
        normalize_origin([(0, 0), (180, 0), (180 + p1_shift, 420), (p1_shift, 420)]),
        "OBB斜角拉直", "32°斜腰，OBB拉直省宽")
    add("P02", "38°斜平行四边形", "straight", "AcDbPolyline",
        normalize_origin([(0, 0), (165, 0), (165 + p2_shift, 460), (p2_shift, 460)]),
        "OBB斜角拉直", "38°斜腰，OBB拉直省宽")

    # 2 对（4 个）榫卯凹凸配对块
    add("K01", "榫卯凹口大块-1", "straight", "AcDbPolyline",
        normalize_origin([
            (0, 0), (340, 0), (340, 320), (170, 320),
            (170, 540), (340, 540), (340, 860), (0, 860)
        ]),
        "Y轴精搜凹口", "中段挖170x220深凹口")
    add("K02", "榫卯凸舌配对块-1", "straight", "AcDbPolyline",
        normalize_origin([
            (150, 0), (260, 0), (260, 320), (150, 320),
            (150, 235), (0, 235), (0, 85), (150, 85)
        ]),
        "Y轴精搜凸舌", "凸舌150x150，精准插K01凹槽")
    add("K03", "榫卯凹口大块-2", "straight", "AcDbPolyline",
        normalize_origin([
            (0, 0), (300, 0), (300, 240), (155, 240),
            (155, 440), (300, 440), (300, 680), (0, 680)
        ]),
        "Y轴精搜凹口", "中段挖145x200深凹口")
    add("K04", "榫卯凸舌配对块-2", "straight", "AcDbPolyline",
        normalize_origin([
            (125, 0), (225, 0), (225, 260), (125, 260),
            (125, 195), (0, 195), (0, 65), (125, 65)
        ]),
        "Y轴精搜凸舌", "凸舌125x130，精准插K03凹槽")

    # 2 个怪异直边件
    add("X01", "异形十字T字块", "straight", "AcDbPolyline",
        normalize_origin([
            (145, 0), (255, 0), (255, 310), (400, 310),
            (400, 420), (0, 420), (0, 310), (145, 310)
        ]),
        "怪异T形", "双侧凹口，考旋转+填空")
    add("X02", "缺角五边形", "straight", "AcDbPolyline",
        normalize_origin([(0, 0), (310, 0), (310, 155), (175, 270), (0, 270)]),
        "斜缺角异形", "带40°斜缺角多边形")

    # === 3. 基础矩形与单圆（16 件）===
    add("R01", "窄长矩形条-720", "basic", "AcDbPolyline",
        rect_poly(85, 720, 0), "精确矩形", "可0°/90°旋转填空")
    add("R02", "中方板-360x440", "basic", "AcDbPolyline",
        rect_poly(360, 440, 0), "精确矩形", "中尺寸方板")
    add("R03", "扁横矩形条-540", "basic", "AcDbPolyline",
        rect_poly(540, 125, 0), "精确矩形", "横条，可竖放")
    add("R04", "小方板填空-190", "basic", "AcDbPolyline",
        rect_poly(190, 165, 0), "精确矩形", "钻进U01/L01/A11凹槽")
    add("R05", "大方板-460x520", "basic", "AcDbPolyline",
        rect_poly(460, 520, 0), "精确矩形", "大尺寸基础矩形板")
    add("R06", "中长条-640x110", "basic", "AcDbPolyline",
        rect_poly(640, 110, 0), "精确矩形", "长条形填边件")
    add("R07", "中方板-310x380", "basic", "AcDbPolyline",
        rect_poly(310, 380, 0), "精确矩形", "中尺寸基础板")
    add("R08", "窄竖条-90x560", "basic", "AcDbPolyline",
        rect_poly(90, 560, 0), "精确矩形", "细窄条插缝")
    add("R09", "中横条-420x185", "basic", "AcDbPolyline",
        rect_poly(420, 185, 0), "精确矩形", "中扁条可竖放")
    add("R10", "小矩形填空-210", "basic", "AcDbPolyline",
        rect_poly(210, 140, 0), "精确矩形", "钻大凹口小块")
    add("R11", "小方板填空-160", "basic", "AcDbPolyline",
        rect_poly(160, 150, 0), "精确矩形", "钻缝微块")
    add("R12", "小长条填空-260", "basic", "AcDbPolyline",
        rect_poly(260, 95, 0), "精确矩形", "小窄条补空")

    add("C01", "大单圆灯盘-290", "basic", "AcDbCircle",
        circle_poly(290), "单圆不转", "直径290真圆", diam=290.0)
    add("C02", "中单圆灯盘-240", "basic", "AcDbCircle",
        circle_poly(240), "单圆不转", "直径240真圆", diam=240.0)
    add("C03", "小单圆灯盘-195", "basic", "AcDbCircle",
        circle_poly(195), "单圆不转", "直径195真圆", diam=195.0)
    add("C04", "迷你圆灯盘-160", "basic", "AcDbCircle",
        circle_poly(160), "单圆不转", "直径160真圆填空", diam=160.0)

    # Shuffle into realistic messy customer drawing order with fixed seed
    rng = random.Random(20261230)
    rng.shuffle(shapes)
    return shapes


def main():
    shapes = build_shapes()
    board_w = 2440.0
    board_h = 1220.0
    margin = 15.0
    piece_gap = 15.0
    inner_w = board_w - 2.0 * margin
    inner_h = board_h - 2.0 * margin

    # Verify fits inside sheet (normal or rotated or tilted for oversize tall)
    for s in shapes:
        w, h = s["width"], s["height"]
        if not s["oversize_tall"]:
            fits = (w <= inner_w and h <= inner_h) or (h <= inner_w and w <= inner_h)
            if not fits:
                raise ValueError(f"Piece {s['label']} ({w}x{h}) does not fit {inner_w}x{inner_h}")

    total_area = sum(s["area"] for s in shapes)
    cat_counts = {
        "curve": sum(1 for s in shapes if s["category"] == "curve"),
        "straight": sum(1 for s in shapes if s["category"] == "straight"),
        "basic": sum(1 for s in shapes if s["category"] == "basic"),
    }

    payload = {
        "version": "v1",
        "seed": 20261230,
        "board_w": board_w,
        "board_h": board_h,
        "left_margin": margin,
        "right_margin": margin,
        "top_margin": margin,
        "bottom_margin": margin,
        "piece_gap": piece_gap,
        "total_count": len(shapes),
        "category_counts": cat_counts,
        "total_area_mm2": round(total_area, 1),
        "theoretical_boards": round(total_area / (board_w * board_h), 3),
        "shapes": shapes,
    }

    with open(JSON_PATH, "w", encoding="utf-8") as f:
        json.dump(payload, f, ensure_ascii=False, indent=2)

    print(
        f"OK count={len(shapes)} curve={cat_counts['curve']} "
        f"straight={cat_counts['straight']} basic={cat_counts['basic']} "
        f"area={total_area / 1e6:.3f}m2 theo_boards={total_area / (board_w * board_h):.2f} "
        f"json={JSON_PATH}"
    )


if __name__ == "__main__":
    main()
