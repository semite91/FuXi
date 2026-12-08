"""Measure how much quality the on-device model files lose against the full-precision originals.

Text (multilingual-e5-small), on 2,000 held-out OPUS-100 English–Turkish sentence pairs: find each sentence's
translation among all 2,000 (both directions), plus the repository's own eval_example queries.
Images (MobileCLIP-S0, and the engine's current clip-ViT-B-32 as the baseline), on the Flickr30k 1k test set:
find each caption's image among 1,000 images (5,000 captions), and each image's captions.

For every variant it also reports how close its vectors are to the fp32 original (cosine; 1.0 = identical) and the
file sizes. Run download.sh and trim_e5.py first.

  python rag/mobile_models/evaluate_mobile.py --work rag/mobile_models/work [--skip-images] [--limit-images 1000]
"""

import argparse
import ast
import csv
import json
import time
from dataclasses import dataclass
from pathlib import Path

import numpy as np
import onnxruntime as ort
import pyarrow.parquet as pq
from PIL import Image
from tokenizers import Tokenizer

REPO_EVAL = Path(__file__).resolve().parent.parent / "benchmarks" / "eval_example"
CLIP_LENGTH = 77
E5_LENGTH = 512
BATCH = 32
RESAMPLE = {0: Image.Resampling.NEAREST, 2: Image.Resampling.BILINEAR, 3: Image.Resampling.BICUBIC}


def session(path: Path) -> ort.InferenceSession:
    options = ort.SessionOptions()
    options.log_severity_level = 3
    return ort.InferenceSession(str(path), options, providers=["CPUExecutionProvider"])


def feed(model: ort.InferenceSession, values: dict[str, np.ndarray]) -> dict[str, np.ndarray]:
    """The inputs the model declares, cast to the type it declares (fp16 models may take fp16 pixels)."""
    result = {}
    for spec in model.get_inputs():
        if spec.name not in values:
            raise SystemExit(f"model input {spec.name} is not provided (have {list(values)})")
        value = values[spec.name]
        if spec.type == "tensor(float16)":
            value = value.astype(np.float16)
        elif spec.type == "tensor(float)":
            value = value.astype(np.float32)
        result[spec.name] = value
    return result


def unit(vectors: np.ndarray) -> np.ndarray:
    vectors = vectors.astype(np.float32)
    return vectors / np.linalg.norm(vectors, axis=1, keepdims=True)


def megabytes(*paths: Path) -> float:
    return sum(path.stat().st_size for path in paths) / 1e6


def recall_at(similarities: np.ndarray, correct: list[set[int]], k: int) -> float:
    top = np.argsort(-similarities, axis=1)[:, :k]
    return float(np.mean([bool(correct[row] & set(top[row].tolist())) for row in range(len(correct))]))


def mrr(similarities: np.ndarray, correct: list[set[int]]) -> float:
    order = np.argsort(-similarities, axis=1)
    ranks = [next(rank for rank, index in enumerate(row, 1) if index in correct[i]) for i, row in enumerate(order)]
    return float(np.mean([1 / rank for rank in ranks]))


# ---------------------------------------------------------------- text: multilingual-e5-small


@dataclass(frozen=True)
class TextVariant:
    name: str
    folder: str
    file: str


TEXT_VARIANTS = [
    TextVariant("e5 fp32 (original)", "e5", "model.onnx"),
    TextVariant("e5 fp16", "e5", "model_fp16.onnx"),
    TextVariant("e5 int8", "e5", "model_int8.onnx"),
    TextVariant("e5 trimmed fp32", "e5_trimmed", "model.onnx"),
    TextVariant("e5 trimmed fp16 (on device)", "e5_trimmed", "model_fp16.onnx"),
]


