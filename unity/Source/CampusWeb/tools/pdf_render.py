"""把 PDF 里所有填充按绘制顺序渲染成 PNG，用于确认「建筑填色」是哪一种颜色。"""
import sys

sys.path.insert(0, r"D:/ProgramData/work Buddy/spaces/2026_11_21_20-39-25/unnc-one-day/tools")
from PIL import Image, ImageDraw

import pdf_fills as PF

SC = 0.5          # px per pt
PW, PH = 4436.22, 3018.9


def main():
    pdf = open(PF.PDF, "rb").read()
    fills = []
    for s in PF.streams(pdf):
        fills += PF.run(s)
    print("fills", len(fills))

    img = Image.new("RGB", (int(PW * SC), int(PH * SC)), "white")
    d = ImageDraw.Draw(img)
    for col, subs in fills:
        rgb = tuple(int(max(0, min(1, c)) * 255) for c in col)
        for p in subs:
            q = [(x * SC, (PH - y) * SC) for x, y in p]
            if len(q) >= 3:
                d.polygon(q, fill=rgb)
    img.save(r"D:/ProgramData/work Buddy/spaces/2026_11_21_20-39-25/unnc-one-day/assets/_pdf_render.png")
    print("render", img.size)

    # 每个主要颜色单独一张掩膜
    from collections import Counter
    cnt = Counter()
    for col, subs in fills:
        cnt[col] += sum(abs(sum(p[i][0] * p[i + 1][1] - p[i + 1][0] * p[i][1]
                               for i in range(len(p) - 1))) / 2 for p in subs)
    for i, (col, ar) in enumerate(cnt.most_common(10)):
        m = Image.new("L", img.size, 0)
        dm = ImageDraw.Draw(m)
        for c2, subs in fills:
            if c2 != col:
                continue
            for p in subs:
                q = [(x * SC, (PH - y) * SC) for x, y in p]
                if len(q) >= 3:
                    dm.polygon(q, fill=255)
        m.save(r"D:/ProgramData/work Buddy/spaces/2026_11_21_20-39-25/unnc-one-day/assets/_mask_%d.png" % i)
        print("mask%d rgb(%.3f,%.3f,%.3f) area %.0f" % (i, col[0], col[1], col[2], ar))


if __name__ == "__main__":
    main()
