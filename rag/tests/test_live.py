"""LIVE tests: real models, real Notion, Google Drive, TMDB and Gemini. They run only when RAG_LIVE_TESTS=true."""

import base64
import json
import math

import httpx
import pytest

from base import ResourceSkipped, RetrievedItem
from embedders import ImageEmbedder, TextEmbedder, decode_picture
from fakes import ScriptedRandom, picture_text
from llm_client import METHODS, LlmClient
from resources.google_drive_resource import create_google_drive_resource, prepare_picture
from resources.letterboxd_tmdb_resource import LetterboxdTmdbResource
from resources.notion_resource import create_notion_resource
from settings import TEST_ENV_PATH, load_settings

E5_VECTOR_SIZE = 384
CLIP_VECTOR_SIZE = 512
# A public domain photo of a dog on Wikimedia Commons.
DOG_PICTURE_URL = "https://upload.wikimedia.org/wikipedia/commons/2/26/YellowLabradorLooking_new.jpg"
DOWNLOAD_HEADERS = {"User-Agent": "fuxi-live-tests/1.0"}
DOWNLOAD_TIMEOUT_SECONDS = 60.0
HTTPS_PREFIX = "https://"
JPEG_DATA_URL_PREFIX = "data:image/jpeg;base64,"
LIVE_SETTINGS = load_settings(TEST_ENV_PATH)

pytestmark = pytest.mark.skipif(not LIVE_SETTINGS.live_tests, reason="RAG_LIVE_TESTS is not true")


def test_real_notion_returns_documents():
    # C10; since Phase 6b the token is the one the Learner connected, in the database of the root .env
    try:
        documents = create_notion_resource(load_settings()).read_documents()
    except ResourceSkipped:
        pytest.skip("Notion is not connected on the Settings page")

    assert len(documents) >= 1


def test_real_text_vector_has_384_numbers():
    # D4
    assert len(TextEmbedder().embed_query("serendipity")) == E5_VECTOR_SIZE


def test_real_clip_vector_has_512_numbers():
    # D5
    assert len(ImageEmbedder().embed_text("a red umbrella")) == CLIP_VECTOR_SIZE


def test_real_gemini_gives_valid_content_or_none():
    # G17
    client = LlmClient(LIVE_SETTINGS)
    query = client.build_search_queries("serendipity", "finding something good by chance")

    content = client.generate("serendipity", "finding something good by chance", [], [])

    assert query
    assert content is None or json.loads(content)["method"] in METHODS


def cosine_similarity(first: list[float], second: list[float]) -> float:
    dot = sum(a * b for a, b in zip(first, second))
    return dot / (math.sqrt(sum(a * a for a in first)) * math.sqrt(sum(b * b for b in second)))


def test_real_google_drive_returns_picture_documents():
    # Phase 5b C21, Phase 6c I4 (reads the chosen folder of the connected account, from the Settings table)
    try:
        documents = create_google_drive_resource(LIVE_SETTINGS).read_documents()
    except ResourceSkipped:
        pytest.skip("Google Drive is not connected on the Settings page")

    assert len(documents) >= 1
    assert all(document.metadata["type"] == "picture" for document in documents)


def test_real_clip_picture_vector_has_512_numbers():
    # Phase 5b D3
    vector = ImageEmbedder().embed_images([decode_picture(picture_text())])[0]

    assert len(vector) == CLIP_VECTOR_SIZE


def test_real_clip_puts_a_dog_picture_closer_to_a_dog_than_to_a_car():
    # Phase 5b D4
    download = httpx.get(DOG_PICTURE_URL, headers=DOWNLOAD_HEADERS, timeout=DOWNLOAD_TIMEOUT_SECONDS, follow_redirects=True)
    download.raise_for_status()
    embedder = ImageEmbedder()
    picture = decode_picture(base64.b64encode(prepare_picture(download.content)).decode("ascii"))
    picture_vector = embedder.embed_images([picture])[0]

    assert cosine_similarity(picture_vector, embedder.embed_text("a dog")) > cosine_similarity(
        picture_vector, embedder.embed_text("a car")
    )


def test_real_gemini_photo_with_a_drive_image_gives_valid_content_or_none():
    # Phase 5b G8
    image = RetrievedItem(
        document=picture_text(),
        metadata={"name": "umbrella.jpg", "path": "Photos / Paris", "type": "picture", "timestamp": "2026-09-14T18:42:10"},
        similarity=0.3,
    )
    client = LlmClient(LIVE_SETTINGS, random_source=ScriptedRandom([("photo",), ("music",)]))

    content = client.generate("serendipity", "finding something good by chance", [], [image])

    if content is not None:
        answer = json.loads(content)
        assert answer["method"] in METHODS
        if answer["method"] == "photo":
            assert answer["image_url"].startswith((HTTPS_PREFIX, JPEG_DATA_URL_PREFIX))


KNOWN_MOVIES_CSV = (
    "Date,Name,Year,Letterboxd URI\n"
    "2026-01-05,The Matrix,1999,https://boxd.it/2a1m\n"
    "2026-02-11,Spirited Away,2001,https://boxd.it/2b3K\n"
    "2026-03-02,Parasite,2019,https://boxd.it/hTha\n"
)
KNOWN_MOVIE_TITLES = ["The Matrix", "Spirited Away", "Parasite"]


def test_real_tmdb_returns_three_known_movies_with_a_director_and_actors():
    # Phase 5c D15 (the real token, a liked movies CSV written by the test)
    resource = LetterboxdTmdbResource(
        liked_films_factory=lambda: KNOWN_MOVIES_CSV, token_factory=LIVE_SETTINGS.require_tmdb_token
    )

    documents = resource.read_documents()

    assert [document.metadata["name"] for document in documents] == KNOWN_MOVIE_TITLES
    assert all(document.metadata["director"] for document in documents)
    assert all("\nActors: " in document.text for document in documents)