def e5_tokenizer(folder: Path) -> Tokenizer:
    tokenizer = Tokenizer.from_file(str(folder / "tokenizer.json"))
    tokenizer.enable_truncation(E5_LENGTH)
    tokenizer.enable_padding(pad_id=tokenizer.token_to_id("<pad>"), pad_token="<pad>")
    return tokenizer


def embed_e5(model: ort.InferenceSession, tokenizer: Tokenizer, texts: list[str]) -> np.ndarray:
    vectors = []
    for start in range(0, len(texts), BATCH):
        encodings = tokenizer.encode_batch(texts[start : start + BATCH])
        ids = np.array([e.ids for e in encodings], dtype=np.int64)
        mask = np.array([e.attention_mask for e in encodings], dtype=np.int64)
        hidden = model.run(None, feed(model, {"input_ids": ids, "attention_mask": mask,
                                              "token_type_ids": np.zeros_like(ids)}))[0].astype(np.float32)
        vectors.append((hidden * mask[..., None]).sum(1) / mask.sum(1, keepdims=True))  # mean pooling, as e5
    return unit(np.concatenate(vectors))


def unchanged_share(work: Path, texts: list[str]) -> float:
    """Share of texts the trimmed tokenizer splits exactly as the original (so their vectors are the same)."""
    original, trimmed = e5_tokenizer(work / "e5"), e5_tokenizer(work / "e5_trimmed")
    original.no_padding(), trimmed.no_padding()
    kept = json.loads((work / "e5_trimmed" / "kept_ids.json").read_text())
    same = sum(
        [kept[i] for i in b.ids] == a.ids
        for a, b in zip(original.encode_batch(texts), trimmed.encode_batch(texts))
    )
    return same / len(texts)


def evaluate_text(work: Path) -> None:
    pairs = pq.read_table(work / "data" / "en-tr" / "test-00000-of-00001.parquet").to_pylist()
    english = ["query: " + row["translation"]["en"] for row in pairs]
    turkish = ["query: " + row["translation"]["tr"] for row in pairs]
    corpus = [json.loads(line) for line in (REPO_EVAL / "corpus.jsonl").read_text().splitlines() if line.strip()]
    queries = [json.loads(line) for line in (REPO_EVAL / "queries.jsonl").read_text().splitlines() if line.strip()]
    ids = [item["id"] for item in corpus]
    wanted = [{ids.index(found) for found in item["relevant"]} for item in queries]
    print(f"\nTEXT: {len(pairs)} OPUS-100 en-tr test pairs; eval_example {len(queries)} queries")
    print(f"  sentences split exactly as before by the trimmed tokenizer: {unchanged_share(work, english + turkish):.2%}")
    print(f"  {'variant':28} {'MB':>6} {'en→tr R@1':>10} {'tr→en R@1':>10} {'MRR':>6} "
          f"{'cos mean':>9} {'cos min':>8} {'example R@5':>12} {'ms/text':>8}")
    reference = None
    for variant in TEXT_VARIANTS:
        folder = work / variant.folder
        model, tokenizer = session(folder / "onnx" / variant.file), e5_tokenizer(folder)
        started = time.perf_counter()
        en, tr = embed_e5(model, tokenizer, english), embed_e5(model, tokenizer, turkish)
        milliseconds = (time.perf_counter() - started) * 1000 / (2 * len(pairs))
        both = np.concatenate([en, tr])
        reference = both if reference is None else reference
        cosine = (both * reference).sum(1)
        diagonal = [{i} for i in range(len(pairs))]
        similarity = en @ tr.T
        documents = embed_e5(model, tokenizer, ["passage: " + item["text"] for item in corpus])
        questions = embed_e5(model, tokenizer, ["query: " + item["query"] for item in queries])
        size = megabytes(folder / "onnx" / variant.file, folder / "tokenizer.json")
        print(f"  {variant.name:28} {size:6.1f} {recall_at(similarity, diagonal, 1):10.3f} "
              f"{recall_at(similarity.T, diagonal, 1):10.3f} {mrr(similarity, diagonal):6.3f} {cosine.mean():9.4f} "
              f"{cosine.min():8.4f} {recall_at(questions @ documents.T, wanted, 5):12.2f} {milliseconds:8.1f}")


