"""Anchor building identities to numeric labels in the supplied campus PDF."""

import argparse
import json
from pathlib import Path

import pymupdf


ROOT = Path(__file__).resolve().parents[1]
RX0, TOP, SCALE = 734.85, 535.39, 2.92180
WIDTH, HEIGHT = 732.11, 798.60
STYLES = {
    1: "trent", 2: "lab", 3: "lab", 4: "hall", 5: "brick",
    6: "library", 7: "hotel", 8: "hall", 9: "house", 10: "house",
    21: "arena", 23: "dorm", 24: "lab", 25: "hall", 26: "hall",
    28: "dorm", 29: "portico", 30: "lab", 35: "hall",
}


def contains(point, polygon):
    """Use a ray test on the same world footprint used by the renderer."""
    x, z = point
    inside = False
    for a, b in zip(polygon, polygon[1:] + polygon[:1]):
        if (a[1] > z) != (b[1] > z):
            cross = (b[0] - a[0]) * (z - a[1]) / (b[1] - a[1])
            if x < cross + a[0]:
                inside = not inside
    return inside


def edge_distance(point, polygon):
    """Measure offset label centers against the footprint boundary."""
    x, z = point
    distances = []
    for a, b in zip(polygon, polygon[1:] + polygon[:1]):
        dx, dz = b[0] - a[0], b[1] - a[1]
        length2 = dx * dx + dz * dz
        t = ((x - a[0]) * dx + (z - a[1]) * dz) / (length2 or 1)
        t = max(0, min(1, t))
        distances.append(((x - a[0] - t * dx) ** 2
                          + (z - a[1] - t * dz) ** 2) ** 0.5)
    return min(distances)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--pdf", required=True, type=Path)
    args = parser.parse_args()
    path = ROOT / "assets" / "world.json"
    world = json.loads(path.read_text(encoding="utf-8"))
    labels = {}
    with pymupdf.open(args.pdf) as document:
        for x0, y0, x1, y1, text, *_ in document[0].get_text("words"):
            if not text.isdigit() or x0 > 3400:
                continue
            number = int(text)
            if number not in STYLES and not 11 <= number <= 22:
                continue
            point = (((x0 + x1) / 2 - RX0) / SCALE - WIDTH / 2,
                     ((y0 + y1) / 2 - TOP) / SCALE - HEIGHT / 2)
            matches = [p for p in world["polys"]
                       if contains(point, p["p"])]
            # The NICC circle is offset from its small angled footprint.
            if not matches and number == 26:
                nearest = min(world["polys"],
                              key=lambda p: edge_distance(point, p["p"]))
                if edge_distance(point, nearest["p"]) < 6:
                    matches = [nearest]
            # Gate numbers are outside the corresponding building footprints.
            if not matches:
                continue
            if len(matches) != 1:
                raise ValueError(f"Ambiguous building label: {number}")
            polygon = matches[0]
            polygon["n"] = number
            polygon["s"] = STYLES.get(number, "dorm")
            labels[number] = point

    expected = {1, 2, 3, 4, 5, 6, 8, 21, 24, 25, 28, 29, 30, 35}
    if not expected <= labels.keys():
        raise ValueError(f"Missing labels: {expected - labels.keys()}")

    marks = {m["id"]: m for m in world["marks"]}
    for number, (x, z) in sorted(labels.items()):
        if number not in marks:
            marks[number] = {
                "id": number, "zh": f"学生宿舍 {number}",
                "en": f"Student Residences {number}",
                "st": 6, "style": STYLES.get(number, "dorm"), "h": 21,
            }
        marks[number].update(x=round(x, 2), z=round(z, 2))
    marks[6].update(
        zh="李达三叶耀珍伉俪李本俊图书馆",
        en="Li Dak Sum Yip Yio Chin Kenneth Li Library",
        style="library",
    )
    marks[1]["en"] = "Trent Building (TRENT)"
    marks[2]["en"] = "The Sir Peter Mansfield Building (PMB)"
    marks[5]["en"] = "The Portland Building (PB)"
    marks[21]["en"] = "Sir Colin Campbell Building (Sports Centre)"
    marks[24]["en"] = "The Lord Dearing Building (DB)"
    world["marks"] = list(marks.values())
    path.write_text(json.dumps(world, ensure_ascii=False,
                               separators=(",", ":")), encoding="utf-8")
    print(f"Calibrated {len(labels)} map labels without changing footprints.")


if __name__ == "__main__":
    main()
