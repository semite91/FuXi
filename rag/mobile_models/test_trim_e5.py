"""Offline checks of trim_e5 with a small Unigram tokenizer and a one-node ONNX model (no downloads).

  python -m pytest rag/mobile_models/test_trim_e5.py
"""

import json
from pathlib import Path

import numpy as np
import onnx
import onnxruntime as ort
from onnx import TensorProto, helper, numpy_helper
from tokenizers import Tokenizer, decoders, models, normalizers, pre_tokenizers, processors

import trim_e5

SPECIALS = ["<s>", "<pad>", "</s>", "<unk>"]
PIECES = ["▁", "a", "b", "e", "l", "m", "r", "t", "u", "ı", "z", "▁el", "▁elma", "ma", "▁tu", "▁tuz", "▁ark",
          "▁armut", "mut", "ar", "▁the", "▁table", "ble", "▁zebra", "ж", "▁жук", "<mask>"]


def build_tokenizer(path: Path) -> Tokenizer:
    vocab = [(piece, 0.0) for piece in SPECIALS] + [(piece, -float(len(PIECES) - len(piece))) for piece in PIECES]
    tokenizer = Tokenizer(models.Unigram(vocab, unk_id=3))
    tokenizer.normalizer = normalizers.NFKC()
    tokenizer.pre_tokenizer = pre_tokenizers.Metaspace()
    tokenizer.decoder = decoders.Metaspace()
    tokenizer.add_special_tokens(SPECIALS + ["<mask>"])
    tokenizer.post_processor = processors.TemplateProcessing(
        single="<s> $A </s>", special_tokens=[("<s>", 0), ("</s>", 2)])
    tokenizer.save(str(path))
    return tokenizer


def build_model(path: Path, rows: int, width: int = 4) -> np.ndarray:
    table = np.arange(rows * width, dtype=np.float32).reshape(rows, width)
    graph = helper.make_graph(
        [helper.make_node("Gather", ["table", "input_ids"], ["hidden"])], "g",
        [helper.make_tensor_value_info("input_ids", TensorProto.INT64, [None])],
        [helper.make_tensor_value_info("hidden", TensorProto.FLOAT, [None, width])],
        [numpy_helper.from_array(table, "table")])
    onnx.save(helper.make_model(graph, opset_imports=[helper.make_opsetid("", 17)]), str(path))
    return table


def test_trimmed_tokenizer_and_model_give_the_same_vectors_for_covered_text(tmp_path: Path) -> None:
    original = build_tokenizer(tmp_path / "tokenizer.json")
    vocab = json.loads((tmp_path / "tokenizer.json").read_text())["model"]["vocab"]
    corpus = ["elma tuz armut", "the table", "elma"]

    kept = trim_e5.kept_ids(original, vocab, corpus, min_count=1)
    kept_pieces = {vocab[i][0] for i in kept}
    assert {"▁zebra", "▁жук", "ж"}.isdisjoint(kept_pieces)  # unused, or a script we do not keep
    assert {"z", "ı", "▁", "<mask>"} <= kept_pieces  # spelling pieces and special tokens always stay

    trim_e5.trim_tokenizer(tmp_path / "tokenizer.json", tmp_path / "trimmed.json", kept)
    table = build_model(tmp_path / "model.onnx", len(vocab))
    trim_e5.trim_onnx(tmp_path / "model.onnx", tmp_path / "trimmed.onnx", kept, len(vocab))
    trimmed = Tokenizer.from_file(str(tmp_path / "trimmed.json"))
    session = ort.InferenceSession(str(tmp_path / "trimmed.onnx"), providers=["CPUExecutionProvider"])

    for text in corpus + ["armut elma the"]:
        before, after = original.encode(text).ids, trimmed.encode(text).ids
        assert [kept[i] for i in after] == before  # same split, renumbered
        hidden = session.run(None, {"input_ids": np.array(after, dtype=np.int64)})[0]
        np.testing.assert_array_equal(hidden, table[before])  # the same vectors as the full model

    # A dropped word is still spelled with kept pieces, not turned into <unk>.
    assert trimmed.token_to_id("<unk>") not in trimmed.encode("zebra").ids