# ---------------------------------------------------------------- images: CLIP


@dataclass(frozen=True)
class ClipVariant:
    name: str
    folder: str
    text_file: str
    vision_file: str


CLIP_VARIANTS = [
    ClipVariant("MobileCLIP-S0 fp32 (original)", "mobileclip_s0", "text_model.onnx", "vision_model.onnx"),
    ClipVariant("MobileCLIP-S0 fp16", "mobileclip_s0", "text_model_fp16.onnx", "vision_model_fp16.onnx"),
    ClipVariant("MobileCLIP-S0 text int8 + image fp16", "mobileclip_s0", "text_model_int8.onnx", "vision_model_fp16.onnx"),
    ClipVariant("MobileCLIP-S0 int8", "mobileclip_s0", "text_model_int8.onnx", "vision_model_int8.onnx"),
    ClipVariant("clip-ViT-B-32 fp32 (engine now)", "clip_b32", "text_model.onnx", "vision_model.onnx"),
]


def read_flickr(work: Path, limit: int) -> tuple[list[Path], list[str], list[int]]:
    """Image paths, captions, and for each caption the index of its image."""
    with (work / "data" / "test_1k_flickr.csv").open(encoding="utf-8") as file:
        rows = list(csv.DictReader(file))
    columns = list(rows[0])
    image_column = next((c for c in columns if str(rows[0][c]).lower().endswith((".jpg", ".jpeg", ".png"))), None)
    caption_column = next((c for c in columns if c != image_column and str(rows[0][c]).startswith("[")), None)
    if not image_column or not caption_column:
        raise SystemExit(f"test_1k_flickr.csv: cannot tell the image and caption columns apart in {columns}")
    files = {path.name: path for path in (work / "data" / "flickr_images").rglob("*") if path.is_file()}
    images, captions, owners = [], [], []
    for row in rows[:limit]:
        path = files.get(Path(row[image_column]).name)
        if path is None:
            continue
        parsed = ast.literal_eval(row[caption_column])
        for caption in parsed if isinstance(parsed, list) else [parsed]:
            captions.append(str(caption))
            owners.append(len(images))
        images.append(path)
    return images, captions, owners


def preprocess(path: Path, config: dict) -> np.ndarray:
    image = Image.open(path)
    image = image.convert("RGB") if config.get("do_convert_rgb", True) else image
    resample = RESAMPLE.get(config.get("resample", 3), Image.Resampling.BICUBIC)
    if config.get("do_resize", True):
        size = config["size"]
        shortest = size if isinstance(size, int) else size.get("shortest_edge")
        if shortest:
            scale = shortest / min(image.size)
            image = image.resize((round(image.width * scale), round(image.height * scale)), resample)
        else:
            image = image.resize((size["width"], size["height"]), resample)
    if config.get("do_center_crop", True):
        crop = config.get("crop_size", config.get("size"))
        height, width = (crop, crop) if isinstance(crop, int) else (crop["height"], crop["width"])
        left, top = (image.width - width) // 2, (image.height - height) // 2
        image = image.crop((left, top, left + width, top + height))
    pixels = np.asarray(image, dtype=np.float32)
    if config.get("do_rescale", True):
        pixels *= config.get("rescale_factor", 1 / 255)
    if config.get("do_normalize", True):
        pixels = (pixels - np.array(config["image_mean"])) / np.array(config["image_std"])
    return pixels.transpose(2, 0, 1)


def output(model: ort.InferenceSession, values: dict[str, np.ndarray]) -> np.ndarray:
    names = [o.name for o in model.get_outputs()]
    name = next((n for n in names if "embeds" in n), names[0])
    result = model.run([name], feed(model, values))[0]
    if result.ndim != 2:
        raise SystemExit(f"output {name} has shape {result.shape}, expected (batch, dimensions)")
    return result


