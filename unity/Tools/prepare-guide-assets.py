"""Prepare local placement data and expand the bundled story font."""

import json
import sys
from pathlib import Path

root = Path(__file__).resolve().parents[1]
world = json.loads(
    (root / "Assets/Campus/Data/export-info.json").read_text(encoding="utf-8"))["world"]
trees = [{"x": -p[0], "y": 0, "z": p[1], "w": p[2] * 1.8 + 0.5}
         for p in world.get("trees", [])]
buildings = [{"points": [{"x": -p[0], "y": p[1]}
                         for p in polygon["p"]]} for polygon in world["polys"]]
(root / "Assets/Campus/Data/guide-placement.json").write_text(
    json.dumps({"trees": trees, "buildings": buildings}, separators=(",", ":")) + "\n", encoding="utf-8")

source = root / "_work/NotoSansSC.ttf"
if source.exists() and "--placement-only" not in sys.argv:
    sys.path.insert(0, str(root / "_work/pythonlibs"))
    from fontTools import subset
    from fontTools.ttLib import TTFont
    from fontTools.varLib.instancer import instantiateVariableFont

    text = "".join(chr(i) for i in range(32, 127))
    for extension in ["*.cs", "*.json"]:
        for file in (root / "Assets/Campus").rglob(extension):
            text += file.read_text(encoding="utf-8")
    text += (root.parent / "docs/未完成的校园指南_游戏设计书.md").read_text(encoding="utf-8")
    font = TTFont(source)
    if "fvar" in font:
        instantiateVariableFont(font, {"wght": 400}, inplace=True)
    options = subset.Options()
    options.layout_features = []
    subsetter = subset.Subsetter(options=options)
    subsetter.populate(text=text)
    subsetter.subset(font)
    output = root / "Assets/Campus/Fonts/CampusSans.ttf"
    font.save(output)
    print("Expanded bundled font:", output.stat().st_size, "bytes")
else:
    print("Using the already bundled CampusSans.ttf; full font source is not cached.")
print("Placement tree points:", len(trees))
