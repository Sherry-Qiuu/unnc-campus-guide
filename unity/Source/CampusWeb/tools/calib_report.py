# -*- coding: utf-8 -*-
"""出一张校准核对图：参考描图 / 渲染俯视叠轮廓 / 差异图。

差异图配色：
  绿 = 轮廓与渲染重合      红 = 轮廓内没被盖住      蓝 = 盖到了轮廓外
"""
import json

import numpy as np
from PIL import Image, ImageDraw, ImageFont

HALF = 410.0
PLAN = 'assets/_plan.png'
SOLO = 'assets/_solo.png'
REF = '建筑外轮廓-描图.png'
WORLD = 'assets/world.json'
OUT = '建筑外轮廓-校准核对.png'


def to_px(wx, wz, W, H):
    asp = W / H
    return ((wx + HALF * asp) / (2 * HALF * asp) * W,
            (wz + HALF) / (2 * HALF) * H)


def font(sz):
    for f in ('msyh.ttc', 'simhei.ttf', 'simsun.ttc'):
        try:
            return ImageFont.truetype('C:/Windows/Fonts/' + f, sz)
        except Exception:
            continue
    return ImageFont.load_default()


def main():
    plan = Image.open(PLAN).convert('RGB')
    W, H = plan.size
    bld = np.asarray(Image.open(SOLO).convert('L')).astype(int) > 10

    w = json.load(open(WORLD, encoding='utf-8'))
    ref = Image.new('1', (W, H), 0)
    d = ImageDraw.Draw(ref)
    for p in w['polys']:
        d.polygon([to_px(x, z, W, H) for x, z in p['p']], fill=1)
    ref = np.asarray(ref, dtype=bool)

    # 差异图
    diff = np.zeros((H, W, 3), np.uint8)
    diff[:, :] = (16, 18, 20)
    both = ref & bld
    miss = ref & ~bld
    spill = bld & ~ref
    diff[both] = (58, 160, 92)
    diff[miss] = (214, 68, 62)
    diff[spill] = (64, 132, 220)
    dim = Image.fromarray(diff)

    # 叠轮廓的俯视图
    ov = plan.copy()
    d2 = ImageDraw.Draw(ov)
    for p in w['polys']:
        q = [to_px(x, z, W, H) for x, z in p['p']]
        d2.line(q + [q[0]], fill=(255, 0, 170), width=2)

    # 参考描图：按面板高度缩放后居中裁切，铺满整格（它自带标题，裁掉一点不影响）
    refimg = Image.open(REF).convert('RGB')
    refimg = refimg.crop((0, 80, refimg.width, refimg.height))   # 去掉它自带的标题
    k = H / refimg.height
    refimg = refimg.resize((max(W, int(refimg.width * k)), H), Image.LANCZOS)
    left = (refimg.width - W) // 2
    refimg = refimg.crop((left, 0, left + W, H))
    canvas = Image.new('RGB', (W * 3 + 40, H + 96), (247, 246, 243))
    canvas.paste(refimg, (0, 76))
    canvas.paste(ov, (W + 20, 76))
    canvas.paste(dim, (W * 2 + 40, 76))

    g = ImageDraw.Draw(canvas)
    f1, f2 = font(30), font(17)
    g.text((14, 14), '建筑外轮廓校准核对', font=f1, fill=(28, 30, 32))
    g.text((14, 50), '左：参考描图（PDF 矢量路径）    中：游戏正交俯视 + 轮廓线    右：差异（绿=重合 红=轮廓内未盖 蓝=超出轮廓）',
           font=f2, fill=(90, 92, 96))
    rows = json.load(open('assets/_audit.json', encoding='utf-8'))
    cov = np.median([r['cov'] for r in rows])
    sp = np.median([r['spill'] for r in rows])
    stat = '覆盖率中位 %.1f%%    外溢中位 %.1f%%    形心偏移中位 %.2f m' % (
        cov * 100, sp * 100, np.median([abs(r['dx']) + abs(r['dz']) for r in rows]) / 2)
    tw = g.textlength(stat, font=f2)
    g.text((W * 3 + 40 - tw, 22), stat, font=f2, fill=(58, 160, 92))
    canvas.save(OUT)
    print('写出', OUT, canvas.size)
    print('覆盖 %.3f  外溢 %.3f' % (cov, sp))


if __name__ == '__main__':
    main()
