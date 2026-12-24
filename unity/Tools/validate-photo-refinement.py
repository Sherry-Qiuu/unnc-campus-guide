"""Verify the map stays fixed and save the frame for Unity collision checks."""

import json
import math
from pathlib import Path


def main():
    root = Path(__file__).resolve().parents[1]
    baseline = root / "Evidence/photo-refinement/baseline/2026-12-17/export-info.json"
    before = json.loads(baseline.read_text(encoding="utf-8"))
    after = json.loads(
        (root / "Assets/Campus/Data/export-info.json").read_text(encoding="utf-8"))
    old, new = before["world"], after["world"]
    assert len(old["polys"]) == len(new["polys"]) == 34
    for a, b in zip(old["polys"], new["polys"]):
        assert a["n"] == b["n"] and a["p"] == b["p"]
    for key in ["marks", "paths", "trees", "hull", "gates"]:
        assert old.get(key) == new.get(key), key
    assert after["triangles"] < before["triangles"] * 1.1
    poly = next(p for p in new["polys"] if p["n"] == 1)
    assert poly["h"] == 14.4
    points = poly["p"]
    edges = list(zip(points, points[1:] + points[:1]))
    a, b = max(edges, key=lambda edge: math.dist(*edge))
    length = math.dist(a, b)
    ux, uz = (b[0] - a[0]) / length, (b[1] - a[1]) / length
    nx, nz = uz, -ux
    axis = [x * ux + z * uz for x, z in points]
    normal = [x * nx + z * nz for x, z in points]
    mid, front = (min(axis) + max(axis)) / 2, max(normal)
    metadata = {
        "version": 1, "refinedBuildings": [1, 30],
        "sourceCenter": {"x": mid * ux + (front - 10) * nx,
                         "y": 0, "z": mid * uz + (front - 10) * nz},
        "sourceAxis": {"x": ux, "y": 0, "z": uz},
        "sourceNormal": {"x": nx, "y": 0, "z": nz},
        "passageWidth": 7.2, "interiorReferencesUsed": False,
        "referenceFiles": ["photos/trent_lake.jpg", "photos/trent_front.jpg",
                           "ref/en_50.jpg", "ref/teach_21.jpg", "ref/en_51.jpg",
                           "ref/canteen_16.jpg", "photos/ieb.jpg"],
        "excludedFiles": ["ref/en_18.jpg", "ref/dorm_72.jpg"],
        "dimensionsMeasured": False,
    }
    (root / "Assets/Campus/Data/photo-refinement.json").write_text(
        json.dumps(metadata, indent=2) + "\n", encoding="utf-8")
    result = {
        "footprintsUnchanged": True, "landmarksUnchanged": True,
        "pathsWaterTreesUnchanged": True,
        "beforeTriangles": before["triangles"],
        "afterTriangles": after["triangles"],
        "additionalTriangles": after["triangles"] - before["triangles"],
        "headsetTested": False,
    }
    (root / "Evidence/photo-refinement/geometry-validation.json").write_text(
        json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(result, indent=2))


if __name__ == "__main__":
    main()
