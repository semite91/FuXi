"""Trim multilingual-e5-small's 250k-entry vocabulary to the pieces Turkish and English text uses.

Most of the model is its vocabulary table (250,002 x 384 of its 118M parameters). Rows no kept text uses are removed
from the ONNX model and from tokenizer.json, and the kept rows are renumbered. Nothing else changes.

Why the vectors stay the same: the tokenizer is a SentencePiece Unigram model. It picks the best-scoring split of a
word among the pieces it has. If the full vocabulary's best split uses only kept pieces, that split is still the best
among the kept ones, so the tokens (renumbered) and therefore the vectors are identical. Text that needs a dropped piece
is split into smaller kept pieces instead; evaluate_mobile.py counts how often that happens.

  python rag/mobile_models/trim_e5.py --work rag/mobile_models/work --min-count 2

Writes work/e5_trimmed/{onnx/model_fp16.onnx, onnx/model.onnx, tokenizer.json, ...} in the transformers.js layout.
"""

import argparse
import json
import shutil
import unicodedata
from collections import Counter
from pathlib import Path

import numpy as np
import onnx
import pyarrow.parquet as pq
from onnx import numpy_helper
from tokenizers import Tokenizer

SPACE = "▁"  # SentencePiece's word-start mark
TURKISH = "çğıöşüÇĞİÖŞÜâîûÂÎÛ"
EXTRA_PUNCTUATION = "“”‘’«»–—…•€£₺°±×÷"


def allowed_character(character: str) -> bool:
    """Characters whose single-character pieces are always kept, so any Turkish or English text can be spelled."""
    if character == SPACE or (" " <= character <= "~") or character in TURKISH or character in EXTRA_PUNCTUATION:
        return True
    # Accented Latin letters (é, ñ, ...) appear in names, titles and lyrics.
    return "LATIN" in unicodedata.name(character, "") and ord(character) < 0x250


def read_corpus(work: Path, extra: list[Path]) -> list[str]:
    table = pq.read_table(work / "data" / "en-tr" / "train-00000-of-00001.parquet").to_pylist()
    texts = [text for row in table for text in (row["translation"]["en"], row["translation"]["tr"])]
    for path in extra:  # your own text: Notion exports, film titles, song lyrics, word lists (one item per line)
        texts += [line for line in path.read_text(encoding="utf-8").splitlines() if line.strip()]
    return texts


def kept_ids(tokenizer: Tokenizer, vocab: list[list], texts: list[str], min_count: int) -> list[int]:
    counts: Counter[int] = Counter()
    for start in range(0, len(texts), 10_000):
        for encoding in tokenizer.encode_batch(texts[start : start + 10_000], add_special_tokens=False):
            counts.update(encoding.ids)
    keep = {token_id for token_id, count in counts.items() if count >= min_count}
    special = {token["id"] for token in json.loads(tokenizer.to_str())["added_tokens"]}
    spelling = {
        token_id
        for token_id, (piece, _score) in enumerate(vocab)
        if len(piece.removeprefix(SPACE) or piece) == 1 and all(allowed_character(c) for c in piece)
    }
    return sorted(keep | special | spelling)


def trim_tokenizer(source: Path, target: Path, kept: list[int]) -> None:
    data = json.loads(source.read_text(encoding="utf-8"))
    new_id = {old: new for new, old in enumerate(kept)}
    data["model"]["vocab"] = [data["model"]["vocab"][old] for old in kept]
    data["model"]["unk_id"] = new_id[data["model"]["unk_id"]]
    for token in data["added_tokens"]:
        token["id"] = new_id[token["id"]]
    for token in (data.get("post_processor") or {}).get("special_tokens", {}).values():
        token["ids"] = [new_id[old] for old in token["ids"]]
    if data.get("padding"):
        data["padding"]["pad_id"] = new_id[data["padding"]["pad_id"]]
    target.write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")


def trim_onnx(source: Path, target: Path, kept: list[int], vocabulary_size: int) -> None:
    model = onnx.load(str(source))
    tables = [t for t in model.graph.initializer if len(t.dims) == 2 and t.dims[0] == vocabulary_size]
    if len(tables) != 1:
        raise SystemExit(f"{source}: expected one {vocabulary_size}-row vocabulary table, found {len(tables)}")
    table = tables[0]
    rows = numpy_helper.to_array(table)[np.asarray(kept)]
    table.CopyFrom(numpy_helper.from_array(rows, table.name))
    target.parent.mkdir(parents=True, exist_ok=True)
    onnx.save(model, str(target))


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--work", type=Path, default=Path(__file__).parent / "work")
    parser.add_argument("--min-count", type=int, default=2, help="keep a piece used at least this many times")
    parser.add_argument("--extra", type=Path, nargs="*", default=[], help="more text files, one item per line")
    args = parser.parse_args()
    source, target = args.work / "e5", args.work / "e5_trimmed"

    tokenizer = Tokenizer.from_file(str(source / "tokenizer.json"))
    vocab = json.loads((source / "tokenizer.json").read_text(encoding="utf-8"))["model"]["vocab"]
    kept = kept_ids(tokenizer, vocab, read_corpus(args.work, args.extra), args.min_count)
    print(f"kept {len(kept):,} of {len(vocab):,} vocabulary entries")

    target.mkdir(parents=True, exist_ok=True)
    trim_tokenizer(source / "tokenizer.json", target / "tokenizer.json", kept)
    for name in ("tokenizer_config.json", "special_tokens_map.json"):
        shutil.copy(source / name, target / name)
    config = json.loads((source / "config.json").read_text(encoding="utf-8"))
    config["vocab_size"] = len(kept)
    (target / "config.json").write_text(json.dumps(config, indent=2), encoding="utf-8")
    (target / "kept_ids.json").write_text(json.dumps(kept), encoding="utf-8")  # new id -> original id
    for name in ("model_fp16.onnx", "model.onnx"):
        trim_onnx(source / "onnx" / name, target / "onnx" / name, kept, len(vocab))
        print(f"{name}: {(source / 'onnx' / name).stat().st_size / 1e6:.1f} MB -> "
              f"{(target / 'onnx' / name).stat().st_size / 1e6:.1f} MB")
    print(f"tokenizer.json: {(source / 'tokenizer.json').stat().st_size / 1e6:.1f} MB -> "
          f"{(target / 'tokenizer.json').stat().st_size / 1e6:.1f} MB")


if __name__ == "__main__":
    main()
