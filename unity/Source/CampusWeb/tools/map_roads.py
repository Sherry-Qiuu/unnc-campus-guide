# -*- coding: utf-8 -*-
"""Rebuild the campus path/road network from the official map's own vector art.

The published PDF is pure vector (Illustrator, no raster image inside): every
kerb, path edge and building outline is a real line.  Instead of guessing a
road list, this script

  1. pulls every line/curve out of page 1 with PyMuPDF,
  2. rasterises that line-work at ROAD_PXM px per metre in world metres,
  3. flood-fills the white space the lines enclose -> one cell per paved area,
  4. keeps the cells that read as corridors (mean width below WIDTH_LIMIT),
  5. traces their outlines (outer ring + holes) into roads.json.

Because the shapes come straight from the drawing, the in-game roads land
exactly where the printed map puts them.
"""
import json
import os
import sys
import time

import numpy as np
import pymupdf
from PIL import Image, ImageDraw, ImageFilter

sys.path.insert(0, os.path.dirname(__file__))
import shapes

HERE = os.path.dirname(os.path.abspath(__file__))
ROOT = os.path.abspath(os.path.join(HERE, ".."))
ASSETS = os.path.join(ROOT, "assets")
PDF = "D:/ProgramData/work Buddy/spaces/2026_11_21_20-39-25/20251016-campus-map.pdf"

ROAD_PXM = 5.0          # raster resolution for the line-work, px per metre
WIDTH_LIMIT = 15.0      # cells wider than this are lawns / open ground
MIN_AREA = 10.0         # m2, drop speckle
EPS = 0.26              # RDP tolerance, metres
LINE_M = 0.42           # drawn line width, metres

# the map's grey line family + the dark outline colour
GRAYS = [
    (0.577, 0.586, 0.596), (0.655, 0.664, 0.673), (0.737, 0.744, 0.753),
    (0.594, 0.603, 0.619), (0.137, 0.122, 0.125), (0.32, 0.382, 0.424),
]


def near(c, tol=0.055):
    if c is None:
        return False
    return any(max(abs(a - b) for a, b in zip(c, g)) <= tol for g in GRAYS)


def segs_of(page, cal):
    """every drawn line, mapped from PDF points to world metres"""
    pw = cal["page_w"]
    bx0, by0 = cal["bx0"] * cal["work"], cal["by0"] * cal["work"]
    pxm = cal["pxm"] * cal["work"]
    sx = pw / page.rect.width
    W, H = cal["W"], cal["H"]

    def M(p):
        return ((p.x * sx - bx0) / pxm - W / 2.0,
                (p.y * sx - by0) / pxm - H / 2.0)

    out = []
    for g in page.get_drawings():
        if g["type"] not in ("s", "fs", "S"):
            continue
        if not (near(g["color"]) or near(g["fill"])):
            continue
        for it in g["items"]:
            op = it[0]
            if op == "l":
                out.append((M(it[1]), M(it[2])))
            elif op == "c":
                p0, p1, p2, p3 = M(it[1]), M(it[2]), M(it[3]), M(it[4])
                prev = p0
                for i in range(1, 7):
                    u = i / 6.0
                    v = 1 - u
                    q = (v ** 3 * p0[0] + 3 * v * v * u * p1[0] + 3 * v * u * u * p2[0] + u ** 3 * p3[0],
                         v ** 3 * p0[1] + 3 * v * v * u * p1[1] + 3 * v * u * u * p2[1] + u ** 3 * p3[1])
                    out.append((prev, q))
                    prev = q
            elif op in ("re", "qu"):
                r = it[1] if op == "re" else it[1].rect
                c = [M(pymupdf.Point(r.x0, r.y0)), M(pymupdf.Point(r.x1, r.y0)),
                     M(pymupdf.Point(r.x1, r.y1)), M(pymupdf.Point(r.x0, r.y1))]
                for i in range(4):
                    out.append((c[i], c[(i + 1) % 4]))
    return out


