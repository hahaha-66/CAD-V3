import argparse
import html
import json
import math
import os


MODE_TITLES = {
    "box_select_order": "顺序 (box_select_order)",
    "tail_reorder": "尾板重排 (tail_reorder)",
    "compact": "紧凑优先 (compact)",
}

MODE_DESC = {
    "box_select_order": "基准策略：严格按编号自然顺序逐件排板，尾板不拼合，圆弧统一朝左。",
    "tail_reorder": "平衡策略：前序保序排板，尾板与空腔智能重排零扩宽回填，圆弧统一朝左。",
    "compact": "极限省板：允许直边异形刚体旋转与 OBB 斜角拉直，多尺度精搜+凹度填坑，圆弧锁左凸。",
}

COLOR_MAP = {
    "curve": ("var(--chart-1, #2563eb)", "rgba(59, 130, 246, 0.22)"),
    "straight": ("var(--chart-2, #d97706)", "rgba(245, 158, 11, 0.22)"),
    "basic": ("var(--chart-3, #059669)", "rgba(16, 185, 129, 0.22)"),
}


def poly_centroid_and_bbox(pts):
    xs = [p[0] for p in pts]
    ys = [p[1] for p in pts]
    minx, maxx = min(xs), max(xs)
    miny, maxy = min(ys), max(ys)
    # Signed area centroid for concave shapes fallback to bbox center
    a = 0.0
    cx = 0.0
    cy = 0.0
    n = len(pts)
    for i in range(n):
        x1, y1 = pts[i]
        x2, y2 = pts[(i + 1) % n]
        c = x1 * y2 - x2 * y1
        a += c
        cx += (x1 + x2) * c
        cy += (y1 + y2) * c
    if abs(a) > 1e-3:
        cx /= (3.0 * a)
        cy /= (3.0 * a)
        if minx <= cx <= maxx and miny <= cy <= maxy:
            return cx, cy, minx, miny, maxx, maxy
    return (minx + maxx) * 0.5, (miny + maxy) * 0.5, minx, miny, maxx, maxy


