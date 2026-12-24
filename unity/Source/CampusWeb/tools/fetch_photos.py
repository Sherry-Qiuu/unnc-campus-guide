# -*- coding: utf-8 -*-
"""
从 cn.bing.com 图片搜索按主题抓取宁波诺丁汉大学的实景照片，
按「够大、够清晰、不重复、不是素材站水印图」过滤后存进 assets/ref/。

用法：D:/python/python.exe tools/fetch_photos.py [目标张数]
"""
import io, os, re, sys, csv, html, json, hashlib, threading, time
import urllib.request, urllib.parse, urllib.error
from concurrent.futures import ThreadPoolExecutor

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "assets", "ref")
os.makedirs(OUT, exist_ok=True)

UA = ("Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 "
      "(KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36")

# 主题 -> 搜索词列表。宁诺的钟楼是英国 Trent Building 的复刻，
# 光搜「诺丁汉大学」会把英国本部和别的学校一起搜进来，所以词必须带「宁波」。
TOPICS = [
    ("campus",   ["宁波诺丁汉大学 校园", "宁波诺丁汉大学 航拍", "宁波诺丁汉大学 校园全貌",
                  "宁波诺丁汉大学 鸟瞰", "宁波诺丁汉大学 校园环境"]),
    ("tower",    ["宁波诺丁汉大学 钟楼", "宁波诺丁汉大学 钟楼 广场", "宁波诺丁汉大学 Trent"]),
    ("library",  ["宁波诺丁汉大学 图书馆", "宁波诺丁汉大学 图书馆 内部",
                  "宁波诺丁汉大学 图书馆 外观", "宁波诺丁汉大学 学习资源中心"]),
    ("teach",    ["宁波诺丁汉大学 教学楼", "宁波诺丁汉大学 理工楼",
                  "宁波诺丁汉大学 教室", "宁波诺丁汉大学 新教学楼",
                  "宁波诺丁汉大学 教学楼 走廊"]),
    ("lab",      ["宁波诺丁汉大学 实验室", "宁波诺丁汉大学 工程实验室",
                  "宁波诺丁汉大学 实验设备"]),
    ("dorm",     ["宁波诺丁汉大学 宿舍楼", "宁波诺丁汉大学 学生公寓",
                  "宁波诺丁汉大学 宿舍区", "宁波诺丁汉大学 20号楼"]),
    ("street",   ["宁波诺丁汉大学 商业街", "宁波诺丁汉大学 学生生活区",
                  "宁波诺丁汉大学 商业街 店铺", "宁波诺丁汉大学 校园街景"]),
    ("canteen",  ["宁波诺丁汉大学 食堂", "宁波诺丁汉大学 餐厅",
                  "宁波诺丁汉大学 食堂 内景", "宁波诺丁汉大学 一食堂"]),
    ("track",    ["宁波诺丁汉大学 田径场", "宁波诺丁汉大学 操场", "宁波诺丁汉大学 运动会"]),
    ("gym",      ["宁波诺丁汉大学 体育馆", "宁波诺丁汉大学 篮球场",
                  "宁波诺丁汉大学 体育中心", "宁波诺丁汉大学 网球场",
                  "宁波诺丁汉大学 壁球"]),
    ("lake",     ["宁波诺丁汉大学 河", "宁波诺丁汉大学 湖", "宁波诺丁汉大学 桥",
                  "宁波诺丁汉大学 湖畔", "宁波诺丁汉大学 湿地"]),
    ("gate",     ["宁波诺丁汉大学 校门", "宁波诺丁汉大学 大门", "宁波诺丁汉大学 一号门"]),
    ("night",    ["宁波诺丁汉大学 夜景", "宁波诺丁汉大学 夜晚", "宁波诺丁汉大学 灯光"]),
    ("student",  ["宁波诺丁汉大学 学生", "宁波诺丁汉大学 毕业典礼",
                  "宁波诺丁汉大学 社团", "宁波诺丁汉大学 课堂"]),
    ("season",   ["宁波诺丁汉大学 雪", "宁波诺丁汉大学 春天", "宁波诺丁汉大学 秋天"]),
    ("en",       ["University of Nottingham Ningbo China campus",
                  "UNNC campus Ningbo China"]),
]

