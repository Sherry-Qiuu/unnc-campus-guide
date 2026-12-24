# -*- coding: utf-8 -*-
"""Assemble a single self-contained index.html from the template + assets."""
import base64
import io
import json
import os
import re

from PIL import Image

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
ASSETS = os.path.join(ROOT, "assets")
SRC = os.path.join(ROOT, "src", "game.template.html")
OUT = os.path.join(ROOT, "index.html")

GROUND_W = 3200
GROUND_Q = 74
PHOTO_W = 500
PHOTO_Q = 66

# key, 中文名, 英文名, 说明 —— 全部是校园实景照片（Wikimedia Commons, CC BY-SA）
PHOTO_META = [
    ("trent_lake", "钟楼", "Trent Building", "隔着 Nottingham Lake 看行政楼，宁诺最经典的一张打卡照。", 1),
    ("trent_front", "钟楼正门", "Trent Building · Entrance", "门廊六根石柱，塔顶是风向标。塔顶与钟面细节参照项目内实景照片。", 1),
    ("trent_side", "钟楼侧影", "Trent Building · Side", "条石立面、深色窗带，四层通长的水平线条。", 1),
    ("library", "李达三叶耀珍伉俪李本俊图书馆", "Li Dak Sum Yip Yio Chin Kenneth Li Library", "近 24000 平方米，圆形石柱撑起整片入口雨棚。", 6),
    ("pmb", "理工楼", "Sir Peter Mansfield Building", "整面玻璃幕墙，晚上实验室的灯一层层亮着。", 2),
    ("yangfujia", "杨福家楼", "YANG Fujia Building", "以创校校长命名，理工科的主教学楼之一。", 3),
    ("auditorium", "思源报告厅", "Siyuan Auditorium", "开学典礼和讲座都在这里，门口永远有人在发传单。", 4),
    ("portland", "学生服务楼", "Portland Building", "学生事务、证明、卡务，一栋楼解决。", 5),
    ("ieb", "国际创新创业大楼", "Innovation & Enterprise Building", "白色横向线条，创业团队和孵化器在里面。", 30),
    ("nicc", "国际会议中心", "New International Conference Centre", "灰色清水混凝土，开会和论坛的场地。", 26),
    ("new_audi", "新报告厅", "D.H. Lawrence Auditorium", "D.H. 劳伦斯是诺丁汉走出来的作家。", 25),
    ("canteen", "学生餐厅", "Student Canteen", "中午十二点，这里排队能排到门口。", 8),
    ("res23", "23 号宿舍", "Residence 23", "十几层的高层宿舍，晚上整片窗户都亮着。", 23),
    ("saic", "学生活动中心", "Student Activity & Innovation Centre", "社团、排练、活动摊位，最吵的一栋楼。", 0),
    ("music", "音乐广场", "Music Plaza", "黑白格铺地，晚会和路演都在这块空地上。", 0),
    ("garden", "中国园", "Chinese Garden", "一个月亮门，穿过墙就是另一个安静的世界。", 0),
    ("ducks", "诺丁鸭", "Notting-Ducks", "校园里横着走的鸭子和鹅，没人敢赶。", 0),
    ("playground", "田径场", "Athletics Track", "红色塑胶跑道，晚上灯全开的时候最好看。", 0),
    ("cset", "可持续能源中心", "CSET", "一栋斜切的玻璃盒子，门口立着风机。", 0),
    ("night", "一号门夜景", "Gate 1 at Night", "校名墙亮起来的时候，晚自习刚结束。", 0),
]


def b64(path):
    with open(path, "rb") as f:
        return base64.b64encode(f.read()).decode("ascii")


def data_url(path, mime):
    return "data:%s;base64,%s" % (mime, b64(path))


