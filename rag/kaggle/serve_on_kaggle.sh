#!/usr/bin/env bash
# Uploads the engine code and the Chroma data as two private Kaggle datasets and starts the engine there (private, GPU).
# Needs: pip install kaggle; a token in ~/.kaggle/kaggle.json; the Kaggle account verified by phone (GPU and internet need it);
# the API keys saved as Kaggle Secrets on the notebook (see serve_engine.py SECRET_KEYS). Secrets are never uploaded by this script.
# Stop the local engine before the first upload, so Chroma is not copied while it is written.
# Usage: KAGGLE_USERNAME=you ./serve_on_kaggle.sh        (the engine address is printed in the notebook log)
set -euo pipefail
cd "$(dirname "$0")"
: "${KAGGLE_USERNAME:?set KAGGLE_USERNAME to your Kaggle user name}"
RAG_DIR="$(cd .. && pwd)"
WORK="$(mktemp -d)"

publish_dataset() { # <dir> <slug> <title>
  printf '{"id":"%s/%s","title":"%s","licenses":[{"name":"other"}]}' "$KAGGLE_USERNAME" "$2" "$3" > "$1/dataset-metadata.json"
  kaggle datasets version -p "$1" -m "update" --dir-mode zip 2>/dev/null \
    || kaggle datasets create -p "$1" --dir-mode zip
}

# Code: the engine's python files and resources, without tests, the virtual environment, logs, data and this folder.
CODE="$WORK/code"
mkdir -p "$CODE"
cp "$RAG_DIR"/*.py "$RAG_DIR"/requirements.in "$CODE"/
cp -r "$RAG_DIR/resources" "$CODE/resources"
find "$CODE" -name "__pycache__" -type d -prune -exec rm -rf {} +
publish_dataset "$CODE" "fuxi-rag-code" "fuxi-rag-code"

# Chroma data: private; it holds text of your Notion and Drive pages.
CHROMA="$WORK/chroma"
mkdir -p "$CHROMA"
cp -r "$RAG_DIR/chroma_data/." "$CHROMA"/
publish_dataset "$CHROMA" "fuxi-rag-chroma" "fuxi-rag-chroma"

sed "s#KAGGLE_USERNAME#${KAGGLE_USERNAME}#g" server-kernel-metadata.json > "$WORK/kernel-metadata.json"
cp serve_engine.py "$WORK/serve_engine.py"
kaggle kernels push -p "$WORK"
echo "Started. Open https://www.kaggle.com/code/${KAGGLE_USERNAME}/fuxi-rag-server and read the log for the engine address."
