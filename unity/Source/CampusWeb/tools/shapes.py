# -*- coding: utf-8 -*-
"""Binary-mask helper: connected components -> simplified polygons.

No scipy / skimage here, so the contour is produced by walking the directed
pixel edges that separate inside from outside (inside always on the right),
which yields a closed crack-following loop for every ring.
"""
import numpy as np


def _runs(mask):
    """horizontal runs of True, row by row -> (y, x0, x1) with x1 exclusive"""
    h, w = mask.shape
    pad = np.zeros((h, w + 2), np.int8)
    pad[:, 1:-1] = mask.astype(np.int8)
    d = np.diff(pad, axis=1)
    out = []
    for y in range(h):
        row = d[y]
        if not row.any():
            continue
        st = np.flatnonzero(row == 1)
        en = np.flatnonzero(row == -1)
        out.extend((y, int(a), int(b)) for a, b in zip(st, en))
    return out


class _DSU:
    def __init__(self, n):
        self.p = list(range(n))

    def find(self, a):
        p = self.p
        while p[a] != a:
            p[a] = p[p[a]]
            a = p[a]
        return a

    def union(self, a, b):
        ra, rb = self.find(a), self.find(b)
        if ra != rb:
            self.p[rb] = ra


def components(mask):
    """group runs into connected components (4-connectivity)"""
    runs = _runs(mask)
    if not runs:
        return []
    dsu = _DSU(len(runs))
    by_row = {}
    for i, (y, x0, x1) in enumerate(runs):
        by_row.setdefault(y, []).append(i)
    for y, idxs in by_row.items():
        prev = by_row.get(y - 1)
        if not prev:
            continue
        j = 0
        for i in idxs:
            _, a0, a1 = runs[i]
            while j < len(prev) and runs[prev[j]][2] <= a0:
                j += 1
            k = j
            while k < len(prev) and runs[prev[k]][1] < a1:
                dsu.union(i, prev[k])
                k += 1
    groups = {}
    for i in range(len(runs)):
        groups.setdefault(dsu.find(i), []).append(runs[i])
    return list(groups.values())


def _edges(mask, y0, x0):
    """directed pixel edges with the inside on the right; coords are local"""
    h, w = mask.shape
    m = np.zeros((h + 2, w + 2), bool)
    m[1:-1, 1:-1] = mask
    out = []
    ys, xs = np.nonzero(mask)
    for y, x in zip(ys.tolist(), xs.tolist()):
        if not m[y, x + 1]:                       # above (pad index +1)
            out.append(((x, y), (x + 1, y)))
        if not m[y + 2, x + 1]:                   # below
            out.append(((x + 1, y + 1), (x, y + 1)))
        if not m[y + 1, x]:                       # left
            out.append(((x, y + 1), (x, y)))
        if not m[y + 1, x + 2]:                   # right
            out.append(((x + 1, y), (x + 1, y + 1)))
    return out


def _loops(mask):
    edges = _edges(mask, 0, 0)
    if not edges:
        return []
    nxt = {}
    for a, b in edges:
        nxt.setdefault(a, []).append(b)
    used = set()
    loops = []
    for a, b in edges:
        if (a, b) in used:
            continue
        loop = [a]
        cur, nxtp = a, b
        used.add((a, b))
        guard = 0
        while nxtp != a and guard < 400000:
            loop.append(nxtp)
            cands = nxt.get(nxtp, [])
            step = None
            for c in cands:
                if (nxtp, c) not in used:
                    step = c
                    break
            if step is None:
                break
            used.add((nxtp, step))
            cur, nxtp = nxtp, step
            guard += 1
        if len(loop) >= 4:
            loops.append(loop)
    return loops


def _area(loop):
    s = 0.0
    for i in range(len(loop)):
        x1, y1 = loop[i]
        x2, y2 = loop[(i + 1) % len(loop)]
        s += x1 * y2 - x2 * y1
    return s / 2.0


