"""从 20251016-campus-map.pdf 的矢量内容流里直接取「建筑填色区域」的路径坐标。

原图是纯矢量（无一张位图），所以不靠截图目测：
 1. 解压全部内容流，跑一个最小 PDF 图形状态机（q/Q/cm/rg/k/g/sc/scn + m/l/c/re/h + f/f*/B/B*/b/b*）；
 2. 记录每一次「填充」的路径（已乘 CTM）与其填充色；
 3. 按颜色聚类，找出建筑那一种橙色；
 4. 把该色的所有子路径做并集（相接/重叠即合并），取外环；
 5. 输出精确坐标 + 叠加原图的核对图。
"""
import json
import math
import re
import sys
import zlib

PDF = r"D:/ProgramData/work Buddy/spaces/2026_11_21_20-39-25/20251016-campus-map.pdf"
OUT_JSON = r"D:/ProgramData/work Buddy/spaces/2026_11_21_20-39-25/unnc-one-day/assets/fills_raw.json"


# ---------------------------------------------------------------- PDF 解析
def streams(pdf):
    """返回所有 FlateDecode 内容流的解码结果（按文件顺序）。"""
    out = []
    for m in re.finditer(rb"stream\r?\n", pdf):
        start = m.end()
        e = pdf.find(b"endstream", start)
        if e < 0:
            continue
        raw = pdf[start:e].rstrip(b"\r\n")
        try:
            out.append(zlib.decompress(raw))
        except Exception:
            pass
    return out


NUM = re.compile(rb"[+-]?(?:\d+\.?\d*|\.\d+)")
DELIM = b"()<>[]{}/%"


def tokens(buf):
    """极简 tokenizer：产出 (kind, value)，kind ∈ num/name/op/str。"""
    i, n = 0, len(buf)
    while i < n:
        c = buf[i:i + 1]
        if c in b" \t\r\n\f\x00":
            i += 1
            continue
        if c == b"%":
            j = buf.find(b"\n", i)
            i = n if j < 0 else j + 1
            continue
        if c == b"/":
            j = i + 1
            while j < n and buf[j:j + 1] not in b" \t\r\n\f()<>[]{}/%":
                j += 1
            yield ("name", buf[i + 1:j].decode("latin-1"))
            i = j
            continue
        if c == b"(":
            depth, j = 1, i + 1
            while j < n and depth:
                if buf[j:j + 1] == b"\\":
                    j += 2
                    continue
                if buf[j:j + 1] == b"(":
                    depth += 1
                elif buf[j:j + 1] == b")":
                    depth -= 1
                j += 1
            yield ("str", buf[i + 1:j - 1])
            i = j
            continue
        if c == b"<" and buf[i:i + 2] != b"<<":
            j = buf.find(b">", i)
            hexs = buf[i + 1:j].decode("latin-1").strip()
            if len(hexs) % 2:
                hexs = hexs[:-1]
            if re.fullmatch(r"[0-9A-Fa-f]*", hexs or "0"):
                yield ("str", bytes.fromhex(hexs) if hexs else b"")
                i = j + 1
                continue
            i += 1
            continue
        if c in b"[]{}":
            yield ("delim", c.decode())
            i += 1
            continue
        m = NUM.match(buf, i)
        if m:
            yield ("num", float(m.group()))
            i = m.end()
            continue
        j = i
        while j < n and buf[j:j + 1] not in b" \t\r\n\f()<>[]{}/%":
            j += 1
        if j == i:
            i += 1
            continue
        yield ("op", buf[i:j].decode("latin-1"))
        i = j


def mul(a, b):
    """3x2 矩阵乘法（PDF 行向量约定：p' = p · M）。"""
    return [
        a[0] * b[0] + a[1] * b[2], a[0] * b[1] + a[1] * b[3],
        a[2] * b[0] + a[3] * b[2], a[2] * b[1] + a[3] * b[3],
        a[4] * b[0] + a[5] * b[2] + b[4], a[4] * b[1] + a[5] * b[3] + b[5],
    ]


def apply(m, x, y):
    return (m[0] * x + m[2] * y + m[4], m[1] * x + m[3] * y + m[5])


def bez(p0, p1, p2, p3, t):
    u = 1 - t
    return (u * u * u * p0[0] + 3 * u * u * t * p1[0] + 3 * u * t * t * p2[0] + t * t * t * p3[0],
            u * u * u * p0[1] + 3 * u * u * t * p1[1] + 3 * u * t * t * p2[1] + t * t * t * p3[1])


