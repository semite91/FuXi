import numpy as np
import pytest

from base import Document, Resource, ResourceKind, ResourceSkipped
from chroma_store import create_chroma_client
from embedders import TEXT_MODEL_ID
from embedding_cache import open_embedding_cache, text_hash
from embedding_pipeline import Embedders, Mode, run
from fakes import FakeEmbedder
from remote_embedding import META_FILE, TEXTS_FILE, VECTORS_FILE, export_missing_texts, import_remote_vectors


class TextResource(Resource):
    name = "notion"
    kind = ResourceKind.TEXT

    def __init__(self, texts):
        self.texts = texts

    def read_documents(self):
        return [Document(text, {"name": text}) for text in self.texts]


class NotSetUp(TextResource):
    def read_documents(self):
        raise ResourceSkipped("not connected")


def test_export_lists_each_missing_text_once_and_import_fills_the_cache(tmp_path):
    client = create_chroma_client(tmp_path / "chroma")
    resources = [TextResource(["alpha", "beta", "alpha"]), NotSetUp([])]
    assert export_missing_texts(resources, client, TEXT_MODEL_ID, 512, tmp_path / "batch") == 2
    assert (tmp_path / "batch" / META_FILE).read_text(encoding="utf-8").count("passage: ") == 1
    hashes = [text_hash("alpha"), text_hash("beta")]
    np.savez(tmp_path / "batch" / VECTORS_FILE, hashes=np.array(hashes), vectors=np.ones((2, 8), np.float32),
             model=np.array(TEXT_MODEL_ID))
    assert import_remote_vectors(client, TEXT_MODEL_ID, tmp_path / "batch") == 2
    cache, from_progress, _ = open_embedding_cache(client, TEXT_MODEL_ID)
    assert from_progress == 2 and cache.has("alpha") and cache.has("beta")
    assert export_missing_texts(resources, client, TEXT_MODEL_ID, 512, tmp_path / "batch2") == 0


def test_a_build_after_the_import_embeds_nothing_itself(tmp_path):
    client = create_chroma_client(tmp_path / "chroma")
    batch = tmp_path / "batch"
    resource = TextResource(["alpha", "beta"])
    export_missing_texts([resource], client, TEXT_MODEL_ID, 512, batch)
    np.savez(batch / VECTORS_FILE, hashes=np.array([text_hash("alpha"), text_hash("beta")]),
             vectors=np.ones((2, 8), np.float32), model=np.array(TEXT_MODEL_ID))
    import_remote_vectors(client, TEXT_MODEL_ID, batch)
    local = FakeEmbedder()
    embedders = Embedders(text=local, image=FakeEmbedder())
    result = run(Mode.UPDATE, resources=[resource], embedders=embedders, chroma_client=client, batch_size=8, logs_dir=tmp_path / "logs")
    assert result.added_documents == 2 and not local.document_batches


def test_import_refuses_vectors_of_another_model(tmp_path):
    client = create_chroma_client(tmp_path / "chroma")
    np.savez(tmp_path / VECTORS_FILE, hashes=np.array(["a"]), vectors=np.ones((1, 8), np.float32), model=np.array("other/model"))
    with pytest.raises(ValueError):
        import_remote_vectors(client, TEXT_MODEL_ID, tmp_path)