def main():
    # ---- 地面：压成 JPEG，尺寸保持在 4096 让路面纹理清晰
    g = Image.open(os.path.join(ASSETS, "ground.png")).convert("RGB")
    if g.width > GROUND_W:
        g = g.resize((GROUND_W, round(g.height * GROUND_W / g.width)), Image.LANCZOS)
    gp = os.path.join(ASSETS, "ground.jpg")
    g.save(gp, quality=GROUND_Q, optimize=True, progressive=True)

    # ---- 铺装掩膜：两张都从 paved_clean.png 派生（园圃草坪已在 garden_lawn.py 里清零；
    #      以前从 raw paved.png 派生，把 38 号园圃里的灰线当成了铺装，草坪就花了）
    pv = Image.open(os.path.join(ASSETS, "paved_clean.png")).convert("L")

    # 运行时判断脚下是路面/桥面，2 px/m 够用
    sm = pv.resize((int(round(732.5 * 2)), int(round(798.2 * 2))), Image.BILINEAR)
    pvp = os.path.join(ASSETS, "paved_small.png")
    sm.point(lambda v: 255 if v > 120 else 0).convert("1").save(pvp, optimize=True)

    # 给地面着色器用：3 px/m 足够，再高就是浪费显存
    pm = pv
    if pm.width > 2100:
        pm = pm.resize((2100, round(pm.height * 2100 / pm.width)), Image.LANCZOS)
    pmp = os.path.join(ASSETS, "paved_mask.png")
    pm.point(lambda v: 255 if v > 110 else 0).save(pmp, optimize=True)

    # ---- 水面 alpha
    w = Image.open(os.path.join(ASSETS, "water.png")).convert("L").resize((1024, 1116), Image.LANCZOS)
    wp = os.path.join(ASSETS, "water_small.png")
    w.save(wp, optimize=True)

    world = json.load(io.open(os.path.join(ASSETS, "world.json"), encoding="utf-8"))

    # ---- 官方校园地图（矢量版）：裁到与 world 完全相同的地理范围，用作游戏内地图底图
    page_src = os.path.join(ROOT, "_work", "tmp", "campus-map", "page-0001.png")
    mp = os.path.join(ASSETS, "map.jpg")
    if os.path.exists(page_src):
        page = Image.open(page_src).convert("RGB")
        cal = world["cal"]
        k = cal["work"]
        cw = round(cal["bx0"] + 0)  # placeholder, replaced below
        x0 = cal["bx0"] * k
        y0 = cal["by0"] * k
        # world 的 bbox 宽度由 campus 面积标定推出，这里用像素比例反推
        # cw/ch 在 world.json 里没有直接存，用 ground.png 的宽高比换算
        gw, gh = g.size
        cw_px = gw * 0 + 0
        # bx1/by1 由 campus 实际栅格尺寸决定：用 ground 的宽高比 + pxm 反算
        pxm = world["pxm"]
        bw = world["w"] * pxm
        bh = world["h"] * pxm
        x1 = round(x0 + bw * k)
        y1 = round(y0 + bh * k)
        crop = page.crop((int(x0), int(y0), int(x1), int(y1)))
        if crop.width > 1100:
            crop = crop.resize((1100, round(crop.height * 1100 / crop.width)), Image.LANCZOS)
        crop.save(mp, quality=76, optimize=True, progressive=True)
        print("  map.jpg %.0f kB %s" % (os.path.getsize(mp) / 1024, crop.size))

    # ---- 实景照片
    src_dir = os.path.join(ASSETS, "photos")
    photos, meta = {}, []
    total = 0
    for key, zh, en, note, mark in PHOTO_META:
        fp = os.path.join(src_dir, key + ".jpg")
        if not os.path.exists(fp):
            continue
        im = Image.open(fp).convert("RGB")
        if im.width > PHOTO_W:
            im = im.resize((PHOTO_W, round(im.height * PHOTO_W / im.width)), Image.LANCZOS)
        out = os.path.join(src_dir, key + "_s.jpg")
        im.save(out, quality=PHOTO_Q, optimize=True, progressive=True)
        total += os.path.getsize(out)
        photos[key] = data_url(out, "image/jpeg")
        meta.append({"k": key, "zh": zh, "en": en, "note": note, "m": mark})

    # three.js 直接内嵌进来 —— 交付的是单文件，断网也能开，截图/离线预览都不依赖 CDN
    tpl = io.open(SRC, encoding="utf-8").read()
    refinement = os.path.join(ROOT, "src", "photo-refinement.js")
    tpl = tpl.replace("/*__PHOTO_REFINEMENT__*/",
                      io.open(refinement, encoding="utf-8").read())
    three_p = os.path.join(ROOT, "assets", "three.min.js")
    if os.path.exists(three_p):
        three_js = io.open(three_p, encoding="utf-8").read()
        tpl = tpl.replace(
            '<script src="https://cdn.jsdelivr.net/npm/three@0.157.0/build/three.min.js"></script>',
            "<script>" + three_js + "</script>")
        print("three.min.js inlined  %.0f kB" % (len(three_js) / 1024))
    else:
        print("WARNING: assets/three.min.js missing, keep CDN tag")

    html = (tpl
            .replace("/*__WORLD__*/", json.dumps(world, ensure_ascii=False, separators=(",", ":")))
            .replace("/*__GROUND__*/", data_url(gp, "image/jpeg"))
            .replace("/*__WATER__*/", data_url(wp, "image/png"))
            .replace("/*__PAVED__*/", data_url(pvp, "image/png"))
            .replace("/*__PMASK__*/", data_url(pmp, "image/png"))
            .replace("/*__MAP__*/", data_url(mp, "image/jpeg") if os.path.exists(mp) else "")
            .replace("/*__PHOTOS__*/", json.dumps(photos, ensure_ascii=False))
            .replace("/*__PHOTOMETA__*/", json.dumps(meta, ensure_ascii=False, separators=(",", ":"))))

    io.open(OUT, "w", encoding="utf-8").write(html)
    print("index.html  %.2f MB" % (len(html.encode("utf-8")) / 1048576))
    print("  ground.jpg %.0f kB   water %.0f kB   paved %.0f kB   pmask %.0f kB   photos %d (%.0f kB)"
          % (os.path.getsize(gp) / 1024, os.path.getsize(wp) / 1024,
             os.path.getsize(pvp) / 1024, os.path.getsize(pmp) / 1024,
             len(photos), total / 1024))

    scripts = re.findall(r"<script>(.*?)</script>", html, re.S)
    body = scripts[-1]
    chk = os.path.join(ROOT, "tools", "_check.js")
    io.open(chk, "w", encoding="utf-8").write(body)
    print("  script %.0f kB -> tools/_check.js" % (len(body) / 1024))


if __name__ == "__main__":
    main()