def render_board_svg(board, board_w, board_h):
    bx0, by0, bx1, by1 = board["box"]
    ix0, iy0, ix1, iy1 = board["inner_box"]
    used_w = board["used_width"]
    rem_w = board["remaining_width"]
    fill_pct = board["fill_pct"]

    pad_x = 24.0
    pad_top = 82.0
    pad_bot = 24.0
    vw = board_w + pad_x * 2.0
    vh = board_h + pad_top + pad_bot

    def sx(wx):
        return pad_x + (wx - bx0)

    def sy(wy):
        # Flip Y: world Y goes up, SVG Y goes down
        return pad_top + (by1 - wy)

    parts = []
    # Background canvas & title
    title = (
        f"B{board['index']}  ·  占宽 {used_w:.1f} mm  ·  余料 {rem_w:.1f} mm  "
        f"·  利用率 {fill_pct:.1f}%  ·  {board['item_count']} 件"
    )
    parts.append(
        f'<text x="{pad_x:.1f}" y="52" font-size="44" font-weight="700" '
        f'fill="var(--foreground, #0f172a)">{html.escape(title)}</text>'
    )

    # Outer sheet box
    parts.append(
        f'<rect x="{sx(bx0):.1f}" y="{sy(by1):.1f}" width="{bx1 - bx0:.1f}" height="{by1 - by0:.1f}" '
        f'fill="var(--card, #ffffff)" stroke="var(--foreground, #334155)" stroke-width="6"/>'
    )

    # Used width highlight strip
    if used_w > 0:
        parts.append(
            f'<rect x="{sx(ix0):.1f}" y="{sy(iy1):.1f}" width="{used_w:.1f}" height="{iy1 - iy0:.1f}" '
            f'fill="rgba(59, 130, 246, 0.06)"/>'
        )
        # Used width end marker line
        ux = sx(ix0 + used_w)
        parts.append(
            f'<line x1="{ux:.1f}" y1="{sy(iy1):.1f}" x2="{ux:.1f}" y2="{sy(iy0):.1f}" '
            f'stroke="var(--warning, #d97706)" stroke-width="5" stroke-dasharray="18 12"/>'
        )

    # Leftover zone label
    if rem_w >= 140:
        lx = sx(ix0 + used_w + rem_w * 0.5)
        ly = sy((iy0 + iy1) * 0.5)
        parts.append(
            f'<rect x="{sx(ix0 + used_w):.1f}" y="{sy(iy1):.1f}" width="{rem_w:.1f}" height="{iy1 - iy0:.1f}" '
            f'fill="rgba(148, 163, 184, 0.09)"/>'
        )
        parts.append(
            f'<text x="{lx:.1f}" y="{ly:.1f}" text-anchor="middle" dominant-baseline="middle" '
            f'font-size="42" font-weight="600" fill="var(--muted-foreground, #64748b)">'
            f'余料 {rem_w:.0f} mm</text>'
        )

    # Inner usable margin box
    parts.append(
        f'<rect x="{sx(ix0):.1f}" y="{sy(iy1):.1f}" width="{ix1 - ix0:.1f}" height="{iy1 - iy0:.1f}" '
        f'fill="none" stroke="var(--muted-foreground, #94a3b8)" stroke-width="3" stroke-dasharray="16 12"/>'
    )

    # Draw pieces
    for it in board["items"]:
        pts = it["points"]
        if not pts:
            continue
        cat = it["category"]
        stroke, fill = COLOR_MAP.get(cat, COLOR_MAP["basic"])
        is_bad_curve = (cat == "curve" and not it.get("curve_left_ok", True))
        dash_attr = ' stroke-dasharray="14 8"' if is_bad_curve else ""
        if is_bad_curve:
            stroke = "#dc2626"
            fill = "rgba(220, 38, 38, 0.25)"

        if it.get("etype") == "AcDbCircle":
            cx, cy, minx, miny, maxx, maxy = poly_centroid_and_bbox(pts)
            r = it.get("diameter", 0.0) * 0.5
            if r <= 0:
                r = (maxx - minx) * 0.5
            parts.append(
                f'<circle cx="{sx(cx):.1f}" cy="{sy(cy):.1f}" r="{r:.1f}" '
                f'fill="{fill}" stroke="{stroke}" stroke-width="4.5"/>'
            )
        else:
            coords = " ".join(f"{sx(x):.1f},{sy(y):.1f}" for x, y in pts)
            parts.append(
                f'<polygon points="{coords}" fill="{fill}" stroke="{stroke}" '
                f'stroke-width="4" stroke-linejoin="round"{dash_attr}/>'
            )
            cx, cy, minx, miny, maxx, maxy = poly_centroid_and_bbox(pts)

        # Adaptive label size based on piece bbox span
        span_min = min(maxx - minx, maxy - miny)
        font_sz = max(24, min(42, span_min * 0.32))
        lbl = html.escape(it["label"])
        parts.append(
            f'<text x="{sx(cx):.1f}" y="{sy(cy):.1f}" text-anchor="middle" dominant-baseline="middle" '
            f'font-size="{font_sz:.0f}" font-weight="700" font-family="var(--font-mono, monospace)" '
            f'fill="var(--foreground, #0f172a)" stroke="var(--card, #ffffff)" stroke-width="6" '
            f'paint-order="stroke">{lbl}</text>'
        )

    return (
        f'<svg class="board-svg" viewBox="0 0 {vw:.0f} {vh:.0f}" role="img" '
        f'aria-label="Board {board["index"]}">'
        + "".join(parts)
        + "</svg>"
    )


