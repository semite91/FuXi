"""Kaggle notebook: embeds the texts of the private dataset fuxi-batch-texts (texts.jsonl, meta.json from kaggle_build.py export)
with the model the engine uses, in the same way (document prefix, sequence length, float32, longest first), and writes
/kaggle/working/vectors.npz (hashes, vectors, model) for kaggle_build.py import."""

import glob
import json
from pathlib import Path

import numpy as np
import torch
from sentence_transformers import SentenceTransformer

BATCH_SIZE = 32
folder = Path(next(p for p in glob.glob("/kaggle/input/**/texts.jsonl", recursive=True))).parent
meta = json.loads((folder / "meta.json").read_text(encoding="utf-8"))
rows = [json.loads(line) for line in (folder / "texts.jsonl").read_text(encoding="utf-8").splitlines() if line]
rows.sort(key=lambda row: len(row["text"]), reverse=True)  # a forward pass pads to the longest text of its batch
device = "cuda" if torch.cuda.is_available() else "cpu"
model = SentenceTransformer(meta["model"], device=device, model_kwargs={"dtype": torch.float32})
model.max_seq_length = meta["max_seq_length"]
print(f"{len(rows)} texts on {device} with {meta['model']}", flush=True)
vectors = model.encode([meta["document_prefix"] + row["text"] for row in rows], batch_size=BATCH_SIZE, show_progress_bar=False)
np.savez("/kaggle/working/vectors.npz", hashes=np.array([row["hash"] for row in rows]), vectors=vectors.astype(np.float32),
         model=np.array(meta["model"]))
print("done", vectors.shape, flush=True)