def run(buf):
    """执行内容流，返回 [(fill_rgb, [subpath, ...]), ...]，坐标已乘 CTM。"""
    ctm = [1, 0, 0, 1, 0, 0]
    stack = []
    fill = (0, 0, 0)
    stroke = (0, 0, 0)
    lw = 1.0
    path = []           # 已完成子路径列表
    cur = []            # 当前子路径
    start = None
    last = None
    ops = []
    res = []
    for kind, val in tokens(buf):
        if kind == "num":
            ops.append(val)
            continue
        if kind == "name":
            ops.append(val)
            continue
        if kind != "op":
            ops.append(val)
            continue
        op = val
        a = ops
        if op == "q":
            stack.append((list(ctm), fill, stroke, lw))
        elif op == "Q":
            if stack:
                ctm, fill, stroke, lw = stack.pop()
                ctm = list(ctm)
        elif op == "w" and len(a) >= 1:
            lw = float(a[-1])
        elif op == "cm" and len(a) >= 6:
            ctm = mul([float(v) for v in a[-6:]], ctm)
        elif op in ("rg", "RG") and len(a) >= 3:
            tgt = fill if op == "rg" else stroke
            col = tuple(round(float(v), 4) for v in a[-3:])
            if op == "rg":
                fill = col
            else:
                stroke = col
        elif op in ("k", "K") and len(a) >= 4:
            c, m_, y, k = [float(v) for v in a[-4:]]
            col = (round((1 - c) * (1 - k), 4), round((1 - m_) * (1 - k), 4), round((1 - y) * (1 - k), 4))
            if op == "k":
                fill = col
            else:
                stroke = col
        elif op in ("g", "G") and len(a) >= 1:
            g = float(a[-1])
            col = (round(g, 4),) * 3
            if op == "g":
                fill = col
            else:
                stroke = col
        elif op in ("sc", "scn", "SC", "SCN") and len(a) >= 3:
            col = tuple(round(float(v), 4) for v in a[-3:])
            if op in ("sc", "scn"):
                fill = col
            else:
                stroke = col
        elif op == "m" and len(a) >= 2:
            if cur:
                path.append(cur)
            cur = [apply(ctm, float(a[-2]), float(a[-1]))]
            start = cur[0]
            last = cur[0]
        elif op == "l" and len(a) >= 2:
            p = apply(ctm, float(a[-2]), float(a[-1]))
            cur.append(p)
            last = p
        elif op in ("c", "v", "y") and len(a) >= 4:
            if op == "c":
                p1 = apply(ctm, float(a[-6]), float(a[-5]))
                p2 = apply(ctm, float(a[-4]), float(a[-3]))
                p3 = apply(ctm, float(a[-2]), float(a[-1]))
            elif op == "v":
                p1 = last
                p2 = apply(ctm, float(a[-4]), float(a[-3]))
                p3 = apply(ctm, float(a[-2]), float(a[-1]))
            else:
                p1 = apply(ctm, float(a[-4]), float(a[-3]))
                p3 = apply(ctm, float(a[-2]), float(a[-1]))
                p2 = p3
            p0 = last if last else p1
            for i in range(1, 9):
                cur.append(bez(p0, p1, p2, p3, i / 8.0))
            last = p3
        elif op == "re" and len(a) >= 4:
            x, y, w, h = [float(v) for v in a[-4:]]
            if cur:
                path.append(cur)
            cur = [apply(ctm, x, y), apply(ctm, x + w, y), apply(ctm, x + w, y + h), apply(ctm, x, y + h)]
            start = cur[0]
            last = cur[0]
        elif op == "h":
            if cur:
                cur.append(cur[0])
                last = cur[0]
        elif op in ("f", "F", "f*", "B", "B*", "b", "b*", "S", "s", "n"):
            if cur:
                path.append(cur)
                cur = []
            subs = [p for p in path if len(p) >= 3]
            def _n3(c):
                if len(c) >= 3:
                    return tuple(c[:3])
                if len(c) == 1:
                    return (c[0],) * 3
                return (0.0, 0.0, 0.0)
            fill3, stroke3 = _n3(fill), _n3(stroke)
            if subs:
                if op in ("f", "F", "f*"):
                    res.append((fill3, subs, 0.0))
                elif op in ("B", "B*", "b", "b*"):
                    res.append((fill3, subs, lw))
                    res.append((("S",) + stroke3, subs, lw))
                elif op in ("S", "s"):
                    res.append((("S",) + stroke3, subs, lw))
            path = []
            start = last = None
        else:
            pass
        ops = []
    return res


def main():
    pdf = open(PDF, "rb").read()
    ss = streams(pdf)
    print("内容流 %d 条，解码合计 %d 字节" % (len(ss), sum(len(s) for s in ss)))
    ops = []
    for s in ss:
        ops += run(s)
    nf = sum(1 for o in ops if o[0][0] != "S")
    ns = sum(1 for o in ops if o[0][0] == "S")
    print("绘制操作 %d 次（填充 %d，描边 %d）" % (len(ops), nf, ns))

    from collections import defaultdict
    agg = defaultdict(lambda: [0, 0, 0.0])
    for col, subs, lw in ops:
        key = ("描边", tuple(col[1:])) if col[0] == "S" else ("填充", tuple(col))
        e = agg[key]
        e[0] += 1
        for p in subs:
            e[1] += len(p)
            ar = 0.0
            for i in range(len(p) - 1):
                ar += p[i][0] * p[i + 1][1] - p[i + 1][0] * p[i][1]
            e[2] += abs(ar) / 2
    rows = sorted(agg.items(), key=lambda kv: -kv[1][2])
    print("\n按颜色汇总（前 20）：")
    for (kind, col), e in rows[:20]:
        print("  %s rgb(%5.3f,%5.3f,%5.3f) #%02x%02x%02x  次%4d 顶点%6d 面积%11.0f" % (
            kind, col[0], col[1], col[2],
            int(col[0] * 255), int(col[1] * 255), int(col[2] * 255), e[0], e[1], e[2]))

    json.dump([{"kind": k, "rgb": list(c), "n": e[0], "n_vert": e[1], "area": e[2]} for (k, c), e in rows],
              open(OUT_JSON, "w", encoding="utf-8"), indent=1)
    print("\n写出 %s" % OUT_JSON)


if __name__ == "__main__":
    main()