def build_report(dataset, result):
    board_w = result["board_w"]
    board_h = result["board_h"]
    gap = result["piece_gap"]
    results = result["results"]
    cat_counts = dataset.get("category_counts", {})
    total_area_m2 = dataset.get("total_area_mm2", 0.0) / 1e6
    theo_boards = dataset.get("theoretical_boards", 0.0)

    base = next((r for r in results if r["mode"] == "box_select_order"), results[0])
    base_w = base["total_used_width"]

    rows_html = []
    bars_html = []
    max_total_w = max(r["total_used_width"] for r in results) if results else 1.0

    for r in results:
        mode = r["mode"]
        saved_mm = base_w - r["total_used_width"]
        saved_pct = (saved_mm / base_w * 100.0) if base_w > 0 else 0.0
        is_best = (r["total_used_width"] == min(x["total_used_width"] for x in results))
        gap_ok = r["min_pairwise_gap_mm"] >= gap - 0.5
        curve_ok = r["curve_left_ok_count"] == r["curve_total_count"]
        placed_ok = r["placed_count"] == r["total_count"]

        saved_cls = "good" if saved_mm > 5 else ("warn" if saved_mm < -5 else "muted")
        saved_txt = (
            "— (基准)"
            if mode == "box_select_order"
            else f"{saved_mm:+.1f} mm ({saved_pct:+.1f}%)"
        )
        if mode != "box_select_order" and saved_mm > 0:
            saved_txt = f"省 {saved_mm:.1f} mm ({saved_pct:.1f}%)"

        gap_cls = "good" if gap_ok else "bad"
        curve_cls = "good" if curve_ok else "warn"
        placed_cls = "good" if placed_ok else "bad"
        row_cls = ' class="best-row"' if is_best else ""

        rows_html.append(f"""
        <tr{row_cls}>
          <td class="mode-cell"><strong>{html.escape(MODE_TITLES.get(mode, mode))}</strong></td>
          <td class="num">{r['board_count']}板</td>
          <td class="num"><strong>{r['total_used_width']:.1f}</strong>mm</td>
          <td class="num {saved_cls}">{saved_txt}</td>
          <td class="num">{r['last_board_used_width']:.1f}mm</td>
          <td class="num">{r['full_board_avg_fill_pct']:.1f}% <span class="sub">({r['avg_fill_pct']:.1f}%)</span></td>
          <td class="num {gap_cls}">{r['min_pairwise_gap_mm']:.2f}mm</td>
          <td class="num {curve_cls}">{r['curve_left_ok_count']}/{r['curve_total_count']} · {r['elapsed_ms']}ms</td>
        </tr>""")

        pct_bar = (r["total_used_width"] / max_total_w * 100.0) if max_total_w > 0 else 0.0
        bar_color = "var(--success, #16a34a)" if is_best else "var(--chart-1, #2563eb)"
        bars_html.append(f"""
        <div class="bar-row">
          <div class="bar-label">{html.escape(mode)}</div>
          <div class="bar-track">
            <div class="bar-fill" style="width:{pct_bar:.1f}%;background:{bar_color}"></div>
          </div>
          <div class="bar-val">{r['total_used_width']:.1f} mm ({r['board_count']} 板)</div>
        </div>""")

    sections_html = []
    for r in results:
        mode = r["mode"]
        board_svgs = "".join(
            f'<div class="board-card">{render_board_svg(b, board_w, board_h)}</div>'
            for b in r["boards"]
        )
        issues_html = ""
        if r.get("curve_issues"):
            items_li = "".join(f"<li>{html.escape(s)}</li>" for s in r["curve_issues"])
            issues_html = f'<div class="alert warn-box"><strong>圆弧朝向异常：</strong><ul>{items_li}</ul></div>'
        if r.get("problems"):
            items_li = "".join(f"<li>{html.escape(s)}</li>" for s in r["problems"])
            issues_html += f'<div class="alert warn-box"><strong>引擎校验提示：</strong><ul>{items_li}</ul></div>'

        saved_mm = base_w - r["total_used_width"]
        saved_pct = (saved_mm / base_w * 100.0) if base_w > 0 else 0.0
        badge = (
            "基准模式"
            if mode == "box_select_order"
            else (f"省 {saved_mm:.1f} mm / {saved_pct:.1f}%" if saved_mm >= 0 else f"增 {-saved_mm:.1f} mm")
        )
        sections_html.append(f"""
        <section class="strategy-sec">
          <div class="sec-head">
            <div>
              <h2>{html.escape(MODE_TITLES.get(mode, mode))}</h2>
              <p class="sec-desc">{html.escape(MODE_DESC.get(mode, ''))}</p>
            </div>
            <div class="sec-badges">
              <span class="pill">{r['board_count']} 张板</span>
              <span class="pill">总占宽 {r['total_used_width']:.1f} mm</span>
              <span class="pill accent">{badge}</span>
              <span class="pill">最窄间距 {r['min_pairwise_gap_mm']:.2f} mm</span>
              <span class="pill">{r['elapsed_ms']} ms</span>
            </div>
          </div>
          {issues_html}
          <div class="boards-grid">{board_svgs}</div>
        </section>""")

    return f"""<!doctype html>
<html lang="zh-CN">
<head>
<meta charset="utf-8" />
<meta name="viewport" content="width=device-width, initial-scale=1" />
<title>68件复杂异形三策略排样压测报告</title>
<style>
  * {{ box-sizing: border-box; }}
  body {{
    margin: 0;
    padding: 0;
    color: var(--foreground, #0f172a);
    font-family: var(--font-sans, "Microsoft YaHei", "Segoe UI", system-ui, sans-serif);
    line-height: 1.4;
  }}
  .container {{
    width: 100%;
    max-width: 728px;
    margin: 0 auto;
    display: flex;
    flex-direction: column;
    gap: 10px;
  }}
  .hero {{
    background: var(--card, #ffffff);
    border: 1px solid var(--border, #e2e8f0);
    border-radius: var(--radius, 10px);
    padding: 12px 14px;
    display: flex;
    flex-wrap: wrap;
    justify-content: space-between;
    align-items: center;
    gap: 8px;
  }}
  .hero h1 {{
    margin: 0 0 4px 0;
    font-size: 18px;
  }}
  .hero .meta {{
    font-size: 11px;
    color: var(--muted-foreground, #64748b);
    font-family: var(--font-mono, "Cascadia Code", Consolas, monospace);
  }}
  .legend {{
    display: flex;
    flex-wrap: wrap;
    gap: 10px;
    font-size: 11px;
    color: var(--muted-foreground, #64748b);
  }}
  .legend span {{
    display: inline-flex;
    align-items: center;
    gap: 5px;
  }}
  .dot {{
    width: 10px;
    height: 10px;
    border-radius: 3px;
    display: inline-block;
  }}
  .card {{
    background: var(--card, #ffffff);
    border: 1px solid var(--border, #e2e8f0);
    border-radius: var(--radius, 10px);
    padding: 10px;
  }}
  .table-wrap {{
    overflow-x: auto;
    width: 100%;
  }}
  table {{
    width: 100%;
    border-collapse: collapse;
    font-size: 11px;
  }}
  th, td {{
    padding: 6px 6px;
    border-bottom: 1px solid var(--border, #e2e8f0);
    text-align: left;
    white-space: nowrap;
  }}
  th {{
    font-size: 11px;
    font-weight: 700;
    color: var(--muted-foreground, #64748b);
    background: var(--secondary, #f1f5f9);
  }}
  td.num, th.num {{
    text-align: right;
    font-family: var(--font-mono, "Cascadia Code", Consolas, monospace);
  }}
  tr.best-row {{
    background: rgba(22, 163, 74, 0.06);
  }}
  .sub {{
    font-size: 10px;
    color: var(--muted-foreground, #64748b);
  }}
  .good {{ color: var(--success, #16a34a); font-weight: 700; }}
  .warn {{ color: var(--warning, #d97706); font-weight: 700; }}
  .bad {{ color: var(--danger, #dc2626); font-weight: 700; }}
  .muted {{ color: var(--muted-foreground, #64748b); }}
  .bars {{
    margin-top: 10px;
    display: flex;
    flex-direction: column;
    gap: 6px;
  }}
  .bar-row {{
    display: grid;
    grid-template-columns: 140px 1fr 145px;
    align-items: center;
    gap: 8px;
    font-size: 11px;
    font-family: var(--font-mono, "Cascadia Code", Consolas, monospace);
  }}
  .bar-track {{
    height: 12px;
    background: var(--secondary, #f1f5f9);
    border-radius: 999px;
    overflow: hidden;
  }}
  .bar-fill {{
    height: 100%;
    border-radius: 999px;
  }}
  .strategy-sec {{
    background: var(--card, #ffffff);
    border: 1px solid var(--border, #e2e8f0);
    border-radius: var(--radius, 10px);
    padding: 10px;
    display: flex;
    flex-direction: column;
    gap: 8px;
  }}
  .sec-head {{
    display: flex;
    flex-wrap: wrap;
    justify-content: space-between;
    align-items: flex-start;
    gap: 6px;
    border-bottom: 1px solid var(--border, #e2e8f0);
    padding-bottom: 8px;
  }}
  .sec-head h2 {{
    margin: 0 0 2px 0;
    font-size: 15px;
  }}
  .sec-desc {{
    margin: 0;
    font-size: 11px;
    color: var(--muted-foreground, #64748b);
  }}
  .sec-badges {{
    display: flex;
    flex-wrap: wrap;
    gap: 5px;
  }}
  .pill {{
    font-size: 11px;
    font-family: var(--font-mono, "Cascadia Code", Consolas, monospace);
    padding: 2px 7px;
    border-radius: 999px;
    background: var(--secondary, #f1f5f9);
    color: var(--foreground, #0f172a);
    border: 1px solid var(--border, #e2e8f0);
  }}
  .pill.accent {{
    background: rgba(22, 163, 74, 0.12);
    border-color: rgba(22, 163, 74, 0.35);
    color: var(--success, #16a34a);
    font-weight: 700;
  }}
  .alert {{
    padding: 6px 10px;
    border-radius: 6px;
    font-size: 11px;
  }}
  .warn-box {{
    background: rgba(217, 119, 6, 0.10);
    border: 1px solid rgba(217, 119, 6, 0.35);
    color: var(--foreground, #0f172a);
  }}
  .warn-box ul {{
    margin: 4px 0 0 18px;
    padding: 0;
  }}
  .boards-grid {{
    display: grid;
    grid-template-columns: 1fr;
    gap: 8px;
  }}
  .board-card {{
    background: var(--secondary, #f1f5f9);
    border: 1px solid var(--border, #e2e8f0);
    border-radius: 8px;
    padding: 10px;
  }}
  .board-svg {{
    width: 100%;
    height: auto;
    display: block;
    border-radius: 4px;
  }}
</style>
</head>
<body>
<div class="container">
  <header class="hero">
    <div>
      <h1>68件复杂异形三策略排样压测报告</h1>
      <div class="meta">
        板材 {board_w:.0f} × {board_h:.0f} mm · 边距 {result['left_margin']:.0f} mm · 件距 {gap:.0f} mm ·
        圆弧 {cat_counts.get('curve', 0)} / 直边大异形 {cat_counts.get('straight', 0)} / 基础件 {cat_counts.get('basic', 0)} ·
        净面积 {total_area_m2:.3f} m² (理论 {theo_boards:.2f} 板)
      </div>
    </div>
    <div class="legend">
      <span><i class="dot" style="background:var(--chart-1, #2563eb)"></i>圆弧/曲线件</span>
      <span><i class="dot" style="background:var(--chart-2, #d97706)"></i>直边大异形</span>
      <span><i class="dot" style="background:var(--chart-3, #059669)"></i>基础矩形/单圆</span>
      <span><i class="dot" style="background:var(--danger, #dc2626)"></i>圆弧异常</span>
    </div>
  </header>

  <div class="card">
    <div class="table-wrap" style="overflow-x:auto">
    <table>
      <thead>
        <tr>
          <th>策略</th>
          <th class="num">板数</th>
          <th class="num">总占宽</th>
          <th class="num">省宽</th>
          <th class="num">末板宽</th>
          <th class="num">整板利用率</th>
          <th class="num">最窄距</th>
          <th class="num">左凸/耗时</th>
        </tr>
      </thead>
      <tbody>{''.join(rows_html)}</tbody>
    </table>
    </div>
    <div class="bars">{''.join(bars_html)}</div>
  </div>

  {''.join(sections_html)}
</div>
</body>
</html>"""


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--dataset", required=True)
    parser.add_argument("--result", required=True)
    parser.add_argument("--out", required=True)
    args = parser.parse_args()

    with open(args.dataset, "r", encoding="utf-8") as f:
        dataset = json.load(f)
    with open(args.result, "r", encoding="utf-8") as f:
        result = json.load(f)

    html_doc = build_report(dataset, result)
    out_dir = os.path.dirname(os.path.abspath(args.out))
    if out_dir and not os.path.exists(out_dir):
        os.makedirs(out_dir)
    with open(args.out, "w", encoding="utf-8") as f:
        f.write(html_doc)
    print(f"REPORT_OK html={args.out}")


if __name__ == "__main__":
    main()
