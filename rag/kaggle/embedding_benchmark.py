"""Times the text embedding on this machine (a laptop, a Kaggle or a Colab notebook) with synthetic texts, so no page
text leaves the laptop. It logs every stage with its time to stdout and to a log file, and writes a JSON summary.

Run:  python embedding_benchmark.py --texts 400 --models intfloat/multilingual-e5-small Qwen/Qwen3-Embedding-0.6B
It needs only sentence-transformers and torch (Kaggle has both)."""

import argparse
import json
import logging
import platform
import random
import time
from datetime import datetime
from pathlib import Path

LOG_FORMAT = "%(asctime)s %(message)s"
WORDS_EN = "memory learning flashcard review notion page word meaning example sentence study language reading".split()
WORDS_TR = "hafıza öğrenme kelime anlam örnek cümle çalışma dil okuma sayfa not tekrar".split()
DOCUMENT_PREFIXES = {"e5": "passage: "}

log = logging.getLogger("benchmark")


def make_texts(count: int, words_per_text: int, seed: int = 7) -> list[str]:
    """Chunk-like texts, English and Turkish mixed, about words_per_text words each."""
    rng = random.Random(seed)
    return [" ".join(rng.choice(WORDS_EN if i % 2 else WORDS_TR) for _ in range(words_per_text)) for i in range(count)]


def timed(label: str, action):
    start = time.perf_counter()
    result = action()
    seconds = time.perf_counter() - start
    log.info("%-28s %8.2f s", label, seconds)
    return result, seconds


def benchmark_model(model_id: str, texts: list[str], batch_size: int, dtype: str, max_seq_length: int, device: str) -> dict:
    import torch
    from sentence_transformers import SentenceTransformer

    log.info("=== %s (device %s, %s, batch %d, max length %d)", model_id, device, dtype, batch_size, max_seq_length)
    model, load_seconds = timed(
        "load model",
        lambda: SentenceTransformer(model_id, device=device, model_kwargs={"dtype": getattr(torch, dtype)}),
    )
    model.max_seq_length = max_seq_length
    prefix = next((p for key, p in DOCUMENT_PREFIXES.items() if key in model_id.lower()), "")
    inputs = [prefix + text for text in texts]

    _, warmup_seconds = timed("warm-up (first batch)", lambda: model.encode(inputs[:batch_size], batch_size=batch_size))
    vectors, encode_seconds = timed(f"encode {len(inputs)} texts", lambda: model.encode(inputs, batch_size=batch_size))
    if device == "cuda":
        torch.cuda.synchronize()
        log.info("GPU memory peak %.2f GB", torch.cuda.max_memory_allocated() / 1e9)
    rate = len(inputs) / encode_seconds
    log.info("throughput %.1f texts/s, vector size %d", rate, vectors.shape[1])
    del model
    if device == "cuda":
        torch.cuda.empty_cache()
    return {
        "model": model_id, "device": device, "dtype": dtype, "batch_size": batch_size, "texts": len(inputs),
        "load_s": round(load_seconds, 2), "warmup_s": round(warmup_seconds, 2), "encode_s": round(encode_seconds, 2),
        "texts_per_s": round(rate, 1), "vector_size": int(vectors.shape[1]),
    }


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--texts", type=int, default=400)
    parser.add_argument("--words", type=int, default=250, help="words per text (about a Notion chunk)")
    parser.add_argument("--models", nargs="+", default=["intfloat/multilingual-e5-small", "Qwen/Qwen3-Embedding-0.6B"])
    parser.add_argument("--batch-size", type=int, default=32)
    parser.add_argument("--dtype", default="float32")
    parser.add_argument("--max-seq-length", type=int, default=512)
    parser.add_argument("--device", default="auto", choices=["auto", "cpu", "cuda"])
    parser.add_argument("--out-dir", default=".")
    args = parser.parse_args()

    import torch

    device = args.device if args.device != "auto" else ("cuda" if torch.cuda.is_available() else "cpu")
    stamp = datetime.now().strftime("%Y_%m_%d_%H_%M")
    out_dir = Path(args.out_dir)
    out_dir.mkdir(parents=True, exist_ok=True)
    logging.basicConfig(
        level=logging.INFO, format=LOG_FORMAT,
        handlers=[logging.StreamHandler(), logging.FileHandler(out_dir / f"embedding_benchmark_{stamp}.txt", encoding="utf-8")],
    )
    gpu = torch.cuda.get_device_name(0) if device == "cuda" else "none"
    log.info("host %s, python %s, torch %s, GPU %s", platform.node(), platform.python_version(), torch.__version__, gpu)
    texts, _ = timed("make synthetic texts", lambda: make_texts(args.texts, args.words))
    started = time.perf_counter()
    results = [
        benchmark_model(m, texts, args.batch_size, args.dtype, args.max_seq_length, device) for m in args.models
    ]
    log.info("TOTAL %.2f s", time.perf_counter() - started)
    summary = {"host": platform.node(), "gpu": gpu, "results": results}
    (out_dir / f"embedding_benchmark_{stamp}.json").write_text(json.dumps(summary, indent=2), encoding="utf-8")
    log.info("summary: %s", json.dumps(results))


if __name__ == "__main__":
    main()
