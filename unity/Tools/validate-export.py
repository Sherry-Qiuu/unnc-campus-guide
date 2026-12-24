"""Validate the migrated source geometry and the self-contained GLB asset."""

import json
import struct
from pathlib import Path


def main():
    root = Path(__file__).resolve().parents[1]
    asset = root / "Assets/Campus/Models/campus.glb"
    data = asset.read_bytes()
    magic, version, length = struct.unpack_from("<III", data)
    assert magic == 0x46546C67 and version == 2
    assert length == len(data)
    json_length, kind = struct.unpack_from("<II", data, 12)
    assert kind == 0x4E4F534A
    document = json.loads(data[20:20 + json_length])
    # Material groups need separate index ranges in glTF. Non-indexed grouped
    # primitives would each draw the entire source mesh and hide its facade.
    grouped = [mesh for mesh in document["meshes"]
               if len(mesh["primitives"]) > 1]
    assert all("indices" in primitive for mesh in grouped
               for primitive in mesh["primitives"]), "Grouped material has no triangle range."
    names = [n.get("name", "") for n in document["nodes"]]
    assert "Terrain" in names and "Water" in names
    assert "Building_01" in names and "Building_06" in names
    assert all("uri" not in b for b in document["buffers"])
    assert all("bufferView" in image for image in document["images"])
    info = json.loads((root / "Assets/Campus/Data/export-info.json").read_text(
        encoding="utf-8"))
    assert len(info["world"]["polys"]) == 34
    assert len(info["world"]["marks"]) == 30
    assert len(json.loads((root / "Assets/Campus/Data/bridges.json").read_text())
               ["bridges"]) == 5
    result = {
        "glbBytes": len(data), "meshDefinitions": len(document["meshes"]),
        "images": len(document["images"]),
        "materialRangesValidated": True, "multiMaterialMeshes": len(grouped),
        "sourceFootprints": 34, "calibratedLandmarks": 30,
        "selfContained": True, "headsetTested": False,
    }
    (root / "Evidence/export-validation.json").write_text(
        json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(result, indent=2))


if __name__ == "__main__":
    main()
