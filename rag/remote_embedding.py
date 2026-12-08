"""Batch embedding elsewhere (Kaggle): export the texts the embedding cache lacks, embed them there with the same model,
import the vectors into the cache. The next update then finds every vector in the cache and embeds nothing itself.

Only text resources are handled: pictures are not hashed, so they have no cache to fill (they stay on the local CLIP)."""

import json
from collections.abc import Sequence
from pathlib import Path

import numpy as np
from chromadb.api import ClientAPI

from base import Resource, ResourceKind, ResourceSkipped
from embedding_cache import import_vectors, open_embedding_cache, text_hash
from embedders import text_model_spec

TEXTS_FILE = "texts.jsonl"
META_FILE = "meta.json"
VECTORS_FILE = "vectors.npz"
ENCODING = "utf-8"


def export_missing_texts(
    resources: Sequence[Resource], chroma_client: ClientAPI, model_id: str, max_seq_length: int, folder: Path
) -> int:
    """Writes folder/texts.jsonl (one {"hash", "text"} per text the cache lacks) and folder/meta.json (what the notebook
    needs to embed them as the engine would); returns the number of texts. Reads every text resource in full."""
    cache, _, _ = open_embedding_cache(chroma_client, model_id)
    missing: dict[str, str] = {}
    for resource in resources:
        if resource.kind is not ResourceKind.TEXT:
            continue
        try:
            documents = resource.read_documents()
        except ResourceSkipped:
            continue
        for document in documents:
            if document.stored_id is None and not cache.has(document.text):
                missing[text_hash(document.text)] = document.text
    folder.mkdir(parents=True, exist_ok=True)
    lines = (json.dumps({"hash": key, "text": text}, ensure_ascii=False) for key, text in missing.items())
    (folder / TEXTS_FILE).write_text("\n".join(lines), encoding=ENCODING)
    meta = {"model": model_id, "max_seq_length": max_seq_length, "document_prefix": text_model_spec(model_id).document_prefix}
    (folder / META_FILE).write_text(json.dumps(meta), encoding=ENCODING)
    return len(missing)


def import_remote_vectors(chroma_client: ClientAPI, model_id: str, folder: Path) -> int:
    """Reads folder/vectors.npz (made by kaggle/embed_texts.py) into the cache; refuses vectors of another model."""
    with np.load(folder / VECTORS_FILE) as data:
        if str(data["model"]) != model_id:
            raise ValueError(f"the vectors come from {data['model']}, the engine uses {model_id}")
        hashes = [str(key) for key in data["hashes"]]
        import_vectors(chroma_client, model_id, hashes, data["vectors"])
    return len(hashes)
