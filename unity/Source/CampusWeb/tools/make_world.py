# -*- coding: utf-8 -*-
"""
Turn the official UNNC campus-map PDF render into game world data.

Reads  : page-0001.png  (a 9243x6290 render of 20251016-campus-map.pdf)
Writes : assets/ground.png   top-down base texture
         assets/water.png    alpha mask of lake + river
         assets/world.json   building polygons, tree positions, landmarks

World frame: X = east, Z = south, origin at the campus centre.
Campus extent is derived from the published 584,666 m2 (144 acre) site area.
"""
import json
import os
import sys
import numpy as np
from collections import deque
from PIL import Image, ImageFilter, ImageDraw

sys.path.insert(0, os.path.dirname(__file__))
import shapes

SRC = r"C:/Users/lenovo/AppData/Local/Temp/campus-png/page-0001.png"
OUT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", "assets"))
CAMPUS_AREA = 584666.0
WORK_SCALE = 3
GROUND_PX = 4096

C_RED = (238, 32, 38)
C_WATER = (174, 222, 228)
C_GRASS = (210, 226, 135)
C_ACAD = (229, 117, 42)
C_ACAD2 = (245, 130, 32)
C_RES = (120, 50, 139)
C_SVC = (82, 97, 108)
C_CASING = (147, 149, 152)
C_SHADE = (230, 231, 233)

# ---------------------------------------------------------------- landmarks
# positions hand-read off the map as (quadrant, x, y) in a 1700x1619 crop,
# converted to metres below
LANDMARKS = [
    # id, name_en, name_zh, x, z (metres), storeys, style
    (1,  "Trent Building", "行政楼", -235, -235, 3, "brick"),
    (2,  "Sir Peter Mansfield Building", "理工楼", -130, 10, 5, "lab"),
    (3,  "YANG Fujia Building", "杨福家楼", -70, -160, 4, "lab"),
    (4,  "Auditorium", "思源报告厅", -45, -140, 2, "hall"),
    (5,  "Portland Building", "学生服务楼", -15, -100, 3, "brick"),
    (6,  "Library", "图书馆", 215, -215, 4, "library"),
    (7,  "Staff Hotel", "教师宾馆", 145, -295, 4, "hotel"),
    (8,  "Student Canteen", "学生餐厅", 240, -300, 2, "hall"),
    (9,  "Villas", "别墅", 245, -145, 3, "house"),
    (12, "Student Residences", "学生宿舍", 315, -140, 6, "dorm"),
    (21, "Sir Colin Campbell Building", "体育馆", 185, 175, 3, "arena"),
    (23, "Residence", "宿舍楼", 250, 25, 5, "dorm"),
    (24, "The Lord Dearing Building", "新教学楼", -60, 105, 4, "lab"),
    (25, "D.H. Lawrence Auditorium", "新报告厅", -25, 70, 3, "hall"),
    (26, "New International Conference Centre", "新国际会议中心", -30, 100, 3, "hall"),
    (28, "Staff Apartments", "教师公寓", 75, -345, 6, "dorm"),
    (29, "Greenaway Building", "海洋经济研究院", -255, 25, 4, "portico"),
    (30, "Innovation and Enterprise Building", "国际创新创业大楼", -100, 175, 5, "lab"),
    (35, "International Conference Centre", "国际会议中心", 60, -330, 3, "hall"),
]

GATES = [
    (1, "GATE 1", -332.0, -240.0, 0),
    (2, "GATE 2", 118.0, -322.0, 0),
    (3, "GATE 3", 304.0, -324.0, 0),
    (4, "GATE 4", 348.0, -296.0, 0),
]
TRACK = {"x": 150.0, "z": 290.0, "w": 196.0, "d": 122.0}

# 地图上两处编号 38 的几何式园圃（顶点按图量取，单位米）：
# 东侧那块夹在杨福家楼和图书馆之间，西侧那块在理工楼西边。
GARDENS = [
    [[-81, -208], [-44, -236], [-10, -213], [-44, -178]],
    [[-146, -126], [-118, -176], [-87, -144], [-118, -95]],
]


