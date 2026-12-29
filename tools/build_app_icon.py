#!/usr/bin/env python3
"""Build WinXP + Win11 compatible resources/app.ico from resources/app_icon.svg.

Rendering pipeline:
  1. Render resources/app_icon.svg at 1024x1024 RGBA using headless Microsoft Edge
     with transparent background (--default-background-color=00000000).
  2. Assert output is 1024x1024 RGBA and all four corners have alpha == 0.
  3. Downsample with Pillow LANCZOS to 16, 24, 32, 48, 64, 128, 256.
  4. Pack ICO strictly following WinXP + Win11 compatibility rules:
     - 16, 24, 32, 48, 64: uncompressed 32-bit BGRA DIB + 1-bit AND mask.
     - 128, 256: PNG-in-ICO (ICONDIRENTRY width/height = 0 for 256).
  5. Parse the produced .ico back to verify frame metadata, formats, and transparency.
  6. Optionally write a visual verification sheet when --preview <path> is supplied.
"""

import argparse
import io
import os
import pathlib
import shutil
import struct
import subprocess
import sys
import tempfile
from PIL import Image, ImageDraw, ImageFont

SIZES = [16, 24, 32, 48, 64, 128, 256]
DIB_SIZES = {16, 24, 32, 48, 64}
PNG_SIZES = {128, 256}
MASTER_SIZE = 1024

EDGE_CANDIDATES = [
    r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe",
    r"C:\Program Files\Microsoft\Edge\Application\msedge.exe",
]


def find_edge() -> str:
    for path in EDGE_CANDIDATES:
        if os.path.isfile(path):
            return path
    found = shutil.which("msedge") or shutil.which("msedge.exe")
    if found:
        return found
    raise FileNotFoundError(
        "Microsoft Edge (msedge.exe) not found. Checked: " + "; ".join(EDGE_CANDIDATES)
    )


def render_svg_via_edge(svg_path: pathlib.Path, size: int = MASTER_SIZE) -> Image.Image:
    edge_exe = find_edge()
    svg_text = svg_path.read_text(encoding="utf-8")
    html = (
        "<!doctype html>\n"
        "<html><head><meta charset=\"utf-8\">"
        "<style>"
        "html,body{margin:0;padding:0;background:transparent;overflow:hidden;"
        f"width:{size}px;height:{size}px;}}"
        f"svg{{display:block;width:{size}px;height:{size}px;}}"
        "</style></head><body>"
        f"{svg_text}"
        "</body></html>"
    )

    tmp_dir = pathlib.Path(tempfile.mkdtemp(prefix="cad_icon_build_"))
    try:
        html_path = tmp_dir / "icon.html"
        png_path = tmp_dir / "master.png"
        profile_dir = tmp_dir / "edge_profile"
        profile_dir.mkdir(parents=True, exist_ok=True)
        html_path.write_text(html, encoding="utf-8")

        cmd = [
            edge_exe,
            "--headless=new",
            "--disable-gpu",
            "--no-first-run",
            "--no-default-browser-check",
            "--disable-extensions",
            "--hide-scrollbars",
            "--default-background-color=00000000",
            f"--user-data-dir={profile_dir}",
            f"--window-size={size},{size}",
            "--force-device-scale-factor=1",
            f"--screenshot={png_path}",
            html_path.as_uri(),
        ]
        result = subprocess.run(
            cmd,
            stdout=subprocess.PIPE,
            stderr=subprocess.PIPE,
            text=True,
            timeout=60,
        )
        if not png_path.is_file() or png_path.stat().st_size == 0:
            raise RuntimeError(
                f"Edge screenshot failed (exit={result.returncode}): {result.stderr.strip()}"
            )

        with Image.open(png_path) as raw:
            img = raw.convert("RGBA")

        if img.size != (size, size):
            raise RuntimeError(
                f"Expected {size}x{size} screenshot from Edge, got {img.size[0]}x{img.size[1]}"
            )

        corners = [
            ("TL", (0, 0)),
            ("TR", (size - 1, 0)),
            ("BL", (0, size - 1)),
            ("BR", (size - 1, size - 1)),
        ]
        for label, (x, y) in corners:
            r, g, b, a = img.getpixel((x, y))
            if a != 0:
                raise RuntimeError(
                    f"Transparency check failed at master corner {label} ({x},{y}): RGBA=({r},{g},{b},{a})"
                )

        print(f"MASTER_RENDER_OK size={size}x{size} mode={img.mode} corners_alpha=0,0,0,0 edge={edge_exe}")
        return img
    finally:
        shutil.rmtree(tmp_dir, ignore_errors=True)