def mask_of(gw, gh, to_px, polys_list):
    img = Image.new("L", (gw, gh), 0)
    d = ImageDraw.Draw(img)
    for pts in polys_list:
        d.polygon([to_px(x, z) for x, z in pts], fill=255)
    return np.asarray(img) > 127


def find_bridges(paved, wet, pxm, to_world, max_span=62.0, width=7.0, limit=5):
    """图上的过河点：两岸铺装隔水相望、且视线垂直于岸线的地方才架桥。

    岸线法线由水面掩膜的梯度给出，每个岸边像素只沿法线打一条射线；
    对岸在 max_span 米内接到铺装、且整段几乎全是水，才记一处过河点。
    """
    f = wet.astype(np.float32)
    k = np.ones((5, 5), np.float32) / 25.0
    fb = np.zeros_like(f)
    for dy in range(-2, 3):
        for dx in range(-2, 3):
            fb += np.roll(np.roll(f, dy, 0), dx, 1) * (1.0 / 25.0)
    gy, gx = np.gradient(fb)

    shore = paved & dilate_np(wet, 1)
    ys, xs = np.nonzero(shore)
    if not len(xs):
        return []
    step = 2
    xs, ys = xs[::step], ys[::step]
    h, w = paved.shape
    cand = []
    maxk = int(max_span * pxm)
    for i in range(len(xs)):
        x0, y0 = xs[i], ys[i]
        nx, ny = gx[y0, x0], gy[y0, x0]
        L = (nx * nx + ny * ny) ** 0.5
        if L < 1e-4:
            continue
        nx, ny = nx / L, ny / L
        water_run = 0
        for k2 in range(1, maxk):
            qx = int(round(x0 + nx * k2))
            qy = int(round(y0 + ny * k2))
            if not (0 <= qx < w and 0 <= qy < h):
                break
            if wet[qy, qx]:
                water_run += 1
                continue
            if paved[qy, qx] and water_run >= 11.0 * pxm:
                span = k2 / pxm
                if water_run / float(k2) > 0.86:
                    cand.append((span, x0, y0, qx, qy, nx, ny))
                break
            if water_run == 0:
                break
    if not cand:
        return []
    cand.sort()
    out = []
    for span, x0, y0, x1, y1, nx, ny in cand:
        cx, cy = (x0 + x1) / 2 / pxm, (y0 + y1) / 2 / pxm
        if len(out) >= limit:
            break
        if any((cx - o[0]) ** 2 + (cy - o[1]) ** 2 < 42.0 ** 2 for o in out):
            continue
        ax, az = to_world(x0, y0)
        bx, bz = to_world(x1, y1)
        ux, uz = (bx - ax), (bz - az)
        L = max(1e-6, (ux * ux + uz * uz) ** 0.5)
        ux, uz = ux / L, uz / L
        ex, ez = ux * 5.2, uz * 5.2   # 两头往岸上多伸一点，人能走上去
        px_, pz_ = -uz, ux
        hw = width / 2
        poly = [[ax - ex + px_ * hw, az - ez + pz_ * hw],
                [bx + ex + px_ * hw, bz + ez + pz_ * hw],
                [bx + ex - px_ * hw, bz + ez - pz_ * hw],
                [ax - ex - px_ * hw, az - ez - pz_ * hw]]
        out.append((cx, cy, poly))
    return [o[2] for o in out]


def dilate_np(mask, k=1):
    m = mask.copy()
    for _ in range(k):
        m2 = m.copy()
        m2[1:, :] |= m[:-1, :]
        m2[:-1, :] |= m[1:, :]
        m2[:, 1:] |= m[:, :-1]
        m2[:, :-1] |= m[:, 1:]
        m = m2
    return m


