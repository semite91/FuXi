#!/usr/bin/env bash
# Embeds the texts of `python kaggle_build.py export` on Kaggle (private dataset and notebook, GPU) and downloads vectors.npz into ../batch.
# The page text of Notion and the other sources goes to Kaggle as a PRIVATE dataset; delete it there when you are done.
# Needs: pip install kaggle; a token in ~/.kaggle/kaggle.json; the Kaggle account verified by phone (GPU and internet need it).
# Usage: KAGGLE_USERNAME=you ./embed_on_kaggle.sh
set -euo pipefail
cd "$(dirname "$0")"
: "${KAGGLE_USERNAME:?set KAGGLE_USERNAME to your Kaggle user name}"
BATCH="$(cd .. && pwd)/batch"
[ -s "$BATCH/texts.jsonl" ] || { echo "no texts to embed in $BATCH (run: python kaggle_build.py export)"; exit 1; }
SLUG="${KAGGLE_USERNAME}/fuxi-batch-embed"
WORK="$(mktemp -d)"
DATA="$WORK/data"; mkdir -p "$DATA"
cp "$BATCH/texts.jsonl" "$BATCH/meta.json" "$DATA"/
printf '{"id":"%s/fuxi-batch-texts","title":"fuxi-batch-texts","licenses":[{"name":"other"}]}' "$KAGGLE_USERNAME" > "$DATA/dataset-metadata.json"
kaggle datasets version -p "$DATA" -m "update" --dir-mode zip 2>/dev/null || kaggle datasets create -p "$DATA" --dir-mode zip
sed "s#KAGGLE_USERNAME#${KAGGLE_USERNAME}#g" embed-kernel-metadata.json > "$WORK/kernel-metadata.json"
cp embed_texts.py "$WORK/"
kaggle kernels push -p "$WORK"
until kaggle kernels status "$SLUG" | grep -E -q "COMPLETE|ERROR|CANCEL"; do echo "waiting..."; sleep 20; done
kaggle kernels status "$SLUG" | grep -q COMPLETE || { echo "the notebook did not complete: see https://www.kaggle.com/code/$SLUG"; exit 1; }
kaggle kernels output "$SLUG" -p "$BATCH"
echo "vectors.npz is in $BATCH; next: python kaggle_build.py import"
