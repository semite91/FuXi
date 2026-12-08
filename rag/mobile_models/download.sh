#!/bin/bash
# Downloads the ONNX models and public test data that build_* and evaluate_mobile.py read.
# Needs huggingface.co and its download hosts (us.aws.cdn.hf.co) to be reachable.
#   bash rag/mobile_models/download.sh [target folder, default rag/mobile_models/work]
set -euo pipefail
target="${1:-$(dirname "$0")/work}"
mkdir -p "$target" && cd "$target"

get() { # get <repo> <local folder> <path in repo>
  mkdir -p "$(dirname "$2/$3")"
  [ -s "$2/$3" ] || curl -sSfL --retry 4 -o "$2/$3" "https://huggingface.co/$1/resolve/main/$3"
  echo "ok $2/$3 $(stat -c %s "$2/$3")"
}

for f in onnx/model.onnx onnx/model_fp16.onnx onnx/model_int8.onnx tokenizer.json tokenizer_config.json \
         config.json special_tokens_map.json; do
  get Xenova/multilingual-e5-small e5 "$f"
done
for f in onnx/text_model.onnx onnx/vision_model.onnx onnx/text_model_fp16.onnx onnx/vision_model_fp16.onnx \
         onnx/text_model_int8.onnx onnx/vision_model_int8.onnx tokenizer.json tokenizer_config.json config.json \
         preprocessor_config.json; do
  get Xenova/mobileclip_s0 mobileclip_s0 "$f"
done
# The CLIP model the engine uses now, as the quality baseline.
for f in onnx/text_model.onnx onnx/vision_model.onnx tokenizer.json preprocessor_config.json; do
  get Xenova/clip-vit-base-patch32 clip_b32 "$f"
done

# English–Turkish sentence pairs: train builds the kept vocabulary, test measures quality (no overlap).
for split in train test; do
  get datasets/Helsinki-NLP/opus-100 data "en-tr/$split-00000-of-00001.parquet"
done
# Flickr30k 1k test images with 5 captions each, for text-to-image search.
get datasets/nlphuji/flickr_1k_test_image_text_retrieval data test_1k_flickr.csv
get datasets/nlphuji/flickr_1k_test_image_text_retrieval data images_flickr_1k_test.zip
[ -d data/flickr_images ] || (mkdir -p data/flickr_images && cd data/flickr_images && python3 -m zipfile -e ../images_flickr_1k_test.zip .)
echo DONE