STOREY = 4.1


def near(arr, rgb, tol):
    return np.abs(arr - np.array(rgb, dtype=np.int16)).max(axis=2) <= tol


def close_mask(mask, k):
    if k <= 1:
        return mask
    im = Image.fromarray((mask * 255).astype(np.uint8), "L")
    im = im.filter(ImageFilter.MaxFilter(k)).filter(ImageFilter.MinFilter(k))
    return np.asarray(im) > 127


def dilate(mask, k):
    if k <= 1:
        return mask
    im = Image.fromarray((mask * 255).astype(np.uint8), "L")
    return np.asarray(im.filter(ImageFilter.MaxFilter(k))) > 127


def biggest_red_component(red):
    H, W = red.shape
    seen = np.zeros((H, W), bool)
    best = None
    for y in range(H):
        if not red[y].any():
            continue
        for x in np.flatnonzero(red[y]):
            if seen[y, x]:
                continue
            q = deque([(y, x)])
            seen[y, x] = True
            ys, xs = [], []
            while q:
                cy, cx = q.popleft()
                ys.append(cy)
                xs.append(cx)
                for dy in (-1, 0, 1):
                    for dx in (-1, 0, 1):
                        ny, nx = cy + dy, cx + dx
                        if 0 <= ny < H and 0 <= nx < W and red[ny, nx] and not seen[ny, nx]:
                            seen[ny, nx] = True
                            q.append((ny, nx))
            if best is None or len(xs) > len(best[0]):
                best = (xs, ys)
    return best


def convex_hull(pts):
    pts = sorted(set(pts))

    def cross(o, a, b):
        return (a[0] - o[0]) * (b[1] - o[1]) - (a[1] - o[1]) * (b[0] - o[0])

    lo, up = [], []
    for p in pts:
        while len(lo) >= 2 and cross(lo[-2], lo[-1], p) <= 0:
            lo.pop()
        lo.append(p)
    for p in reversed(pts):
        while len(up) >= 2 and cross(up[-2], up[-1], p) <= 0:
            up.pop()
        up.append(p)
    return lo[:-1] + up[:-1]