# 一定要能对上宁诺的身份，否则宁可信其无 —— 英国本部、别的高校都长得像
GOOD_KW = ("宁波", "宁诺", "Ningbo", "ningbo", "UNNC", "nottingham.edu.cn")
# 明确是别的学校 / 别的校区
BAD_KW = ("英国", "诺丁汉特伦特", "Nottingham Trent", "nottingham.ac.uk",
          "University Park", "Jubilee Campus", "Sutton Bonington", "马来西亚")

# 素材站/图库：基本都带水印或者不是真实现场，直接丢
BAD_HOST = ("699pic", "58pic", "zcool", "veer", "gettyimages", "shutterstock",
            "alamy", "dreamstime", "123rf", "photophoto", "tukuppt",
            "pngtree", "lovepik", "51miz", "ooopic", "bigstock", "istockphoto",
            "adobe.com", "freepik", "cri.cn/water", "duitang.com")

MIN_W, MIN_H = 780, 480
MAX_W = 1800          # 存下来最宽 1800，够当参考又不至于把仓库撑爆


def get(url, referer=None, timeout=25):
    req = urllib.request.Request(url, headers={
        "User-Agent": UA,
        "Accept": "text/html,application/xhtml+xml,image/avif,image/webp,*/*;q=0.8",
        "Accept-Language": "zh-CN,zh;q=0.9,en;q=0.8",
        **({"Referer": referer} if referer else {}),
    })
    with urllib.request.urlopen(req, timeout=timeout) as r:
        return r.read()


def search(q, first):
    url = ("https://cn.bing.com/images/async?q=" + urllib.parse.quote(q) +
           "&first=%d&count=35&mmasync=1&qft=+filterui:imagesize-large" % first)
    try:
        raw = get(url)
    except Exception as e:
        print("  search fail", q, first, e)
        return []
    txt = html.unescape(raw.decode("utf-8", "replace"))
    out = []
    for b in txt.split('class="iusc"')[1:]:
        m = re.search(r'"purl":"(.*?)","murl":"(.*?)","turl":"(.*?)"', b)
        if m:
            purl, murl, turl = m.group(1), m.group(2), m.group(3)
        else:
            m2 = re.search(r'"murl":"(.*?)"', b)
            if not m2:
                continue
            purl, murl, turl = "", m2.group(1), ""
        t = re.search(r'"t":"(.*?)"', b)
        out.append({"murl": murl, "turl": turl, "t": (t.group(1) if t else ""),
                    "purl": purl, "q": q})
    return out


def ahash(img):
    im = img.convert("L").resize((12, 12))
    px = list(im.getdata())
    avg = sum(px) / len(px)
    bits = 0
    for i, p in enumerate(px):
        if p > avg:
            bits |= 1 << i
    return bits


def hamming(a, b):
    return bin(a ^ b).count("1")


lock = threading.Lock()
seen_hash, seen_ah = [], []
BLOCKED = []
_bp = os.path.join(OUT, "_blocked_ah.json")
if os.path.exists(_bp):
    try:
        BLOCKED = json.load(io.open(_bp, encoding="utf-8"))
    except Exception:
        BLOCKED = []
stats = {"ok": 0, "skip_small": 0, "fail": 0, "dup": 0, "bad": 0, "offtopic": 0}


TARGET = 100
NEED = 100


