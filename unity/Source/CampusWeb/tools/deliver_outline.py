# -*- coding: utf-8 -*-
"""出交付图：白纸描图 / 矢量叠加 / 原图核对，并把最终数据写成 assets/outline_pdf.json。"""
import json
import math
import sys

sys.path.insert(0, r"D:/ProgramData/work Buddy/spaces/2026_11_21_20-39-25/unnc-one-day/tools")

from PIL import Image, ImageDraw, ImageFont

import pdf_fills as PF

ROOT = r"D:/ProgramData/work Buddy/spaces/2026_11_21_20-39-25/unnc-one-day"
SRC = ROOT + r"/assets/polys_pdf2.json"
OVL = r"E:/UNNC_Y1_FAM/NAA/VR/Codex/output/campus/campus-outline-overlay.png"

PTY = 3018.9
RX0, RY1, PXM = 734.85, 2483.51, 2.92180
W, H = 732.11, 798.60

FONT = r"C:/Windows/Fonts/msyh.ttc"
FONTB = r"C:/Windows/Fonts/msyhbd.ttc"


def font(sz, bold=False):
    try:
        return ImageFont.truetype(FONTB if bold else FONT, sz)
    except Exception:
        return ImageFont.load_default()


def w2pt(x, z):
    return ((x + W / 2) * PXM + RX0, RY1 - (z + H / 2) * PXM)


def area(p):
    a = 0.0
    for i in range(len(p)):
        x0, y0 = p[i]
        x1, y1 = p[(i + 1) % len(p)]
        a += x0 * y1 - x1 * y0
    return abs(a) / 2


def drawing(polys):
    """白纸黑线：1 px = 0.4 m。"""
    s = 2.5
    pad = 90
    xs = [q[0] for o in polys for q in o["p"]]
    zs = [q[1] for o in polys for q in o["p"]]
    x0, x1, z0, z1 = min(xs), max(xs), min(zs), max(zs)
    w = int((x1 - x0) * s) + pad * 2
    h = int((z1 - z0) * s) + pad * 2 + 60
    img = Image.new("RGB", (w, h), "#fbfaf7")
    d = ImageDraw.Draw(img)
    T = lambda x, z: (pad + (x - x0) * s, pad + 40 + (z - z0) * s)
    for o in polys:
        q = [T(x, z) for x, z in o["p"]]
        d.polygon(q, fill="#eceae4", outline=None)
    for o in polys:
        q = [T(x, z) for x, z in o["p"]]
        d.line(q + [q[0]], fill="#1c1c1c", width=2, joint="curve")
    # 指北针
    nx, ny = w - 62, pad + 18
    d.line([(nx, ny + 34), (nx, ny)], fill="#1c1c1c", width=2)
    d.polygon([(nx, ny - 6), (nx - 6, ny + 10), (nx + 6, ny + 10)], fill="#1c1c1c")
    d.text((nx - 5, ny + 38), "N", font=font(15, True), fill="#1c1c1c")
    # 比例尺 50 m
    bx, by = pad, h - 44
    L = 50 * s
    d.line([(bx, by), (bx + L, by)], fill="#1c1c1c", width=3)
    for k in (0, 0.5, 1):
        d.line([(bx + L * k, by - 6), (bx + L * k, by + 6)], fill="#1c1c1c", width=2)
    d.text((bx + L + 10, by - 9), "50 m", font=font(15), fill="#1c1c1c")
    # 标题
    d.text((pad, 14), "宁波诺丁汉大学 · 建筑外轮廓（共 %d 栋）" % len(polys), font=font(26, True), fill="#1c1c1c")
    d.text((pad, 48), "顶点全部取自 20251016-campus-map.pdf 的矢量填充路径，无人工描摹、无近似",
           font=font(14), fill="#6a6a6a")
    return img


def overlay(polys, out, base_kind):
    if base_kind == "vec":
        SC = 0.62
        pdf = open(PF.PDF, "rb").read()
        ops = []
        for s in PF.streams(pdf):
            ops += PF.run(s)
        img = Image.new("RGB", (int(4436.22 * SC), int(PTY * SC)), "white")
        d = ImageDraw.Draw(img)
        for col, subs, lw in ops:
            if col[0] == "S":
                rgb = tuple(int(max(0, min(1, c)) * 255) for c in col[1:])
                wpx = max(1, int(round(lw * SC)))
                for p in subs:
                    q = [(x * SC, (PTY - y) * SC) for x, y in p]
                    if len(q) >= 2:
                        d.line(q, fill=rgb, width=wpx)
            else:
                rgb = tuple(int(max(0, min(1, c)) * 255) for c in col)
                for p in subs:
                    q = [(x * SC, (PTY - y) * SC) for x, y in p]
                    if len(q) >= 3:
                        d.polygon(q, fill=rgb)
        k = SC
        colr = (255, 0, 150)
        width = 2
    else:
        img = Image.open(OVL).convert("RGB")
        k = img.width / 4436.22
        colr = (0, 200, 255)
        width = 2

    d = ImageDraw.Draw(img)
    for i, o in enumerate(polys):
        q = [w2pt(x, z) for x, z in o["p"]]
        q = [(x * k, (PTY - y) * k) for x, y in q]
        d.line(q + [q[0]], fill=colr, width=width)
        cx = sum(t[0] for t in q) / len(q)
        cy = sum(t[1] for t in q) / len(q)
        d.text((cx - 4, cy - 5), str(i + 1), font=font(11, True), fill=(20, 20, 20))
    # 图例
    lx, ly = 16, img.height - 40
    d.rectangle([lx, ly, lx + 16, ly + 4], fill=colr)
    d.text((lx + 24, ly - 6), "%s：从 PDF 矢量填充路径提取的 %d 栋建筑外轮廓" % (
        "洋红" if base_kind == "vec" else "青色", len(polys)), font=font(15), fill=(20, 20, 20))
    img.save(out)
    print(out, img.size)


def main():
    polys = json.load(open(SRC, encoding="utf-8"))["polys"]

    img = drawing(polys)
    img.save(ROOT + r"/建筑外轮廓-描图.png")
    print("描图", img.size)

    overlay(polys, ROOT + r"/建筑外轮廓-叠加.png", "vec")
    overlay(polys, ROOT + r"/建筑外轮廓-原图核对.png", "raster")

    out = {
        "source": "20251016-campus-map.pdf（纯矢量，无位图）",
        "method": "解析内容流 → 按填充色取建筑色块路径（m/l/re/h，无贝塞尔）→ 合并同色相接 → 剔除被包含的嵌套块",
        "transform": {"pt_per_m": PXM, "x0_pt": RX0, "y_bottom_pt": RY1, "W_m": W, "H_m": H},
        "count": len(polys),
        "area_total_m2": round(sum(area(o["p"]) for o in polys), 0),
        "polys": polys,
    }
    json.dump(out, open(ROOT + r"/assets/outline_pdf.json", "w", encoding="utf-8"),
              ensure_ascii=False, separators=(",", ":"))
    print("数据 %d 栋，面积 %.0f m2" % (len(polys), out["area_total_m2"]))


if __name__ == "__main__":
    main()