def main():
    os.makedirs(OUT, exist_ok=True)
    page = Image.open(SRC).convert("RGB")
    pw, ph = page.size
    small = page.resize((pw // WORK_SCALE, ph // WORK_SCALE), Image.LANCZOS)
    arr = np.asarray(small).astype(np.int16)

    # the 3x downsample turns the thin boundary line into a pale pink blend, so
    # detect "reddish" rather than an exact match
    red = (arr[:, :, 0] > 140) & ((arr[:, :, 0] - np.maximum(arr[:, :, 1], arr[:, :, 2])) > 55)
    # the boundary is drawn as a line broken by the four gates, so bridge the
    # gaps first, take the resulting big component, then intersect back with the
    # real red pixels so the hull sits exactly on the drawn line
    bx, by = biggest_red_component(dilate(red, 81))
    keep = np.zeros_like(red)
    keep[np.array(by), np.array(bx)] = True
    sel = red & keep
    ys, xs = np.nonzero(sel)
    xs, ys = xs.tolist(), ys.tolist()
    bx0, by0, bx1, by1 = min(xs), min(ys), max(xs), max(ys)
    bw, bh = bx1 - bx0, by1 - by0
    aspect = bw / bh
    W = (CAMPUS_AREA * aspect) ** 0.5
    H = W / aspect
    pxm = bw / W
    print("campus %.1f x %.1f m   %.3f px/m   aspect %.4f" % (W, H, pxm, aspect))

    def crop(m):
        return m[by0:by1 + 1, bx0:bx1 + 1]

    water = crop(near(arr, C_WATER, 26))
    # 图上「Nottingham Lake」这类深色湖名会把水面戳出字形的洞，先闭合掉
    water = close_mask(water, 11)
    # 地图上还散着上千个几十平方米的淡青色小点（图例、池塘描边、水纹），
    # 不滤掉的话地面上会到处出现小黑水坑 —— 只保留 300 m2 以上的水体。
    _keep = np.zeros_like(water)
    _min_px = 300.0 * pxm * pxm
    for _runs in shapes.components(water):
        if sum(r[2] - r[1] for r in _runs) < _min_px:
            continue
        for _y, _x0, _x1 in _runs:
            _keep[_y, _x0:_x1] = True
    water = _keep
    grass = crop(near(arr, C_GRASS, 30))
    acad = crop(near(arr, C_ACAD, 42) | near(arr, C_ACAD2, 22))
    res = crop(near(arr, C_RES, 46))
    svc = crop(near(arr, C_SVC, 26))
    casing = crop(near(arr, C_CASING, 12))
    shade = crop(near(arr, C_SHADE, 7))
    ch, cw = water.shape
    print("raster", cw, ch)

    # the drawn red line is an irregular fence that leaves the east residence
    # strip outside, so derive the campus footprint from every mapped element
    feat = (water | grass | acad | res | svc)
    fy, fx = np.nonzero(feat)
    hull = convex_hull(list(zip(fx.tolist(), fy.tolist())))
    poly = Image.new("L", (cw, ch), 0)
    ImageDraw.Draw(poly).polygon([(float(a), float(b)) for a, b in hull], fill=255)
    inside = np.asarray(poly) > 127
    print("inside %.3f  hull pts %d" % (inside.mean(), len(hull)))

    b_acad = close_mask(acad & inside, 11)
    b_res = close_mask(res & inside, 11)
    b_svc = close_mask(svc & inside, 11)
    built = b_acad | b_res | b_svc
    # 去掉小于 ~17 m² 的碎块，否则草地上会撒满白色小点
    _keep = np.zeros_like(built)
    for _grp in shapes.components(built):
        if sum(r[2] - r[1] + 1 for r in _grp) > 70:
            for _r in _grp:
                _keep[_r[0], _r[1]:_r[2] + 1] = True
    built = _keep
    b_acad = b_acad & built
    b_res = b_res & built
    b_svc = b_svc & built

    # ---------------------------------------------------------- ground
    # 路面不再由脚本凭空画线：tools/map_roads.py 从官方 PDF 的矢量线稿里
    # 还原出铺装面（paved.png），这里直接用它，保证地面贴图和实体路面同源。
    paved_src = os.path.join(OUT, "paved.png")
    if not os.path.exists(paved_src):
        raise SystemExit("run tools/map_roads.py first (assets/paved.png missing)")

    # 官方地图上有两处编号 38 的几何式园圃：填浅绿、内部画满灰色树丛和小径。
    # 线稿矢量化会把园圃里的小径读成碎白，铺装掩膜在那里变成一块「瑞士奶酪」，
    # 进游戏就是石地上溅了几块绿漆。园圃本身是凸多边形，按读图量到的四个顶点
    # 整块判成草地 —— 边界就是图上画的那条边。
    pf = Image.open(paved_src).convert("L")
    pfx = pf.size[0] / W                      # 铺装掩膜的分辨率（5 px/m）
    gimg = Image.new("L", pf.size, 0)
    gd = ImageDraw.Draw(gimg)
    for g in GARDENS:
        gd.polygon([((x + W / 2) * pfx, (z + H / 2) * pfx) for x, z in g], fill=255)
    ga = np.asarray(gimg) > 127
    pa = np.asarray(pf).copy()
    pa[ga] = 0
    pf = Image.fromarray(pa, "L")
    pf.save(os.path.join(OUT, "paved_clean.png"), optimize=True)
    print("gardens  %.0f m2 total" % (ga.sum() / (pfx * pfx)))
    pv = pf.resize((cw, ch), Image.BILINEAR)
    path = np.asarray(pv) > 120
    print("paved mask from map_roads.py  %.1f%% of campus" % (100.0 * path.mean()))
    apron = dilate(built, 3) & ~built & inside
    hard = (path | apron) & ~water & inside


    rng = np.random.default_rng(7)
    noise = rng.normal(0, 1, (ch, cw, 1)).repeat(3, axis=2)
    base = np.full((ch, cw, 3), (116, 114, 107), np.float32)
    lawn = np.array((112, 137, 70), np.float32)
    lawn2 = np.array((93, 116, 56), np.float32)
    wob = np.clip(rng.normal(0, 1, (ch, cw, 1)), -2.5, 2.5)
    base = np.where(inside[..., None], lawn + (lawn2 - lawn) * ((wob + 2.5) / 5.0), base)
    # 铺装区在地面贴图里画得比路面网格略暗：网格盖不到的那几厘米会变成一道
    # 浅浅的缝，而不是一块发白的亮斑（之前眼睛看到的就是这个）。
    base = np.where(hard[..., None], np.array((146, 142, 132), np.float32), base)
    # 水的颜色现在由水面网格提供，地面这里只画河床（深色淤沙），
    # 这样小片水面掩膜丢失时也不会在草地上留下蓝色方块。
    base = np.where(water[..., None], np.array((46, 52, 48), np.float32), base)
    # 岸线：一圈浅色砾石/驳岸，让湖看起来是嵌进地里的
    shore = dilate(water, 9) & ~water
    base = np.where((shore & ~hard & ~built)[..., None], np.array((138, 133, 120), np.float32), base)
    base = np.where(built[..., None], np.array((186, 182, 173), np.float32), base)

    # anything more than ~45 m from a mapped campus element becomes urban fringe
    near_campus = dilate(feat | water, 95)
    outer_urban = ~near_campus & ~inside
    base = np.where(outer_urban[..., None], np.full((ch, cw, 3), (108, 106, 100), np.float32), base)

    import os as _os
    if _os.environ.get('DEBUG_MASKS'):
        for _n, _m in (("path", path), ("apron", apron), ("hard", hard), ("built", built)):
            Image.fromarray((_m * 255).astype(np.uint8), "L").save(_os.path.join(OUT, "dbg_%s.png" % _n))
    ground = Image.fromarray(np.clip(base, 0, 255).astype(np.uint8), "RGB")
    ground = ground.resize((GROUND_PX, int(round(GROUND_PX * ch / cw))), Image.LANCZOS)
    ground = ground.filter(ImageFilter.GaussianBlur(0.5))
    ground.save(os.path.join(OUT, "ground.png"), optimize=True)
    print("ground.png", ground.size)

    wa = Image.fromarray((water * 255).astype(np.uint8), "L")
    wa = wa.filter(ImageFilter.MaxFilter(3)).filter(ImageFilter.GaussianBlur(1.0))
    wa.resize(ground.size, Image.LANCZOS).save(os.path.join(OUT, "water.png"), optimize=True)

    # ---------------------------------------------------------- landmarks
    marks = []
    for lid, en, zh, mx, mz, storeys, style in LANDMARKS:
        marks.append({"id": lid, "en": en, "zh": zh, "x": float(mx), "z": float(mz),
                      "st": storeys, "style": style,
                      "h": round(storeys * STOREY + 1.6, 1)})
    print("landmarks", len(marks))

    # ---------------------------------------------------------- buildings
    polys = []
    min_area_px = {"acad": 55, "res": 80, "svc": 120}
    for kind, mask, dh in (("acad", b_acad, 18.0), ("res", b_res, 21.0), ("svc", b_svc, 13.0)):
        for fp in shapes.footprints(mask, min_area_px[kind], eps=1.5):
            pts = [(x / pxm - W / 2, y / pxm - H / 2) for x, y in fp["pts"]]
            cx = sum(p[0] for p in pts) / len(pts)
            cz = sum(p[1] for p in pts) / len(pts)
            near_m, bestd = None, 1e9
            for m in marks:
                d = (m["x"] - cx) ** 2 + (m["z"] - cz) ** 2
                if d < bestd:
                    bestd, near_m = d, m
            hit = bestd < 55 ** 2
            polys.append({
                "k": kind,
                "p": [[round(a, 1), round(b, 1)] for a, b in pts],
                "h": near_m["h"] if hit else dh,
                "n": near_m["id"] if hit else 0,
                "s": near_m["style"] if hit else kind,
            })
    # reject anything that is not really covered by the printed block colour
    raw = {"acad": acad, "res": res, "svc": svc}
    kept = []
    min_cov = {"acad": 0.26, "res": 0.30, "svc": 0.24}
    for poly_ in polys:
        im = Image.new("L", (cw, ch), 0)
        ImageDraw.Draw(im).polygon(
            [((a + W / 2) * pxm, (b + H / 2) * pxm) for a, b in poly_["p"]], fill=255)
        m = np.asarray(im) > 127
        area = int(m.sum())
        if area < 55 * pxm * pxm:
            continue
        cov = (m & raw[poly_["k"]]).sum() / max(1, area)
        if cov < min_cov[poly_["k"]]:
            continue
        kept.append(poly_)
    polys = kept
    print("footprints", len(polys))

    plantable = inside & ~water & ~hard & ~built
    trees = []
    step = max(2, int(round(10.0 * pxm)))
    for yi in range(0, ch, step):
        for xi in range(0, cw, step):
            patch = plantable[max(0, yi - step // 2):yi + step // 2,
                              max(0, xi - step // 2):xi + step // 2]
            if patch.size == 0 or patch.mean() < 0.7:
                continue
            if rng.random() > 0.6:
                continue
            trees.append([
                round((xi + rng.uniform(-0.45, 0.45) * step) / pxm - W / 2, 1),
                round((yi + rng.uniform(-0.45, 0.45) * step) / pxm - H / 2, 1),
                round(float(rng.uniform(0.8, 1.45)), 2),
            ])
    print("trees", len(trees))

    # 岸线轮廓：游戏里沿这条线砌驳岸石墙 + 石栏杆（人下不到河道里）
    shore_rings = []
    for r in shapes.rings(water, min_area_px=260, eps=1.3):
        if r["depth"] != 0:
            continue
        pts = [[round(x / pxm - W / 2, 1), round(y / pxm - H / 2, 1)] for x, y in r["pts"]]
        if len(pts) >= 4:
            shore_rings.append(pts)
    print("shore rings %d  pts %d" % (len(shore_rings), sum(len(p) for p in shore_rings)))

    paths_fp = os.path.join(OUT, "paths.json")
    paths = json.load(open(paths_fp, encoding="utf-8")) if os.path.exists(paths_fp) else []
    print("path polygons", len(paths))

    world = {
        "w": round(W, 1), "h": round(H, 1), "pxm": round(pxm, 3),
        "cal": {"bx0": int(bx0), "by0": int(by0), "work": WORK_SCALE,
                "page_w": pw, "page_h": ph},
        "hull": [[round(x / pxm - W / 2, 1), round(y / pxm - H / 2, 1)] for x, y in hull],
        "marks": marks,
        "gates": [{"id": a, "label": b, "x": c, "z": d} for a, b, c, d, _ in GATES],
        "track": TRACK,
        "paths": paths,
        "shore": shore_rings,
        "polys": polys,
        "trees": trees,
    }
    with open(os.path.join(OUT, "world.json"), "w", encoding="utf-8") as f:
        json.dump(world, f, ensure_ascii=False, separators=(",", ":"))
    print("world.json %.1f kB" % (os.path.getsize(os.path.join(OUT, "world.json")) / 1024))


if __name__ == "__main__":
    main()
