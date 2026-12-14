#!/bin/sh
# ツクヨミの exe を作る（世界の組み立て → exe の書き出し、の2回に分けて Unity を動かす）
U="/c/Program Files/Unity/Hub/Editor/6000.1.1f1/Editor/Unity.exe"
P="$(cd "$(dirname "$0")" && pwd -W 2>/dev/null || pwd)"
LOG="${TEMP:-/tmp}/tsukuyomi_logs"; mkdir -p "$LOG"
"$U" -batchmode -quit -projectPath "$P" -executeMethod Tsukuyomi.EditorTools.BuildScript.Prepare -logFile "$LOG/prepare.log" || { echo "prepare failed (see $LOG/prepare.log)"; exit 1; }
"$U" -batchmode -quit -projectPath "$P" -executeMethod Tsukuyomi.EditorTools.BuildScript.BuildOnly -logFile "$LOG/build.log" || { echo "build failed (see $LOG/build.log)"; exit 1; }
grep "\[Tsukuyomi\]" "$LOG/prepare.log" "$LOG/build.log"
# できたら、いつも本番（dist）にも写す（2026-11-24 ユーザーの指示：「常にして、確認できない」）。ツクヨミが動いていると写せないので、そのときは知らせる
if tasklist //FI "IMAGENAME eq Tsukuyomi.exe" 2>/dev/null | grep -qi tsukuyomi; then
  echo "ツクヨミが動いているので dist に写していません（閉じてから sh deploy.sh）"
else
  sh "$(dirname "$0")/deploy.sh" && echo "dist に反映しました"
fi
