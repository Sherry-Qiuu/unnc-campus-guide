#!/bin/bash
# usage: shot.sh out.png "query-string" [still_frames]
EDGE="/c/Program Files (x86)/Microsoft/Edge/Application/msedge.exe"
[ -f "$EDGE" ] || EDGE="/c/Program Files/Microsoft/Edge/Application/msedge.exe"
ROOT="D:/ProgramData/work Buddy/spaces/2026_11_21_20-39-25/unnc-one-day"
OUT="$1"; Q="$2"; N="${3:-1}"
PROF="C:/Users/lenovo/AppData/Local/Temp/wb-shot-$$"
timeout 220 "$EDGE" --headless=new --disable-gpu --no-sandbox --hide-scrollbars \
  --user-data-dir="$PROF" --no-first-run --no-default-browser-check --disable-extensions \
  --window-size=640,360 --virtual-time-budget=6000 \
  --screenshot="D:/ProgramData/work Buddy/spaces/2026_11_21_20-39-25/unnc-one-day/assets/$OUT" \
  "file:///$ROOT/index.html?auto=1&still=$N&$Q" 2>/dev/null
rm -rf "$PROF" 2>/dev/null
ls -la "$ROOT/assets/$OUT" 2>/dev/null | awk '{print $5, $9}'