def _rdp(pts, eps):
    if len(pts) < 3:
        return pts
    # iterative Douglas-Peucker
    keep = np.zeros(len(pts), bool)
    keep[0] = keep[-1] = True
    stack = [(0, len(pts) - 1)]
    arr = np.asarray(pts, float)
    while stack:
        i, j = stack.pop()
        if j <= i + 1:
            continue
        a, b = arr[i], arr[j]
        ab = b - a
        L = np.hypot(*ab)
        seg = arr[i + 1:j]
        if L < 1e-9:
            d = np.hypot(seg[:, 0] - a[0], seg[:, 1] - a[1])
        else:
            d = np.abs(ab[0] * (seg[:, 1] - a[1]) - ab[1] * (seg[:, 0] - a[0])) / L
        k = int(np.argmax(d))
        if d[k] > eps:
            m = i + 1 + k
            keep[m] = True
            stack.append((i, m))
            stack.append((m, j))
    return [pts[i] for i in np.flatnonzero(keep)]


def _pt_in(px, py, loop):
    inside = False
    n = len(loop)
    for i in range(n):
        x1, y1 = loop[i]
        x2, y2 = loop[(i + 1) % n]
        if (y1 > py) != (y2 > py):
            xin = x1 + (py - y1) * (x2 - x1) / (y2 - y1)
            if xin > px:
                inside = not inside
    return inside


def rings(mask, min_area_px=40, eps=1.6):
    """mask -> every ring of every component, holes flagged by nesting depth.

    Returns [{'pts': [[x,y]...], 'area': abs px, 'depth': 0 outer / 1 hole}]
    """
    out = []
    for runs in components(mask):
        ys = [r[0] for r in runs]
        y0, y1 = min(ys), max(ys) + 1
        x0 = min(r[1] for r in runs)
        x1 = max(r[2] for r in runs)
        if (x1 - x0) < 2 or (y1 - y0) < 2:
            continue
        sub = np.zeros((y1 - y0, x1 - x0), bool)
        for y, a, b in runs:
            sub[y - y0, a - x0:b - x0] = True
        if sub.sum() < min_area_px:
            continue
        loops = []
        for loop in _loops(sub):
            if abs(_area(loop)) < min_area_px:
                continue
            loops.append((abs(_area(loop)), loop))
        if not loops:
            continue
        loops.sort(key=lambda t: -t[0])
        rings_here = [l for _, l in loops]
        for i, (a, loop) in enumerate(loops):
            # how many bigger rings contain this one -> depth parity
            sp = loop[0]
            depth = sum(1 for j, (_, o) in enumerate(loops) if j != i and _pt_in(sp[0], sp[1], o))
            pts = [(x + x0, y + y0) for x, y in loop]
            pts = _rdp(pts, eps)
            if len(pts) < 3:
                continue
            out.append({"pts": pts, "area": float(a), "depth": depth % 2})
    return out


def footprints(mask, min_area_px, eps=1.6, min_ring_px=40, min_side_px=8):
    """mask -> list of dicts {pts:[[x,y],...], area:px, bbox:(x0,y0,x1,y1)}"""
    out = []
    for runs in components(mask):
        ys = [r[0] for r in runs]
        y0, y1 = min(ys), max(ys) + 1
        x0 = min(r[1] for r in runs)
        x1 = max(r[2] for r in runs)
        if (x1 - x0) < min_side_px or (y1 - y0) < min_side_px:
            continue
        sub = np.zeros((y1 - y0, x1 - x0), bool)
        for y, a, b in runs:
            sub[y - y0, a - x0:b - x0] = True
        if sub.sum() < min_area_px:
            continue
        best = None
        for loop in _loops(sub):
            a = _area(loop)
            if abs(a) < min_ring_px:
                continue
            if best is None or abs(a) > abs(best[0]):
                best = (a, loop)
        if best is None:
            continue
        a, loop = best
        pts = [(x + x0, y + y0) for x, y in loop]
        pts = _rdp(pts, eps)
        if len(pts) < 3:
            continue
        out.append({"pts": pts, "area": float(sub.sum()),
                    "bbox": (x0, y0, x1, y1)})
    return out
