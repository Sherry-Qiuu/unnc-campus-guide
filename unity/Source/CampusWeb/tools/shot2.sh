#!/bin/bash
# 无头截图：不要加 --disable-gpu，软件光栅化太慢会卡死（场景现在很重）
EDGE="/c/Program Files (x86)/Microsoft/Edge/Application/msedge.exe"
ROOT="D:/ProgramData/work Buddy/spaces/2026_11_21_20-39-25/unnc-one-day"
OUT="$1"; Q="$2"; N="${3:-2}"; W="${4:-1100}"; H="${5:-660}"
PROF="C:/Users/lenovo/AppData/Local/Temp/wb-shot-$$"
timeout -k 5 170 "$EDGE" --headless=new --no-sandbox --hide-scrollbars --disable-extensions \
  --user-data-dir="$PROF" --no-first-run --no-default-browser-check \
  --window-size=$W,$H --virtual-time-budget=6000 \
  --screenshot="$ROOT/assets/$OUT" \
  "file:///$ROOT/index.html?auto=1&still=$N&$Q" >/dev/null 2>&1
rm -rf "$PROF" 2>/dev/null
ls -la "$ROOT/assets/$OUT" 2>/dev/null | awk '{print $5, $9}'