def main():
    world = json.load(open(os.path.join(ASSETS, "world.json"), encoding="utf-8"))
    W, H = world["w"], world["h"]
    cal = dict(world["cal"], pxm=world["pxm"], W=W, H=H)
    page = pymupdf.open(PDF)[0]
    print("page %.0f x %.0f pt" % (page.rect.width, page.rect.height))

    S = segs_of(page, cal)
    print("line segments", len(S))

    gw, gh = int(round(W * ROAD_PXM)), int(round(H * ROAD_PXM))
    to_px = lambda x, z: ((x + W / 2) * ROAD_PXM, (z + H / 2) * ROAD_PXM)

    img = Image.new("L", (gw, gh), 0)
    d = ImageDraw.Draw(img)
    lw = max(1, int(round(LINE_M * ROAD_PXM)))
    for a, b in S:
        d.line([to_px(*a), to_px(*b)], fill=255, width=lw)
    barrier = np.asarray(img) > 127
    print("barrier %.1f%%" % (100.0 * barrier.mean()))

    built = mask_of(gw, gh, to_px, [p["p"] for p in world["polys"]])
    # 水面本身没有描边，只有一条淡青色线，所以湖面会和岸边铺装连成一个连通域。
    # 直接把水面从自由区里挖掉（图上画了桥的地方本来就不是水色，桥会保留下来）。
    wet_fp = os.path.join(ASSETS, "water.png")
    if os.path.exists(wet_fp):
        wm = Image.open(wet_fp).convert("L").resize((gw, gh), Image.BILINEAR)
        water_px = np.asarray(wm) > 110
        print("water %.1f%% excluded" % (100.0 * water_px.mean()))
    else:
        water_px = np.zeros((gh, gw), bool)
    free = (~barrier) & (~built) & (~water_px)

    comps = shapes.components(free)
    print("cells", len(comps))
    px_area = 1.0 / (ROAD_PXM * ROAD_PXM)
    cells = []
    for runs in comps:
        area = sum(r[2] - r[1] for r in runs) * px_area
        if area < MIN_AREA:
            continue
        cells.append({"runs": runs, "area": area})

    # width: 2*area/perimeter, perimeter counted from exposed pixel sides
    paved, allmask = [], []
    detail = []
    for c in cells:
        ys = [r[0] for r in c["runs"]]
        y0, y1 = min(ys), max(ys) + 1
        x0 = min(r[1] for r in c["runs"])
        x1 = max(r[2] for r in c["runs"])
        sub = np.zeros((y1 - y0, x1 - x0), bool)
        for y, a, b in c["runs"]:
            sub[y - y0, a - x0:b - x0] = True
        up = np.zeros_like(sub); up[1:] = sub[:-1]
        dn = np.zeros_like(sub); dn[:-1] = sub[1:]
        lf = np.zeros_like(sub); lf[:, 1:] = sub[:, :-1]
        rt = np.zeros_like(sub); rt[:, :-1] = sub[:, 1:]
        per = int(((sub & ~up).sum() + (sub & ~dn).sum() + (sub & ~lf).sum() + (sub & ~rt).sum()))
        wdt = 2.0 * c["area"] / max(1e-6, per / ROAD_PXM)
        c.update(bbox=(x0, y0, x1, y1), sub=sub, w=wdt)
        allmask.append(c)

    allmask.sort(key=lambda c: -c["area"])
    detail = [c for c in allmask if c["w"] <= WIDTH_LIMIT]
    print("cells kept %d / %d   paved %.0f m2" % (len(detail), len(allmask),
          sum(c["area"] for c in detail)))
    for c in allmask[:10]:
        print("   %7.0f m2  w %5.1f m  bbox %s" % (c["area"], c["w"], c["bbox"]))

    paved = np.zeros((gh, gw), bool)
    for c in detail:
        y0, x0 = c["bbox"][1], c["bbox"][0]
        paved[y0:y0 + c["sub"].shape[0], x0:x0 + c["sub"].shape[1]] |= c["sub"]

    # 地图上每块铺装面都有一圈 0.42 m 的描边；两块铺装挨着的地方（广场 + 人行道）
    # 这条线会在掩膜里变成一条 0.4 m 的「空缝」，铺到游戏里就是满地黑线。
    # 用闭运算把 1.4 m 以内的缝补上，地面才连成整片。
    def _close(m, k):
        im = Image.fromarray((m * 255).astype(np.uint8), "L")
        im = im.filter(ImageFilter.MaxFilter(k)).filter(ImageFilter.MinFilter(k))
        return np.asarray(im) > 127
    paved = _close(paved, 7)
    print("paved after close %.1f%%" % (100.0 * paved.mean()))

    Image.fromarray((paved * 255).astype(np.uint8), "L").save(os.path.join(ASSETS, "paved.png"))
    Image.fromarray(((barrier | built) * 255).astype(np.uint8), "L").save(
        os.path.join(ASSETS, "dbg_lines.png"))

    # -------------------------------------------------------------- polygons
    t0 = time.time()
    polys = []
    for c in detail:
        # 每块铺装往外长 0.4 m：相邻两块（广场 / 人行道 / 车行道）就叠在一起，
        # 中间那条描边留下的缝被盖住，游戏里不会再满地黑线。
        pad = 3
        sp = np.zeros((c["sub"].shape[0] + pad * 2, c["sub"].shape[1] + pad * 2), bool)
        sp[pad:-pad, pad:-pad] = c["sub"]
        for _ in range(2):
            sp = dilate_np(sp)
        for r in shapes.rings(sp, min_area_px=MIN_AREA * ROAD_PXM * ROAD_PXM,
                              eps=EPS * ROAD_PXM):
            y0, x0 = c["bbox"][1] - pad, c["bbox"][0] - pad
            pts = [[round((x + x0) / ROAD_PXM - W / 2, 1),
                    round((y + y0) / ROAD_PXM - H / 2, 1)] for x, y in r["pts"]]
            if len(pts) < 3:
                continue
            polys.append({"p": pts, "w": round(c["w"], 1), "h": r["depth"]})
    print("polygons %d  pts %d  %.1fs" % (len(polys), sum(len(p["p"]) for p in polys),
                                          time.time() - t0))

    # 运行时用的小尺寸掩膜（判断脚下是不是铺装 / 是不是桥面）
    sm = Image.fromarray((paved * 255).astype(np.uint8), "L").resize(
        (int(round(W * 2)), int(round(H * 2))), Image.BILINEAR)
    sm.save(os.path.join(ASSETS, "paved_small.png"), optimize=True)

    # ------------------------------------------------------------ 过河点
    br = find_bridges(paved, water_px, ROAD_PXM,
                      lambda x, y: (x / ROAD_PXM - W / 2, y / ROAD_PXM - H / 2))
    for q in br:
        polys.append({"p": [[round(a, 1), round(b, 1)] for a, b in q], "w": 7.0, "h": 0, "br": 1})
    print("bridges", len(br))

    json.dump(polys, open(os.path.join(ASSETS, "paths.json"), "w"), separators=(",", ":"))
    print("paths.json %.1f kB   paved_small %.1f kB"
          % (os.path.getsize(os.path.join(ASSETS, "paths.json")) / 1024,
             os.path.getsize(os.path.join(ASSETS, "paved_small.png")) / 1024))

    # -------------------------------------------------------------- preview
    base = Image.open(os.path.join(ASSETS, "ground.png")).convert("RGB")
    base = base.resize((gw, gh), Image.LANCZOS)
    ov = Image.new("RGB", (gw, gh), (0, 0, 0))
    dm = ImageDraw.Draw(ov)
    for p in polys:
        if p["h"]:
            continue
        dm.polygon([to_px(x, z) for x, z in p["p"]],
                   fill=(230, 120, 40) if p["w"] >= 8 else (250, 220, 90))
    base = Image.blend(base, ov, 0.55)
    base.resize((1100, int(1100 * gh / gw)), Image.LANCZOS).save(os.path.join(ASSETS, "_roads_check.png"))
    print("preview written")


if __name__ == "__main__":
    main()
