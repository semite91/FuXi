"""The update's embedding step on Kaggle, in three parts (stop the engine first: it holds the Chroma data):

  python kaggle_build.py export       reads the sources, writes batch/texts.jsonl (private page text) and batch/meta.json
  kaggle/embed_on_kaggle.sh           embeds them on Kaggle's free GPU, brings batch/vectors.npz back
  python kaggle_build.py import       puts the vectors into the embedding cache

Then run the normal Update: it finds every vector in the cache and embeds nothing on this machine."""

import sys
from pathlib import Path

from chroma_store import create_chroma_client
from engine import default_dependencies
from remote_embedding import export_missing_texts, import_remote_vectors

BATCH_DIR = Path(__file__).resolve().parent / "batch"


def main(command: str) -> None:
    dependencies = default_dependencies()
    settings = dependencies.settings
    client = create_chroma_client()
    if command == "export":
        count = export_missing_texts(
            dependencies.resource_factory(settings), client, settings.text_model, settings.max_seq_length, BATCH_DIR
        )
        print(f"{count} texts to embed in {BATCH_DIR}")
    elif command == "import":
        print(f"{import_remote_vectors(client, settings.text_model, BATCH_DIR)} vectors imported")
    else:
        raise SystemExit(__doc__)


if __name__ == "__main__":
    main(sys.argv[1] if len(sys.argv) == 2 else "")