def embed_captions(folder: Path, file: str, captions: list[str]) -> np.ndarray:
    tokenizer = Tokenizer.from_file(str(folder / "tokenizer.json"))
    config = json.loads((folder / "tokenizer_config.json").read_text()) if (folder / "tokenizer_config.json").exists() else {}
    pad = config.get("pad_token") or "<|endoftext|>"
    pad = pad["content"] if isinstance(pad, dict) else pad
    tokenizer.enable_truncation(CLIP_LENGTH)
    tokenizer.enable_padding(length=CLIP_LENGTH, pad_id=tokenizer.token_to_id(pad), pad_token=pad)
    model = session(folder / "onnx" / file)
    vectors = []
    for start in range(0, len(captions), BATCH):
        encodings = tokenizer.encode_batch(captions[start : start + BATCH])
        ids = np.array([e.ids for e in encodings], dtype=np.int64)
        values = {"input_ids": ids, "attention_mask": np.array([e.attention_mask for e in encodings], dtype=np.int64)}
        vectors.append(output(model, values))
    return unit(np.concatenate(vectors))


def embed_images(folder: Path, file: str, images: list[Path]) -> np.ndarray:
    config = json.loads((folder / "preprocessor_config.json").read_text())
    model = session(folder / "onnx" / file)
    vectors = []
    for start in range(0, len(images), BATCH):
        pixels = np.stack([preprocess(path, config) for path in images[start : start + BATCH]])
        vectors.append(output(model, {"pixel_values": pixels}))
    return unit(np.concatenate(vectors))


def evaluate_images(work: Path, limit: int) -> None:
    images, captions, owners = read_flickr(work, limit)
    print(f"\nIMAGES: Flickr30k 1k test, {len(images)} images, {len(captions)} captions")
    print(f"  {'variant':38} {'MB':>6} {'text→img R@1':>13} {'R@5':>6} {'R@10':>6} {'img→text R@1':>13} "
          f"{'text cos':>9} {'image cos':>10}")
    reference: tuple[np.ndarray, np.ndarray] | None = None
    by_image = [{i for i, owner in enumerate(owners) if owner == image} for image in range(len(images))]
    for variant in CLIP_VARIANTS:
        folder = work / variant.folder
        text = embed_captions(folder, variant.text_file, captions)
        vision = embed_images(folder, variant.vision_file, images)
        if reference is None or variant.folder != "mobileclip_s0":
            same = "—", "—"
        else:
            same = f"{(text * reference[0]).sum(1).mean():.4f}", f"{(vision * reference[1]).sum(1).mean():.4f}"
        if reference is None:
            reference, same = (text, vision), ("1.0000", "1.0000")
        similarity = text @ vision.T
        own = [{owner} for owner in owners]
        size = megabytes(folder / "onnx" / variant.text_file, folder / "onnx" / variant.vision_file,
                         folder / "tokenizer.json")
        print(f"  {variant.name:38} {size:6.1f} {recall_at(similarity, own, 1):13.3f} "
              f"{recall_at(similarity, own, 5):6.3f} {recall_at(similarity, own, 10):6.3f} "
              f"{recall_at(similarity.T, by_image, 1):13.3f} {same[0]:>9} {same[1]:>10}")


def main() -> None:
    parser = argparse.ArgumentParser()
    parser.add_argument("--work", type=Path, default=Path(__file__).parent / "work")
    parser.add_argument("--skip-text", action="store_true")
    parser.add_argument("--skip-images", action="store_true")
    parser.add_argument("--limit-images", type=int, default=1000)
    args = parser.parse_args()
    if not args.skip_text:
        evaluate_text(args.work)
    if not args.skip_images:
        evaluate_images(args.work, args.limit_images)


if __name__ == "__main__":
    main()
