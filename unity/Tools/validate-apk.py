"""Check the standalone package without claiming headset acceptance."""

import hashlib
import json
import subprocess
import sys
import zipfile
from pathlib import Path


def main():
    root = Path(__file__).resolve().parents[1]
    story = "--story" in sys.argv
    apk = root / \
        ("Builds/StoryPrototype/Android/UNNC-Guide-Quest2.apk" if story else "Builds/Android/UNNC-Campus-Quest2.apk")
    version, code = ("0.4.0", 4) if story else ("0.2.0", 2)
    sdk = Path(
        "D:/Unity/2022.3.62f3c1/Editor/Data/PlaybackEngines/AndroidPlayer/SDK")
    aapt = sdk / "build-tools/34.0.0/aapt.exe"
    badging = subprocess.check_output([str(aapt), "dump", "badging", str(apk)],
                                      encoding="utf-8")
    manifest = subprocess.check_output([str(aapt), "dump", "xmltree", str(apk),
                                       "AndroidManifest.xml"], encoding="utf-8")
    assert "name='edu.unnc.campusguide'" in badging
    assert f"versionName='{version}'" in badging and f"versionCode='{code}'" in badging
    assert "native-code: 'arm64-v8a'" in badging
    assert "launchable-activity:" in badging
    assert "android.hardware.vr.headtracking" in manifest
    assert "com.oculus.intent.category.VR" in manifest
    assert "com.oculus.supportedDevices" in manifest and "quest2" in manifest
    with zipfile.ZipFile(apk) as package:
        files = package.namelist()
        libraries = [name for name in files if name.startswith("lib/")]
        assert all(name.startswith("lib/arm64-v8a/") for name in libraries)
        for library in ["libil2cpp.so", "libUnityOpenXR.so", "libopenxr_loader.so"]:
            assert "lib/arm64-v8a/" + library in files
        scenes = [name for name in files if name.endswith(
            ("/level0", "/globalgamemanagers"))]
        assert len(scenes) == 2
        if story:
            level = package.read("assets/bin/Data/level0")
            assert b"Sports Centre 21 - prototype welcome badminton court" in level
            assert b"Residential Hub E - temporary welcome activity" in level
            for marker in [b"Q20-Q60 narrative greybox", b"PMB 2 - Q40 lab greybox",
                           b"TRENT 1 lakeside - Q60 finale greybox"]:
                assert marker in level, "Missing chapter scene object: " + marker.decode()
    result = {
        "apk": apk.name, "bytes": apk.stat().st_size,
        "versionName": version, "versionCode": code,
        "sha256": hashlib.sha256(apk.read_bytes()).hexdigest(),
        "nativeArchitecture": "arm64-v8a", "openXrLibrariesPresent": True,
        "vrManifestPassed": True, "sceneFiles": scenes,
        "storySceneValidated": story,
        "headsetInstalled": False, "headsetTested": False,
    }
    evidence = root / \
        ("Evidence/first-loop/apk-validation.json" if story else "Evidence/apk-validation.json")
    evidence.write_text(
        json.dumps(result, indent=2) + "\n", encoding="utf-8")
    print(json.dumps(result, indent=2))


if __name__ == "__main__":
    main()
