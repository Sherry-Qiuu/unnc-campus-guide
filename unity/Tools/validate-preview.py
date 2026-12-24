"""Reject a logic-only pass if the delivered preview renders an empty frame."""

import json
from pathlib import Path

from PIL import Image, ImageStat


def main():
    root = Path(__file__).resolve().parents[1]
    result = json.loads((root / "Evidence/desktop-smoke.json").read_text(
        encoding="utf-8"))
    assert result["runtimeErrors"] == 0
    for key in ["playerFound", "mapOpened", "mapClosed", "menuOpened",
                "menuClosed", "spawnIsDry", "groundCollision",
                "buildingCollision"]:
        assert result[key], key
    image = Image.open(root / "Evidence/desktop-runtime.png").convert("RGB")
    colors = image.resize((320, 200)).getcolors(64000)
    brightness = sum(ImageStat.Stat(image).mean) / 3
    passed = brightness > 15 and len(colors) > 100
    evidence = {"logicPassed": True, "renderPassed": passed,
                "averageBrightness": round(brightness, 2),
                "sampleColors": len(colors), "headsetTested": False}
    (root / "Evidence/preview-validation.json").write_text(
        json.dumps(evidence, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(evidence, indent=2))
    assert passed, "Preview image is empty or nearly uniform."


if __name__ == "__main__":
    main()
