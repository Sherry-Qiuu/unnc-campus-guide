# -*- coding: utf-8 -*-
"""两处编号 38 的几何园圃：把 PDF 里那块「绿色填充」整块做成草坪。

官方地图上，这两块园圃各是一个圆角菱形（35 个顶点的填充路径，填色 0.8/1.0/0.4），
里面画了浅灰的小径、树丛符号和「38」序号。之前铺装掩膜把里面的灰线当成了铺装，
进游戏就成了「灰石地 + 绿色碎花边」。现在改为：

  1. 直接从 PDF 矢量路径取出这两块绿色填充的精确外轮廓（不目测、不描图）；
  2. ground.png 里轮廓内部全部重画成草地（去掉灰线、序号残留的白斑），
     草皮噪声按 make_world.py 同一套参数生成，和旁边的草无缝；
  3. 园圃菱形外那圈台阶轮廓线（被线稿矢量化成一圈细碎铺装块）也一并清掉；
  4. paved_clean.png 里这些区域清零，paved_mask.png / paved_small.png 都从它派生。

用法： python tools/garden_lawn.py [--dry]
"""
import json
import os
import sys

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

sys.path.insert(0, os.path.dirname(__file__))
import pdf_fills as PF
import shapes

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
ASSETS = os.path.join(ROOT, "assets")

PTY = 3018.9
RX0, RY1, PXM = 734.85, 2483.51, 2.92180
# 与 make_world.py / build.py 的地面栅格同一套世界框
W, H = 732.5, 798.2

GREEN = (0.8, 1.0, 0.4)
LAWN = np.array((112, 137, 70), np.float32)
LAWN2 = np.array((93, 116, 56), np.float32)

FRAG_MAX_M2 = 120.0     # 小于这个面积的铺装碎块才可能是园圃台阶轮廓
FRAG_NEAR_M = 8.0       # 且离园圃轮廓不超过 8 m
GROW_POLY = 0.35        # 草地重画时向外多吃 0.35 m，盖掉压在边上的抗锯齿灰边
GROW_FRAG = 0.45        # 碎线外扩，保证灰边被盖住


def to_world(x, y):
    return ((x - RX0) / PXM - W / 2, (RY1 - y) / PXM - H / 2)


def sign_area(p):
    a = 0.0
    for i in range(len(p)):
        x0, y0 = p[i]
        x1, y1 = p[(i + 1) % len(p)]
        a += x0 * y1 - x1 * y0
    return a / 2


def seg_dist(ax, az, bx, bz, x, z):
    dx, dz = bx - ax, bz - az
    L2 = dx * dx + dz * dz
    t = 0.0 if L2 == 0 else max(0.0, min(1.0, ((x - ax) * dx + (z - az) * dz) / L2))
    return ((ax + t * dx - x) ** 2 + (az + t * dz - z) ** 2) ** 0.5


def near_dist(poly, x, z):
    return min(seg_dist(poly[i][0], poly[i][1], poly[(i + 1) % len(poly)][0],
                        poly[(i + 1) % len(poly)][1], x, z) for i in range(len(poly)))


def garden_polys():
    pdf = open(PF.PDF, "rb").read()
    ops = []
    for s in PF.streams(pdf):
        ops += PF.run(s)
    out = []
    for col, subs, lw in ops:
        if col[0] == "S" or len(col) != 3:
            continue
        if any(abs(col[i] - GREEN[i]) > 0.02 for i in range(3)):
            continue
        for p in subs:
            ar = abs(sign_area(p))
            # 两块园圃：面积约 2.08 万 pt²（≈ 2440 m²），35 个顶点
            if 19000 < ar < 23000 and 30 <= len(p) <= 40:
                pts = [to_world(x, y) for x, y in p]
                if pts[0] == pts[-1]:
                    pts = pts[:-1]
                out.append(pts)
    return out


def raster_poly(poly, w, h, grow=0.0):
    """世界多边形 → 布尔掩膜（w×h，覆盖 W×H 世界框）。grow>0 外扩（米）。"""
    im = Image.new("L", (w, h), 0)
    sx, sy = w / W, h / H
    if grow:
        # 形状近似凸，按质心等比放大 ≈ 均匀外扩
        cx = sum(q[0] for q in poly) / len(poly)
        cz = sum(q[1] for q in poly) / len(poly)
        r = 1.0 + grow / 35.0
        poly = [(cx + (x - cx) * r, cz + (z - cz) * r) for x, z in poly]
    ImageDraw.Draw(im).polygon([((x + W / 2) * sx, (z + H / 2) * sy) for x, z in poly], fill=255)
    return np.asarray(im) > 127


def lawn_fill(shape, seed=11):
    """整块草地：和 make_world.py 画周围草地完全同一套做法 ——
    先在低分辨率栅格（约 2.74 个成品像素 = 1 个栅格像素）上取 wob~N(0,1)（截到 ±2.5），
    两色之间线性插值，再 LANCZOS 放大到成品尺寸、轻糊 0.5 px。
    这样补出来的草和旁边原有的草在均值、颗粒粗细上都一致（均值约 102/126/63，std≈3.7）。"""
    h, w = shape
    rng = np.random.default_rng(seed)
    k = 2.74
    lw_, lh_ = max(2, int(round(w / k))), max(2, int(round(h / k)))
    wob = np.clip(rng.normal(0, 1, (lh_, lw_)), -2.5, 2.5).astype(np.float32)
    t = ((wob + 2.5) / 5.0)[..., None]
    col = LAWN + (LAWN2 - LAWN) * t
    img = Image.fromarray(np.clip(col + 0.5, 0, 255).astype(np.uint8), "RGB")
    img = img.resize((w, h), Image.LANCZOS).filter(ImageFilter.GaussianBlur(0.5))
    return np.asarray(img).astype(np.float32)