def encode_dib_32bpp(img: Image.Image) -> bytes:
    """Encode an RGBA image as uncompressed 32-bit BGRA DIB + 1-bit AND mask."""
    if img.mode != "RGBA":
        img = img.convert("RGBA")
    w, h = img.size
    pixels = img.load()

    # XOR mask: bottom-up 32-bit BGRA
    xor_buf = bytearray(w * h * 4)
    pos = 0
    for y in range(h - 1, -1, -1):
        for x in range(w):
            r, g, b, a = pixels[x, y]
            xor_buf[pos] = b
            xor_buf[pos + 1] = g
            xor_buf[pos + 2] = r
            xor_buf[pos + 3] = a
            pos += 4

    # AND mask: bottom-up 1bpp, MSB first, each row padded to 4-byte boundary
    and_row_bytes = ((w + 31) // 32) * 4
    and_buf = bytearray(and_row_bytes * h)
    for y in range(h - 1, -1, -1):
        row_offset = (h - 1 - y) * and_row_bytes
        for x in range(w):
            _, _, _, a = pixels[x, y]
            if a < 128:
                byte_idx = row_offset + (x >> 3)
                bit_mask = 0x80 >> (x & 7)
                and_buf[byte_idx] |= bit_mask

    bi_size_image = len(xor_buf) + len(and_buf)
    header = struct.pack(
        "<IIIHHIIIIII",
        40,             # biSize
        w,              # biWidth
        h * 2,          # biHeight (XOR + AND)
        1,              # biPlanes
        32,             # biBitCount
        0,              # biCompression = BI_RGB
        bi_size_image,  # biSizeImage
        0,              # biXPelsPerMeter
        0,              # biYPelsPerMeter
        0,              # biClrUsed
        0,              # biClrImportant
    )
    return header + bytes(xor_buf) + bytes(and_buf)


def encode_png(img: Image.Image) -> bytes:
    buf = io.BytesIO()
    img.convert("RGBA").save(buf, format="PNG", optimize=True)
    return buf.getvalue()


def build_ico_bytes(master: Image.Image) -> bytes:
    entries = []
    for s in SIZES:
        frame = master.resize((s, s), Image.Resampling.LANCZOS)
        if s in DIB_SIZES:
            payload = encode_dib_32bpp(frame)
        elif s in PNG_SIZES:
            payload = encode_png(frame)
        else:
            raise ValueError(f"Unsupported icon size: {s}")
        entries.append((s, payload))

    header = struct.pack("<HHH", 0, 1, len(entries))
    offset = 6 + 16 * len(entries)
    dir_entries = []
    blobs = []
    for s, payload in entries:
        bw = 0 if s >= 256 else s
        bh = 0 if s >= 256 else s
        dir_entries.append(
            struct.pack("<BBBBHHII", bw, bh, 0, 0, 1, 32, len(payload), offset)
        )
        blobs.append(payload)
        offset += len(payload)

    return header + b"".join(dir_entries) + b"".join(blobs)


def decode_dib_32bpp(blob: bytes, expected_w: int, expected_h: int) -> tuple[Image.Image, list[int]]:
    bi_size, w, h2, planes, bpp, compression = struct.unpack_from("<IIIHHI", blob, 0)
    if bi_size != 40 or w != expected_w or h2 != expected_h * 2 or planes != 1 or bpp != 32 or compression != 0:
        raise RuntimeError(
            f"Unexpected DIB header: biSize={bi_size} w={w} h2={h2} planes={planes} bpp={bpp} comp={compression}"
        )
    xor_offset = 40
    xor_size = w * expected_h * 4
    and_offset = xor_offset + xor_size
    and_row_bytes = ((w + 31) // 32) * 4

    img = Image.new("RGBA", (w, expected_h))
    px = img.load()
    for y in range(expected_h):
        src_row = expected_h - 1 - y
        row_start = xor_offset + src_row * w * 4
        for x in range(w):
            off = row_start + x * 4
            b, g, r, a = blob[off], blob[off + 1], blob[off + 2], blob[off + 3]
            px[x, y] = (r, g, b, a)

    # Extract AND mask corner bits (TL, TR, BL, BR)
    and_corners = []
    for (x, y) in [(0, 0), (w - 1, 0), (0, expected_h - 1), (w - 1, expected_h - 1)]:
        src_row = expected_h - 1 - y
        byte_idx = and_offset + src_row * and_row_bytes + (x >> 3)
        bit_mask = 0x80 >> (x & 7)
        and_corners.append(1 if (blob[byte_idx] & bit_mask) else 0)

    return img, and_corners


def parse_and_verify_ico(ico_path: pathlib.Path) -> list[dict]:
    data = ico_path.read_bytes()
    if len(data) < 6:
        raise RuntimeError("ICO file too small")
    reserved, img_type, count = struct.unpack_from("<HHH", data, 0)
    if reserved != 0 or img_type != 1:
        raise RuntimeError(f"Invalid ICO header: reserved={reserved} type={img_type}")

    png_sig = b"\x89PNG\r\n\x1a\n"
    frames = []
    for i in range(count):
        bw, bh, colors, res, planes, bpp, size, offset = struct.unpack_from(
            "<BBBBHHII", data, 6 + i * 16
        )
        w = 256 if bw == 0 else bw
        h = 256 if bh == 0 else bh
        blob = data[offset : offset + size]
        if len(blob) != size:
            raise RuntimeError(f"Truncated ICO frame {i}: expected {size} bytes, got {len(blob)}")

        if blob.startswith(png_sig):
            fmt = "PNG"
            with Image.open(io.BytesIO(blob)) as raw:
                img = raw.convert("RGBA")
            if img.size != (w, h):
                raise RuntimeError(f"PNG frame {i} size mismatch: {img.size} vs {(w, h)}")
            and_corners = None
        else:
            fmt = "DIB"
            img, and_corners = decode_dib_32bpp(blob, w, h)

        corner_alphas = [
            img.getpixel((0, 0))[3],
            img.getpixel((w - 1, 0))[3],
            img.getpixel((0, h - 1))[3],
            img.getpixel((w - 1, h - 1))[3],
        ]
        if any(a != 0 for a in corner_alphas):
            raise RuntimeError(f"Frame {w}x{h} ({fmt}) corner alpha not zero: {corner_alphas}")
        if and_corners is not None and any(bit != 1 for bit in and_corners):
            raise RuntimeError(f"Frame {w}x{h} (DIB) AND mask corners not all 1: {and_corners}")

        frames.append(
            {
                "width": w,
                "height": h,
                "format": fmt,
                "bytes": size,
                "bpp": bpp,
                "corner_alphas": corner_alphas,
                "and_corners": and_corners,
                "image": img,
            }
        )

    return frames


def draw_checkerboard(canvas: Image.Image, box: tuple[int, int, int, int], cell: int = 8) -> None:
    x0, y0, x1, y1 = box
    draw = ImageDraw.Draw(canvas)
    c1 = (204, 204, 204, 255)
    c2 = (238, 238, 238, 255)
    for y in range(y0, y1, cell):
        for x in range(x0, x1, cell):
            color = c1 if (((x - x0) // cell) + ((y - y0) // cell)) % 2 == 0 else c2
            draw.rectangle([x, y, min(x + cell, x1) - 1, min(y + cell, y1) - 1], fill=color)


def write_preview_sheet(frames: list[dict], out_path: pathlib.Path) -> None:
    out_path.parent.mkdir(parents=True, exist_ok=True)
    # 3 rows: checkerboard, dark desktop (#1E222A), light desktop (#F3F5F8)
    pad = 24
    col_gap = 20
    row_h = 288
    label_h = 34
    header_h = 56
    widths = [max(f["width"], 64) for f in frames]
    total_w = pad * 2 + sum(widths) + col_gap * (len(frames) - 1) + 120
    total_h = header_h + (row_h + label_h) * 3 + pad

    sheet = Image.new("RGBA", (total_w, total_h), (24, 27, 34, 255))
    draw = ImageDraw.Draw(sheet)
    try:
        font = ImageFont.truetype("C:/Windows/Fonts/consola.ttf", 14)
        title_font = ImageFont.truetype("C:/Windows/Fonts/consolab.ttf", 18)
    except OSError:
        font = ImageFont.load_default()
        title_font = ImageFont.load_default()

    draw.text(
        (pad, 16),
        "app.ico Verification Sheet (#26 Laser Beam) — DIB: 16..64 | PNG: 128..256",
        fill=(240, 244, 248, 255),
        font=title_font,
    )

    rows = [
        ("Checker", None, (220, 224, 230, 255)),
        ("Dark UI", (30, 34, 42, 255), (220, 224, 230, 255)),
        ("Light UI", (243, 245, 248, 255), (30, 34, 42, 255)),
    ]

    for r_idx, (row_label, bg_color, fg_color) in enumerate(rows):
        ry = header_h + r_idx * (row_h + label_h)
        if bg_color is None:
            draw_checkerboard(sheet, (pad, ry, total_w - pad, ry + row_h), cell=12)
        else:
            draw.rectangle([pad, ry, total_w - pad, ry + row_h], fill=bg_color)
        draw.text((pad + 12, ry + row_h // 2 - 8), row_label, fill=fg_color if bg_color else (20, 24, 30, 255), font=font)

        cx = pad + 110
        for f, cw in zip(frames, widths):
            img = f["image"]
            ix = cx + (cw - img.width) // 2
            iy = ry + (row_h - img.height) // 2
            sheet.alpha_composite(img, (ix, iy))
            if r_idx == 2:
                cap = f"{f['width']}px\n{f['format']}\n{f['bytes']}B"
                draw.multiline_text((cx, ry + row_h + 4), cap, fill=(210, 218, 228, 255), font=font, spacing=2)
            cx += cw + col_gap

    sheet.save(out_path, format="PNG")
    print(f"PREVIEW_OK path={out_path} size={sheet.size[0]}x{sheet.size[1]}")


def main() -> int:
    repo_root = pathlib.Path(__file__).resolve().parent.parent
    parser = argparse.ArgumentParser(description="Build resources/app.ico from SVG.")
    parser.add_argument("--svg", type=pathlib.Path, default=repo_root / "resources" / "app_icon.svg")
    parser.add_argument("--out", type=pathlib.Path, default=repo_root / "resources" / "app.ico")
    parser.add_argument("--preview", type=pathlib.Path, default=None)
    args = parser.parse_args()

    if not args.svg.is_file():
        print(f"ERROR: Missing SVG source: {args.svg}", file=sys.stderr)
        return 1

    master = render_svg_via_edge(args.svg, MASTER_SIZE)
    ico_bytes = build_ico_bytes(master)

    args.out.parent.mkdir(parents=True, exist_ok=True)
    args.out.write_bytes(ico_bytes)
    print(f"ICO_WRITE_OK path={args.out} total_bytes={len(ico_bytes)}")

    frames = parse_and_verify_ico(args.out)
    for f in frames:
        and_info = f" and_corners={f['and_corners']}" if f["and_corners"] is not None else ""
        print(
            f"  FRAME {f['width']}x{f['height']} fmt={f['format']} bpp={f['bpp']} "
            f"bytes={f['bytes']} corner_alphas={f['corner_alphas']}{and_info}"
        )

    if args.preview is not None:
        write_preview_sheet(frames, args.preview)

    return 0


if __name__ == "__main__":
    raise SystemExit(main())
