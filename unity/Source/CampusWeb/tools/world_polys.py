# -*- coding: utf-8 -*-
"""把 PDF 提取的 34 块建筑外轮廓写成游戏 worldData 用的 polys。

高度 / 风格从旧 polys 就近继承（同一种建筑类型），找不到就按类型给默认值。
"""
import json
import math
import re

SRC = r"D:/ProgramData/work Buddy/spaces/2026_11_21_20-39-25/unnc-one-day/assets/polys_pdf2.json"
INDEX = r"D:/ProgramData/work Buddy/spaces/2026_11_21_20-39-25/unnc-one-day/index.html"
OUT = r"D:/ProgramData/work Buddy/spaces/2026_11_21_20-39-25/unnc-one-day/assets/polys_world.json"

# 旧数据里每种类型的典型高度（米），用于没有就近匹配时兜底
DEF_H = {"acad": 18.0, "res": 26.2, "svc": 11.0}
# 楼层高，用于小体量按面积估层数
FLOOR = 4.4


def centroid(p):
    a = cx = cy = 0.0
    n = len(p)
    for i in range(n):
        x0, y0 = p[i]
        x1, y1 = p[(i + 1) % n]
        cr = x0 * y1 - x1 * y0
        a += cr
        cx += (x0 + x1) * cr
        cy += (y0 + y1) * cr
    a /= 2
    return (cx / (6 * a), cy / (6 * a))


def area(p):
    a = 0.0
    for i in range(len(p)):
        x0, y0 = p[i]
        x1, y1 = p[(i + 1) % n]
        a += x0 * y1 - x1 * y0
    return abs(a) / 2


def main():
    src = json.load(open(SRC, encoding="utf-8"))
    new = src["polys"]

    html = open(INDEX, encoding="utf-8").read()
    old = json.loads(re.search(r'<script id="worldData" type="application/json">(.*?)</script>',
                               html, re.S).group(1))["polys"]
    old_c = [(centroid(p["p"]), p) for p in old]

    out = []
    for i, o in enumerate(new):
        c = centroid(o["p"])
        # 同类型里质心最近的旧楼，继承高度与风格
        best, bd = None, 1e9
        for oc, op in old_c:
            if op["k"] != o["k"]:
                continue
            d = math.hypot(oc[0] - c[0], oc[1] - c[1])
            if d < bd:
                best, bd = op, d
        h = DEF_H[o["k"]]
        s = None
        n = None
        if best is not None and bd < 45:
            h = best.get("h", h)
            s = best.get("s")
            n = best.get("n")
        else:
            # 没有近邻：按面积估层数，避免小棚子被拉成 26 m
            a = o["area"]
            floors = 2 if a < 900 else 3 if a < 2000 else 4 if a < 3500 else 5
            h = round(floors * FLOOR + 1.2, 1)
        rec = {"k": o["k"], "p": o["p"], "h": h}
        if n is not None:
            rec["n"] = n
        if s is not None:
            rec["s"] = s
        out.append(rec)
        print("#%2d %-4s %6.0fm2  h=%5.1f  继承自 %s (d=%.0f m)  s=%s n=%s" % (
            i, o["k"], o["area"], h, "旧楼" if bd < 45 else "无", bd, s, n))

    json.dump({"polys": out}, open(OUT, "w", encoding="utf-8"), ensure_ascii=False, separators=(",", ":"))
    print("\n写出 %s  %d 块" % (OUT, len(out)))


if __name__ == "__main__":
    main()