def grow_mask(m, px):
    im = Image.fromarray((m * 255).astype(np.uint8), "L")
    im = im.filter(ImageFilter.MaxFilter(2 * px + 1))
    return np.asarray(im) > 127


def main():
    dry = "--dry" in sys.argv
    polys = garden_polys()
    print("园圃轮廓 %d 块" % len(polys))
    assert len(polys) == 2, "预期两块绿色填充，实际 %d" % len(polys)
    for i, p in enumerate(polys):
        xs = [q[0] for q in p]
        zs = [q[1] for q in p]
        print("  #%d  %d 顶点  bbox x %.1f..%.1f  z %.1f..%.1f  面积 %.0f m2"
              % (i, len(p), min(xs), max(xs), min(zs), max(zs), abs(sign_area(p))))

    # ---- A. 铺装掩膜：raw paved.png → 清掉园圃菱形 + 园圃台阶轮廓碎块
    pv = Image.open(os.path.join(ASSETS, "paved.png")).convert("L")
    pw, ph = pv.size
    ppm = pw / W
    pa = np.asarray(pv).copy()
    for p in polys:
        pa[raster_poly(p, pw, ph, 0.0)] = 0
    art = np.zeros_like(pa)
    frags = 0
    for runs in shapes.components(pa > 120):
        area = sum(r[2] - r[1] for r in runs) / (ppm * ppm)
        if area > FRAG_MAX_M2:
            continue
        ys = [r[0] for r in runs]
        cx = (min(r[1] for r in runs) + max(r[2] for r in runs)) / 2 / ppm - W / 2
        cz = (min(ys) + max(ys)) / 2 / ppm - H / 2
        if min(near_dist(p, cx, cz) for p in polys) > FRAG_NEAR_M:
            continue
        frags += 1
        print("    清除台阶轮廓碎块 %.1f m2  (%.1f, %.1f)" % (area, cx, cz))
        for y, x0, x1 in runs:
            pa[y, x0:x1] = 0
            art[y, x0:x1] = 255
    cleaned = Image.fromarray(pa, "L")
    print("paved_clean.png %s  铺装剩余 %.2f%%  清除碎块 %d 块" % (pv.size, 100.0 * (pa > 120).mean(), frags))

    # ---- B. ground.png：园圃菱形 + 碎块区域重画成草地
    gp = os.path.join(ASSETS, "ground.png")
    g = Image.open(gp).convert("RGB")
    ga = np.asarray(g).astype(np.float32)
    gw, gh = g.size
    repaint = Image.new("L", (gw, gh), 0)
    for i, p in enumerate(polys):
        repaint.paste(255, mask=Image.fromarray((raster_poly(p, gw, gh, GROW_POLY) * 255).astype(np.uint8), "L"))
    if art.any():
        am = Image.fromarray(art, "L").filter(ImageFilter.MaxFilter(5)).resize((gw, gh), Image.NEAREST)
        repaint.paste(255, mask=am)
    rm = np.asarray(repaint) > 127
    ys, xs = np.nonzero(rm)
    y0, y1, x0, x1 = ys.min(), ys.max() + 1, xs.min(), xs.max() + 1
    sub = rm[y0:y1, x0:x1]
    patch = lawn_fill((y1 - y0, x1 - x0), seed=17)
    region = ga[y0:y1, x0:x1]
    region[sub] = patch[sub]
    ga[y0:y1, x0:x1] = region
    out = Image.fromarray(np.clip(ga + 0.5, 0, 255).astype(np.uint8), "RGB")
    print("ground.png %s  重画草地 %.0f m2" % (g.size, rm.sum() / (gw / W * gh / H)))

    if not dry:
        out.save(gp, optimize=True)
        cleaned.save(os.path.join(ASSETS, "paved_clean.png"), optimize=True)

        # ---- C. 运行时两张掩膜都从 paved_clean 派生（和 build.py 同一套缩放/阈值）
        pm = cleaned.resize((2100, round(2100 * ph / pw)), Image.LANCZOS)
        pm.point(lambda v: 255 if v > 110 else 0).save(os.path.join(ASSETS, "paved_mask.png"), optimize=True)
        sm = cleaned.resize((int(round(W * 2)), int(round(H * 2))), Image.BILINEAR)
        sm.point(lambda v: 255 if v > 120 else 0).convert("1").save(
            os.path.join(ASSETS, "paved_small.png"), optimize=True)
        print("paved_mask.png %s   paved_small.png %s" % (pm.size, sm.size))

    # 调试图：修正后 ground + 清掉的铺装范围（洋红）
    dbg = out.resize((1024, round(1024 * gh / gw)), Image.LANCZOS)
    da = np.asarray(dbg).copy()
    rm_s = np.asarray(repaint.resize((1024, round(1024 * gh / gw)), Image.NEAREST)) > 127
    edge = rm_s & ~(np.roll(rm_s, 1, 0) & np.roll(rm_s, -1, 0) & np.roll(rm_s, 1, 1) & np.roll(rm_s, -1, 1))
    da[edge] = (255, 0, 0)
    Image.fromarray(da).save(os.path.join(ASSETS, "_dbg_garden_fix.png"))
    json.dump([[[round(x, 2), round(z, 2)] for x, z in p] for p in polys],
              open(os.path.join(ASSETS, "garden_lawn.json"), "w"), separators=(",", ":"))
    print("done")


if __name__ == "__main__":
    main()
