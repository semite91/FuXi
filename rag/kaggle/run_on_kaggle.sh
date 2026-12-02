#!/usr/bin/env bash
# Pushes embedding_benchmark.py to Kaggle (private, GPU), waits for it and downloads the log and the JSON summary.
# Needs: pip install kaggle; a token saved in ~/.kaggle/kaggle.json (Kaggle > Settings > API > Create New Token);
# the Kaggle account verified by phone (GPU and internet need it). Only synthetic texts go to Kaggle.
set -euo pipefail
cd "$(dirname "$0")"
: "${KAGGLE_USERNAME:?set KAGGLE_USERNAME to your Kaggle user name}"
OUT="${1:-results}"
WORK="$(mktemp -d)"
# BENCH_ARGS (for example "--texts 2000 --batch-size 8") becomes the script's arguments, since a Kaggle script gets none.
{ printf 'import sys
sys.argv += "%s".split()
' "${BENCH_ARGS:-}"; cat embedding_benchmark.py; } > "$WORK/embedding_benchmark.py"
sed "s#KAGGLE_USERNAME#${KAGGLE_USERNAME}#" kernel-metadata.json > "$WORK/kernel-metadata.json"
kaggle kernels push -p "$WORK"
SLUG="${KAGGLE_USERNAME}/fuxi-embedding-benchmark"
until kaggle kernels status "$SLUG" | grep -E -q "COMPLETE|ERROR|CANCEL"; do echo "waiting..."; sleep 20; done
kaggle kernels status "$SLUG"
mkdir -p "$OUT"
kaggle kernels output "$SLUG" -p "$OUT"
echo "Log and summary are in $OUT"
