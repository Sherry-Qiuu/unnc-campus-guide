# -*- coding: utf-8 -*-
"""正交俯视剪影 vs PDF 轮廓：逐栋量覆盖率、外溢和形心偏移。

为了不被相邻楼污染、也为了速度，全部在每栋楼的包围盒窗口里做：
  · 覆盖率 = |多边形 ∩ 渲染| / |多边形|
  · 外溢   = |渲染 ∩ 非任何多边形 ∩ 本楼外扩 8px| / |多边形|
  · 形心偏移只用「本楼外扩 6px 内、且不在别的多边形里」的渲染像素
"""
import json

import numpy as np
from PIL import Image, ImageDraw, ImageFilter

HALF = 410.0
SOLO = 'assets/_solo.png'
WORLD = 'assets/world.json'
PAD = 14


def to_px(wx, wz, W, H):
    asp = W / H
    return ((wx + HALF * asp) / (2 * HALF * asp) * W,
            (wz + HALF) / (2 * HALF) * H)


def dilate(mask, r):
    im = Image.fromarray((mask * 255).astype(np.uint8)).filter(ImageFilter.MaxFilter(2 * r + 1))
    return np.asarray(im) > 0


def main():
    im = Image.open(SOLO).convert('L')
    W, H = im.size
    bld = np.asarray(im).astype(int) > 10
    mpp = 2 * HALF / H

    w = json.load(open(WORLD, encoding='utf-8'))
    polys = [p['p'] for p in w['polys']]
    allpx = [[to_px(x, z, W, H) for x, z in p] for p in polys]

    allimg = Image.new('1', (W, H), 0)
    d0 = ImageDraw.Draw(allimg)
    for q in allpx:
        d0.polygon(q, fill=1)
    allpoly = np.asarray(allimg, dtype=bool)

    rows = []
    for i, poly in enumerate(polys):
        q = allpx[i]
        xs = [a for a, _ in q]
        ys = [b for _, b in q]
        x0 = max(0, int(min(xs)) - PAD)
        x1 = min(W, int(max(xs)) + PAD + 1)
        y0 = max(0, int(min(ys)) - PAD)
        y1 = min(H, int(max(ys)) + PAD + 1)
        own = Image.new('1', (x1 - x0, y1 - y0), 0)
        ImageDraw.Draw(own).polygon([(a - x0, b - y0) for a, b in q], fill=1)
        own = np.asarray(own, dtype=bool)
        area = own.sum()
        if area == 0:
            continue
        sb = bld[y0:y1, x0:x1]
        sa = allpoly[y0:y1, x0:x1]
        cov = (own & sb).sum() / area
        ring = dilate(own, 8) & ~sa
        spill = (sb & ring).sum() / area
        near = dilate(own, 6)
        mine = sb & near & ~(sa & ~own)
        if mine.sum() > 30:
            my, mx = np.nonzero(mine)
            ry, rx = np.nonzero(own)
            dx = (mx.mean() - rx.mean()) * mpp
            dz = (my.mean() - ry.mean()) * mpp
        else:
            dx = dz = float('nan')
        rows.append({'i': i + 1, 'k': w['polys'][i]['k'], 's': w['polys'][i].get('s'),
                     'nv': len(poly), 'cov': round(float(cov), 3),
                     'spill': round(float(spill), 3),
                     'dx': round(float(dx), 2), 'dz': round(float(dz), 2),
                     'area': round(float(area) * mpp * mpp)})

    rows.sort(key=lambda r: r['cov'] + r['spill'])
    print('  #  k      s         nv    area_m2  cover  spill   dx(m)   dz(m)')
    for r in rows:
        print(' %2d  %-6s %-9s %3d %7d  %6.3f %6.3f  %+6.2f  %+6.2f' % (
            r['i'], r['k'], r['s'] or '-', r['nv'], r['area'], r['cov'], r['spill'], r['dx'], r['dz']))
    print()
    print('cover 中位 %.3f 最小 %.3f' % (np.median([r['cov'] for r in rows]), min(r['cov'] for r in rows)))
    print('spill 中位 %.3f 最大 %.3f' % (np.median([r['spill'] for r in rows]), max(r['spill'] for r in rows)))
    bad = [r['i'] for r in rows if r['cov'] < 0.93 or r['spill'] > 0.06]
    print('需要修的 %d 栋：%s' % (len(bad), sorted(bad)))
    json.dump(rows, open('assets/_audit.json', 'w', encoding='utf-8'), ensure_ascii=False, indent=1)


if __name__ == '__main__':
    main()
