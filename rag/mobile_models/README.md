# On-device models

Builds and checks the model files the PWA downloads when a source is connected:

- **Text** (Spotify, Letterboxd, Notion): multilingual-e5-small with its vocabulary trimmed to Turkish and English, fp16.
- **Images** (Google Drive): MobileCLIP-S0, fp16 or text int8 + image fp16.

```bash
python3 -m venv .venv && .venv/bin/pip install -r rag/mobile_models/requirements.txt
bash rag/mobile_models/download.sh                     # models and test data into rag/mobile_models/work (git-ignored)
.venv/bin/python rag/mobile_models/trim_e5.py --min-count 2 [--extra your_texts.txt]
.venv/bin/python rag/mobile_models/evaluate_mobile.py   # quality and size of every variant
.venv/bin/python -m pytest rag/mobile_models/test_trim_e5.py   # offline check of the trimming
```

`download.sh` needs huggingface.co and its download host us.aws.cdn.hf.co.

Changing to these models means rebuilding the image index (MobileCLIP-S0 vectors differ from clip-ViT-B-32's).
The trimmed e5 gives the same vectors as the full model for any text its kept pieces cover, so the text index only
changes for text that needed a dropped piece; `evaluate_mobile.py` reports that share.