def try_one(item, prefix, idx):
    from PIL import Image
    with lock:
        if stats["ok"] >= NEED:        # 够了就收手，后面的候选直接放弃
            return None
    u = item["murl"]
    if not u.startswith("http") or any(b in u.lower() for b in BAD_HOST):
        with lock: stats["bad"] += 1
        return None
    blob = (item.get("t", "") + " " + u + " " + item.get("purl", ""))
    if any(k in blob for k in BAD_KW) or not any(k in blob for k in GOOD_KW):
        with lock: stats["offtopic"] += 1
        return None
    try:
        raw = get(u, referer="https://cn.bing.com/")
    except Exception:
        try:
            if not item["turl"]:
                raise
            raw = get(item["turl"], referer="https://cn.bing.com/")
        except Exception:
            with lock: stats["fail"] += 1
            return None
    h = hashlib.md5(raw).hexdigest()
    with lock:
        if h in seen_hash:
            stats["dup"] += 1
            return None
        seen_hash.append(h)
    try:
        im = Image.open(io.BytesIO(raw))
        im.load()
        w, hh = im.size
    except Exception:
        with lock: stats["bad"] += 1
        return None
    if w < MIN_W or hh < MIN_H:
        with lock: stats["skip_small"] += 1
        return None
    ar = w / hh
    if ar < 0.55 or ar > 2.6:
        with lock: stats["bad"] += 1
        return None
    a = ahash(im)
    if any(hamming(a, b) <= 2 for b in BLOCKED):
        with lock: stats["dup"] += 1
        return None
    with lock:
        for b in seen_ah:
            if hamming(a, b) <= 2:       # 同一张图的不同尺寸 / 近似重复
                stats["dup"] += 1
                return None
        seen_ah.append(a)
    # 统一转成 JPEG，太宽的等比缩到 1800
    im = im.convert("RGB")
    if im.width > MAX_W:
        im = im.resize((MAX_W, round(im.height * MAX_W / im.width)), Image.LANCZOS)
    name = "%s_%02d.jpg" % (prefix, idx)
    p = os.path.join(OUT, name)
    im.save(p, "JPEG", quality=88, optimize=True, progressive=True)
    with lock:
        stats["ok"] += 1
    return {"file": name, "topic": prefix, "w": im.width, "h": im.height,
            "bytes": os.path.getsize(p), "title": item["t"][:90], "url": u}


def do_search(jobs):
    print("搜集候选…")
    cand = []
    for prefix, q, first in jobs:
        res = search(q, first)
        if res:
            print("  %-8s %-30s first=%-4d +%d" % (prefix, q, first, len(res)))
        for r in res:
            r["prefix"] = prefix
        cand.extend(res)
        time.sleep(0.25)
    print("候选合计 %d" % len(cand))
    json.dump(cand, io.open(os.path.join(OUT, "_cand.json"), "w", encoding="utf-8"))
    return cand


def main():
    global TARGET
    target = int(sys.argv[1]) if len(sys.argv) > 1 else 100
    TARGET = target
    jobs = []
    for prefix, queries in TOPICS:
        for q in queries:
            for first in (1, 36, 71, 106, 141):
                jobs.append((prefix, q, first))

    cache = os.path.join(OUT, "_cand.json")
    if os.path.exists(cache):
        cand = json.load(io.open(cache, encoding="utf-8"))
        print("候选缓存 %d 条" % len(cand))
    else:
        cand = do_search(jobs)

    # 按主题轮转，保证每个主题都有份，而不是前几个词把名额吃光
    by = {}
    for c in cand:
        by.setdefault(c["prefix"], []).append(c)
    order, k = [], 0
    while len(order) < len(cand):
        for p in by:
            if k < len(by[p]):
                order.append(by[p][k])
        k += 1
        if k > 400:
            break

    print("下载并过滤…")
    # 增量：已经有图就接着编号，不覆盖
    have = [f for f in os.listdir(OUT) if f.lower().endswith(".jpg")]
    idx = {}
    for f in have:
        pre = f.rsplit("_", 1)[0]
        try:
            n = int(f.rsplit("_", 1)[1].split(".")[0])
        except Exception:
            continue
        idx[pre] = max(idx.get(pre, 0), n)
    global NEED
    NEED = max(0, target - len(have))
    print("已有 %d 张，本轮还需 %d" % (len(have), NEED))
    if NEED == 0:
        return
    rows = []
    for c in order:
        idx[c["prefix"]] = idx.get(c["prefix"], 0) + 1
        c["_i"] = idx[c["prefix"]]
    with ThreadPoolExecutor(max_workers=12) as ex:
        for r in ex.map(lambda c: try_one(c, c["prefix"], c["_i"]), order[:2200]):
            if r:
                rows.append(r)
    print("结果", stats, "共", len(rows))
    rows = rows[:target]

    with io.open(os.path.join(OUT, "manifest.csv"), "w", encoding="utf-8-sig", newline="") as fp:
        w = csv.DictWriter(fp, fieldnames=["file", "topic", "w", "h", "bytes", "title", "url"])
        w.writeheader()
        w.writerows(rows)
    tot = sum(r["bytes"] for r in rows)
    print("落盘 %d 张，%.1f MB -> assets/ref/" % (len(rows), tot / 1048576))


if __name__ == "__main__":
    main()
