# -*- coding: utf-8 -*-
"""从 20251016-campus-map.pdf 直接取建筑填充路径 → 游戏世界坐标。

已确认的事实
------------
* 原始 PDF 纯矢量，无一张位图；页面 4436.22 x 3018.9 pt。
* 校区红边界描边 bbox = 734.85,150.15 - 2873.93,2483.51，
  与 make_world.py 的「584,666 m² + aspect」标定一致：
  W = 732.11 m, H = 798.60 m, 2.92180 pt/m（worldData 记的是 732.5 / 798.2）。
* 建筑用三种填充色：教学 #ed5607、宿舍 #590aea、服务 #365a6f，
  钟楼另有 #ff6600 一支。图例里的小色块（x>3500）要排除。
"""
import json
import math
import re
import sys

sys.path.insert(0, r"D:/ProgramData/work Buddy/spaces/2026_11_21_20-39-25/unnc-one-day/tools")

import pdf_fills as PF

PTY = 3018.9
RX0, RY1, PXM = 734.85, 2483.51, 2.92180
W, H = 732.11, 798.60

COLORS = {
    (0.93, 0.34, 0.03): "acad",   # 教学
    (0.35, 0.04, 0.92): "res",    # 宿舍
    (0.21, 0.35, 0.44): "svc",    # 服务
    (1.00, 0.40, 0.00): "acad",   # 钟楼等
}
LEGEND_X = 3400.0          # 图例区，排除

OUT = r"D:/ProgramData/work Buddy/spaces/2026_11_21_20-39-25/unnc-one-day/assets/polys_pdf.json"


def to_world(x, y):
    return ((x - RX0) / PXM - W / 2, (RY1 - y) / PXM - H / 2)


def area(p):
    a = 0.0
    for i in range(len(p)):
        x0, y0 = p[i]
        x1, y1 = p[(i + 1) % len(p)]
        a += x0 * y1 - x1 * y0
    return abs(a) / 2


def main():
    pdf = open(PF.PDF, "rb").read()
    ops = []
    for s in PF.streams(pdf):
        ops += PF.run(s)
    print("绘制操作 %d" % len(ops))

    seen = set()
    builds = []
    for col, subs, lw in ops:
        if col[0] == "S":
            continue
        key = tuple(round(c, 2) for c in col)
        kind = COLORS.get(key)
        if not kind:
            continue
        for p in subs:
            if len(p) < 4:
                continue
            xs = [q[0] for q in p]
            ys = [q[1] for q in p]
            if min(xs) > LEGEND_X:
                continue
            sig = (round(min(xs), 1), round(min(ys), 1), round(max(xs), 1), round(max(ys), 1), len(p))
            if sig in seen:
                continue
            seen.add(sig)
            if p[0] != p[-1]:
                p = p + [p[0]]
            builds.append({"kind": kind, "rgb": list(key), "pt": p})
    print("建筑填充 %d 块" % len(builds))

    out = []
    for b in builds:
        w = [to_world(x, y) for x, y in b["pt"]]
        # 去掉相邻重复点
        q = []
        for x, z in w:
            if not q or abs(x - q[-1][0]) > 0.02 or abs(z - q[-1][1]) > 0.02:
                q.append((x, z))
        if len(q) > 1 and abs(q[0][0] - q[-1][0]) < 0.02 and abs(q[0][1] - q[-1][1]) < 0.02:
            q.pop()
        if len(q) < 3:
            continue
        out.append({"k": b["kind"], "rgb": b["rgb"], "n": len(q),
                    "area": round(area(q), 1),
                    "p": [[round(x, 2), round(z, 2)] for x, z in q]})

    out.sort(key=lambda o: -o["area"])
    print("\n%-4s %-16s %8s  %s" % ("kind", "rgb", "面积m2", "点数"))
    for o in out:
        xs = [p[0] for p in o["p"]]
        zs = [p[1] for p in o["p"]]
        print("  %-4s %-16s %8.0f  %3d 点  x[%7.1f,%7.1f] z[%7.1f,%7.1f]" % (
            o["k"], str(tuple(round(c, 2) for c in o["rgb"])), o["area"], o["n"],
            min(xs), max(xs), min(zs), max(zs)))

    json.dump({"W": W, "H": H, "pxm": PXM, "polys": out}, open(OUT, "w", encoding="utf-8"),
              ensure_ascii=False, separators=(",", ":"))
    print("\n写出 %s   共 %d 块，面积合计 %.0f m2" % (OUT, len(out), sum(o["area"] for o in out)))


if __name__ == "__main__":
    main()
