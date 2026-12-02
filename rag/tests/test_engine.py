import logging
import threading
from collections.abc import Callable

import pytest
from fastapi.testclient import TestClient

import engine
from base import Document, Resource, ResourceKind
from embedding_pipeline import Embedders
from engine import BUILD_WAIT_SECONDS, MAX_NAME_LENGTH, EngineDependencies, create_app
from fakes import FakeEmbedder, RenameFailingClient, picture_text
from chroma_store import TEXT_COLLECTION_NAME, create_chroma_client, is_build_complete, open_collection
from resources.google_drive_resource import GoogleDriveResource, create_google_drive_resource
from resources.spotify_resource import SpotifyResource
from resources.letterboxd_tmdb_resource import LetterboxdTmdbResource, create_letterboxd_tmdb_resource
from resources.notion_resource import NotionResource, create_notion_resource
from settings import Settings
from settings_store import GoogleDriveRows

ALLOWED_ORIGIN = "http://localhost:5173"
SECRET = "super-secret-test-key"
POLL_SECONDS = 0.01
SECONDS_PER_MINUTE = 60
WORDS_BODY = {"words": [{"name": "serendipity", "translation": "şans"}, {"name": "gloomy", "translation": "kasvetli"}]}


def without_timings(answer) -> list[dict]:
    """The GetWordContent answer's words with the step timings dropped; the timings change on every run."""
    return [{key: value for key, value in word.items() if key != "timings"} for word in answer.json()]


class NotesResource(Resource):
    name = "notion"
    kind = ResourceKind.TEXT

    def __init__(self, gate: threading.Event | None = None, events: list[str] | None = None):
        self.gate = gate
        self.reads = 0
        self.count = 1
        self.error: Exception | None = None
        self.events = events if events is not None else []

    def read_documents(self):
        self.reads += 1
        self.events.append("resource read")
        if self.gate is not None:
            self.gate.wait(BUILD_WAIT_SECONDS)
        if self.error is not None:
            raise self.error
        return [Document(f"note {self.reads}", {"name": "Notes"}) for _ in range(self.count)]


class FakeLlm:
    def __init__(self, contents=None, error=None):
        self.contents = contents or {}
        self.error = error
        self.words: list[str] = []
        self.pairs: list[tuple[str, str]] = []

    def build_search_queries(self, word, meaning, method=None):
        self.words.append(word)
        self.pairs.append((word, meaning))
        return [word]

    def generate(self, word, meaning, text_results, image_results, retrieve_for_method=None):
        if self.error:
            raise self.error
        return self.contents.get((word, meaning), self.contents.get(word))


class FakeClock:
    def __init__(self):
        self.now = 1000.0

    def __call__(self) -> float:
        return self.now


class BlockingLlm(FakeLlm):
    """Holds the first GetWordContent request inside the engine until released."""

    def __init__(self, events: list[str]):
        super().__init__({"serendipity": "content"})
        self.events = events
        self.entered = threading.Event()
        self.release = threading.Event()

    def build_search_queries(self, word, meaning, method=None):
        if not self.entered.is_set():
            self.entered.set()
            assert self.release.wait(BUILD_WAIT_SECONDS)
        return super().build_search_queries(word, meaning, method)

    def generate(self, word, meaning, text_results, image_results, retrieve_for_method=None):
        self.events.append(f"content {word}")
        return super().generate(word, meaning, text_results, image_results, retrieve_for_method)


def wait_until(condition: Callable[[], bool]) -> None:
    waiter = threading.Event()
    for _ in range(int(BUILD_WAIT_SECONDS / POLL_SECONDS)):
        if condition():
            return
        waiter.wait(POLL_SECONDS)
    raise AssertionError("condition not reached")


def in_thread(call: Callable[[], object]) -> tuple[threading.Thread, list]:
    answers: list = []
    thread = threading.Thread(target=lambda: answers.append(call()), daemon=True)
    thread.start()
    return thread, answers


class Harness:
    def __init__(
        self, tmp_path, resource=None, llm=None, settings=None, resource_factory=None, clock=None, failing_renames=None,
        embedders=None,
    ):
        self.resource = resource or NotesResource()
        self.factory_calls = 0
        self.chroma_path = tmp_path / "chroma"
        self.failing_renames = failing_renames if failing_renames is not None else set()

        def resources(_settings):
            self.factory_calls += 1
            return [self.resource]

        self.dependencies = EngineDependencies(
            settings=settings or Settings(cors_origins=(ALLOWED_ORIGIN,)),
            chroma_client_factory=lambda: RenameFailingClient(
                create_chroma_client(self.chroma_path), self.failing_renames
            ),
            embedders=embedders or Embedders(text=FakeEmbedder(), image=FakeEmbedder()),
            resource_factory=resource_factory or resources,
            llm_client=llm or FakeLlm(),
            logs_dir=tmp_path / "logs",
            **({"clock": clock} if clock is not None else {}),
        )
        self.app = create_app(self.dependencies)
        self.client = TestClient(self.app, raise_server_exceptions=False)

    def wait_for_build(self):
        assert self.app.state.engine.wait_for_build(BUILD_WAIT_SECONDS)

    def build_ready(self):
        assert self.client.post("/Init_RAG").status_code == 202
        self.wait_for_build()

    def stored_documents(self):
        return open_collection(create_chroma_client(self.chroma_path), TEXT_COLLECTION_NAME).get()["documents"]


def test_routes_exist():
    # H1
    routes = {(route.path, method) for route in engine.app.routes for method in getattr(route, "methods", ())}

    assert {("/GetWordContent", "POST"), ("/Init_RAG", "POST"), ("/Update_Collections", "POST")} <= routes


def test_get_word_content_returns_only_words_with_content(tmp_path):
    # H2
    harness = Harness(tmp_path, llm=FakeLlm({"serendipity": '{"method":"story","title":"t","content":"c"}'}))
    harness.build_ready()

    answer = harness.client.post("/GetWordContent", json=WORDS_BODY)

    assert answer.status_code == 200
    assert without_timings(answer) == [
        {"name": "serendipity", "translation": "şans", "content": '{"method":"story","title":"t","content":"c"}'}
    ]


@pytest.mark.parametrize(
    "body",
    [
        {},
        {"words": []},
        {"words": [{"name": "", "translation": "x"}]},
        {"words": [{"name": "   ", "translation": "x"}]},
        {"words": [{"name": "a"}]},
        {"words": [{"name": f"w{index}", "translation": ""} for index in range(51)]},
        {"words": [{"name": "a" * (MAX_NAME_LENGTH + 1), "translation": "x"}]},
    ],
)
def test_invalid_body_is_rejected(tmp_path, body):
    # H3
    assert Harness(tmp_path).client.post("/GetWordContent", json=body).status_code == 422


def test_fifty_words_and_empty_translation_are_accepted(tmp_path):
    # H3
    body = {"words": [{"name": f"w{index}", "translation": ""} for index in range(50)]}

    assert Harness(tmp_path).client.post("/GetWordContent", json=body).status_code == 200


def test_init_on_empty_collections_starts_one_background_build(tmp_path):
    # H4
    harness = Harness(tmp_path)

    answer = harness.client.post("/Init_RAG")

    assert answer.status_code == 202
    assert answer.json() == {"status": "building"}
    harness.wait_for_build()
    assert harness.factory_calls == 1
    assert harness.client.post("/Init_RAG").json() == {"status": "ready"}


def test_running_build_answers_building_and_blocks_other_calls(tmp_path):
    # H5 H7 H9
    gate = threading.Event()
    harness = Harness(tmp_path, resource=NotesResource(gate))

    first = harness.client.post("/Init_RAG")
    second = harness.client.post("/Init_RAG")
    content = harness.client.post("/GetWordContent", json=WORDS_BODY)
    update = harness.client.post("/Update_Collections")
    gate.set()
    harness.wait_for_build()

    assert (first.status_code, second.status_code) == (202, 202)
    assert second.json() == {"status": "building"}
    assert harness.factory_calls == 1
    assert content.status_code == 503
    assert update.status_code == 503
    assert "Traceback" not in content.text


def test_init_with_data_is_ready_and_builds_nothing(tmp_path):
    # H6
    harness = Harness(tmp_path)
    harness.build_ready()

    answer = harness.client.post("/Init_RAG")

    assert answer.status_code == 200
    assert answer.json() == {"status": "ready"}
    assert harness.factory_calls == 1


def test_update_rebuilds_and_answers_when_done(tmp_path):
    # H8
    harness = Harness(tmp_path)
    harness.build_ready()

    answer = harness.client.post("/Update_Collections")

    assert answer.status_code == 200
    assert answer.json() == {"status": "updated", "documents": 1, "failed_resources": []}
    assert harness.factory_calls == 2
    texts, _ = harness.app.state.engine.rag_client.retrieve("q")
    assert [item.document for item in texts] == ["note 2"]  # the singleton reads the new collection


def test_cors_allows_only_configured_origins(tmp_path):
    # H10
    client = Harness(tmp_path).client
    preflight = {"Access-Control-Request-Method": "POST", "Access-Control-Request-Headers": "Content-Type"}

    allowed = client.options("/GetWordContent", headers={"Origin": ALLOWED_ORIGIN, **preflight})
    denied = client.options("/GetWordContent", headers={"Origin": "https://evil.example", **preflight})

    assert allowed.headers["access-control-allow-origin"] == ALLOWED_ORIGIN
    assert "POST" in allowed.headers["access-control-allow-methods"]
    assert "access-control-allow-origin" not in denied.headers


def test_engine_error_hides_stack_trace_and_secret(tmp_path):
    # H11
    harness = Harness(tmp_path, llm=FakeLlm(error=RuntimeError(f"api_key={SECRET}")))
    harness.app.state.engine.rag_client.generate = lambda words: (_ for _ in ()).throw(RuntimeError(SECRET))

    answer = harness.client.post("/GetWordContent", json=WORDS_BODY)

    assert answer.status_code == 500
    assert SECRET not in answer.text
    assert "Traceback" not in answer.text
    assert answer.json() == {"detail": "The RAG engine could not complete the request."}


def test_failed_update_hides_details_and_frees_the_build(tmp_path):
    # H11
    harness = Harness(tmp_path)
    harness.app.state.engine.run_pipeline = lambda mode: (_ for _ in ()).throw(RuntimeError(SECRET))

    answer = harness.client.post("/Update_Collections")

    assert answer.status_code == 500
    assert SECRET not in answer.text
    assert harness.app.state.engine.is_building() is False


def test_engine_starts_without_secrets_and_names_the_missing_key(tmp_path):
    # B5; since Phase 6b the Notion token comes from the database, so its key is the one named
    harness = Harness(tmp_path, settings=Settings(), resource_factory=lambda settings: [create_notion_resource(settings)])

    assert harness.client.post("/Init_RAG").status_code == 202
    harness.wait_for_build()

    log = "".join(path.read_text(encoding="utf-8") for path in (tmp_path / "logs").iterdir())
    assert "resource notion failed: MissingSettingError: FUXI_DB_HOST is not set" in log


def test_failed_update_keeps_the_old_collections_and_answers_an_error(tmp_path):
    # E10
    harness = Harness(tmp_path)
    harness.build_ready()
    harness.resource.error = RuntimeError(SECRET)

    answer = harness.client.post("/Update_Collections")

    assert answer.status_code == 502
    assert answer.json() == {"detail": "The RAG collections could not be updated. The old collections are kept."}
    assert SECRET not in answer.text
    assert harness.stored_documents() == ["note 1"]
    assert harness.client.post("/Init_RAG").json() == {"status": "ready"}


def test_update_with_zero_documents_keeps_the_old_collections(tmp_path):
    # E11
    harness = Harness(tmp_path)
    harness.build_ready()
    harness.resource.count = 0

    answer = harness.client.post("/Update_Collections")

    assert answer.status_code == 502
    assert harness.stored_documents() == ["note 1"]


def test_update_waits_for_content_in_flight_and_new_content_requests_answer_503(tmp_path):
    # H12
    events: list[str] = []
    llm = BlockingLlm(events)
    harness = Harness(tmp_path, resource=NotesResource(events=events), llm=llm)
    harness.build_ready()
    events.clear()
    reader, reader_answers = in_thread(lambda: harness.client.post("/GetWordContent", json=WORDS_BODY))
    assert llm.entered.wait(BUILD_WAIT_SECONDS)

    writer, writer_answers = in_thread(lambda: harness.client.post("/Update_Collections"))
    wait_until(harness.app.state.engine.is_building)
    refused = harness.client.post("/GetWordContent", json=WORDS_BODY)
    reads_while_reader_runs = harness.resource.reads
    llm.release.set()
    reader.join(BUILD_WAIT_SECONDS)
    writer.join(BUILD_WAIT_SECONDS)

    assert refused.status_code == 503
    assert reads_while_reader_runs == 1  # the update has not read yet
    assert reader_answers[0].status_code == 200
    assert writer_answers[0].status_code == 200
    assert events == ["content serendipity", "content gloomy", "resource read"]


def test_init_build_waits_for_content_in_flight(tmp_path):
    # H12
    events: list[str] = []
    llm = BlockingLlm(events)
    harness = Harness(tmp_path, resource=NotesResource(events=events), llm=llm)
    reader, _ = in_thread(lambda: harness.client.post("/GetWordContent", json=WORDS_BODY))
    assert llm.entered.wait(BUILD_WAIT_SECONDS)

    init = harness.client.post("/Init_RAG")
    refused = harness.client.post("/GetWordContent", json=WORDS_BODY)
    reads_while_reader_runs = harness.resource.reads
    llm.release.set()
    reader.join(BUILD_WAIT_SECONDS)
    harness.wait_for_build()

    assert init.status_code == 202
    assert refused.status_code == 503
    assert reads_while_reader_runs == 0
    assert events == ["content serendipity", "content gloomy", "resource read"]


def test_build_that_stopped_partway_is_started_again_from_empty(tmp_path):
    # H13
    harness = Harness(tmp_path)
    partial = open_collection(create_chroma_client(harness.chroma_path), TEXT_COLLECTION_NAME)
    partial.add(ids=["partial"], documents=["half-built note"], embeddings=[[1.0] * 8])

    answer = harness.client.post("/Init_RAG")
    harness.wait_for_build()

    assert answer.status_code == 202
    assert harness.factory_calls == 1
    assert harness.stored_documents() == ["note 1"]
    assert is_build_complete(create_chroma_client(harness.chroma_path))
    assert harness.client.post("/Init_RAG").json() == {"status": "ready"}


@pytest.mark.parametrize("failure", ["zero documents", "failed resource"])
def test_empty_build_is_not_started_again_in_the_same_run(tmp_path, failure):
    # H14
    harness = Harness(tmp_path)
    if failure == "zero documents":
        harness.resource.count = 0
    else:
        harness.resource.error = RuntimeError("source is down")
    harness.build_ready()

    again = harness.client.post("/Init_RAG")

    assert again.status_code == 200
    assert again.json() == {"status": "empty"}
    assert harness.factory_calls == 1


def test_update_after_an_empty_build_allows_ready_again(tmp_path):
    # H14
    harness = Harness(tmp_path)
    harness.resource.count = 0
    harness.build_ready()
    harness.resource.count = 1

    assert harness.client.post("/Update_Collections").status_code == 200
    assert harness.client.post("/Init_RAG").json() == {"status": "ready"}


def test_name_is_returned_exactly_as_sent(tmp_path):
    # H15
    llm = FakeLlm({"gloomy": '{"method":"story","title":"t","content":"c"}'})
    harness = Harness(tmp_path, llm=llm)
    harness.build_ready()

    answer = harness.client.post("/GetWordContent", json={"words": [{"name": "gloomy ", "translation": "kasvetli"}]})

    assert without_timings(answer) == [
        {"name": "gloomy ", "translation": "kasvetli", "content": '{"method":"story","title":"t","content":"c"}'}
    ]
    assert llm.words == ["gloomy"]


def test_duplicate_names_are_generated_and_returned_once(tmp_path):
    # H15
    llm = FakeLlm({"gloomy": "content"})
    harness = Harness(tmp_path, llm=llm)
    harness.build_ready()
    word = {"name": "gloomy", "translation": "kasvetli"}

    answer = harness.client.post("/GetWordContent", json={"words": [word, word]})

    assert without_timings(answer) == [{"name": "gloomy", "translation": "kasvetli", "content": "content"}]
    assert llm.words == ["gloomy"]


def test_failed_create_build_keeps_the_existing_collections(tmp_path):
    # E12
    harness = Harness(tmp_path)
    existing = open_collection(create_chroma_client(harness.chroma_path), TEXT_COLLECTION_NAME)
    existing.add(ids=["existing"], documents=["existing note"], embeddings=[[1.0] * 8])
    harness.resource.error = RuntimeError("source is down")

    harness.build_ready()

    assert harness.stored_documents() == ["existing note"]
    assert harness.client.post("/Init_RAG").json() == {"status": "empty"}


def test_failed_rename_during_update_restores_the_old_collections_and_answers_an_error(tmp_path):
    # E13
    harness = Harness(tmp_path)
    harness.build_ready()
    harness.failing_renames.add(TEXT_COLLECTION_NAME)

    answer = harness.client.post("/Update_Collections")

    assert answer.status_code == 500
    assert answer.json() == {"detail": "The RAG engine could not complete the request."}
    assert harness.stored_documents() == ["note 1"]
    assert harness.client.post("/Init_RAG").json() == {"status": "ready"}
    texts, _ = harness.app.state.engine.rag_client.retrieve("q")
    assert [item.document for item in texts] == ["note 1"]


def failing_refresh():
    raise RuntimeError("refresh broke")


def test_refresh_failure_after_a_successful_update_is_logged_and_answers_200(tmp_path, caplog):
    # H16
    harness = Harness(tmp_path)
    harness.build_ready()
    harness.app.state.engine.rag_client.refresh = failing_refresh

    with caplog.at_level(logging.ERROR, logger="engine"):
        answer = harness.client.post("/Update_Collections")

    assert answer.status_code == 200
    assert answer.json()["status"] == "updated"
    assert "RAG client refresh failed: RuntimeError" in caplog.text


def test_refresh_failure_does_not_hide_the_builds_own_error(tmp_path):
    # H16
    harness = Harness(tmp_path)
    engine_under_test = harness.app.state.engine
    engine_under_test.rag_client.refresh = failing_refresh
    engine_under_test.run_pipeline = lambda mode: (_ for _ in ()).throw(ValueError("build broke"))

    with pytest.raises(ValueError, match="build broke"):
        engine_under_test.update()
    assert engine_under_test.is_building() is False


def test_same_name_with_different_translations_is_generated_and_answered_separately(tmp_path):
    # H17
    llm = FakeLlm({("bank", "banka"): "money content", ("bank", "kıyı"): "river content"})
    harness = Harness(tmp_path, llm=llm)
    harness.build_ready()
    body = {"words": [{"name": "bank", "translation": "banka"}, {"name": "bank", "translation": "kıyı"}]}

    answer = harness.client.post("/GetWordContent", json=body)

    assert without_timings(answer) == [
        {"name": "bank", "translation": "banka", "content": "money content"},
        {"name": "bank", "translation": "kıyı", "content": "river content"},
    ]
    assert llm.pairs == [("bank", "banka"), ("bank", "kıyı")]


def test_translation_is_echoed_exactly_as_sent(tmp_path):
    # H17
    llm = FakeLlm({("bank", "Banka"): "money content"})
    harness = Harness(tmp_path, llm=llm)
    harness.build_ready()
    body = {"words": [{"name": "bank", "translation": " Banka "}]}

    answer = harness.client.post("/GetWordContent", json=body)

    assert without_timings(answer) == [{"name": "bank", "translation": " Banka ", "content": "money content"}]
    assert llm.pairs == [("bank", "Banka")]


def test_failed_build_is_retried_only_after_the_cooldown(tmp_path):
    # H18
    clock = FakeClock()
    harness = Harness(tmp_path, settings=Settings(rebuild_cooldown_minutes=10), clock=clock)
    harness.resource.count = 0
    harness.build_ready()

    clock.now += 10 * SECONDS_PER_MINUTE - 1
    before = harness.client.post("/Init_RAG")
    clock.now += 1
    harness.resource.count = 1
    after = harness.client.post("/Init_RAG")
    harness.wait_for_build()

    assert (before.status_code, before.json()) == (200, {"status": "empty"})
    assert (after.status_code, after.json()) == (202, {"status": "building"})
    assert harness.factory_calls == 2
    assert harness.client.post("/Init_RAG").json() == {"status": "ready"}


def test_zero_cooldown_starts_a_new_build_at_once(tmp_path):
    # H18
    harness = Harness(tmp_path, settings=Settings(rebuild_cooldown_minutes=0), clock=FakeClock())
    harness.resource.count = 0
    harness.build_ready()

    assert harness.client.post("/Init_RAG").status_code == 202
    harness.wait_for_build()
    assert harness.factory_calls == 2


def test_names_differing_only_by_spaces_are_generated_once_and_both_answered(tmp_path):
    # H19
    llm = FakeLlm({"Ephemeral": "content"})
    harness = Harness(tmp_path, llm=llm)
    harness.build_ready()
    body = {"words": [
        {"name": "Ephemeral", "translation": "geçici"},
        {"name": "Ephemeral ", "translation": "geçici"},
    ]}

    answer = harness.client.post("/GetWordContent", json=body)

    assert without_timings(answer) == [
        {"name": "Ephemeral", "translation": "geçici", "content": "content"},
        {"name": "Ephemeral ", "translation": "geçici", "content": "content"},
    ]
    assert llm.words == ["Ephemeral"]


def test_name_length_is_checked_after_trimming(tmp_path):
    # H19
    name = "a" * MAX_NAME_LENGTH
    harness = Harness(tmp_path, llm=FakeLlm({name: "content"}))
    harness.build_ready()

    answer = harness.client.post("/GetWordContent", json={"words": [{"name": f"  {name}  ", "translation": "x"}]})

    assert answer.status_code == 200
    assert without_timings(answer) == [{"name": f"  {name}  ", "translation": "x", "content": "content"}]


def test_default_resources_are_notion_google_drive_the_movies_and_spotify():
    # Phase 5b E1, Phase 5c F1, Phase 6e G1
    resources = engine.default_resources(Settings())

    assert [type(resource) for resource in resources] == [
        NotionResource, GoogleDriveResource, LetterboxdTmdbResource, SpotifyResource
    ]
    assert [(resource.name, resource.kind) for resource in resources] == [
        ("notion", ResourceKind.TEXT),
        ("google_drive", ResourceKind.IMAGE),
        ("letterboxd_tmdb", ResourceKind.TEXT),
        ("spotify", ResourceKind.TEXT),
    ]


def test_engine_starts_without_the_database_settings_and_names_the_key_when_drive_is_read(tmp_path):
    # Phase 5b B3, Phase 6c D15: the Google Drive rows are read from the Settings table at each build
    harness = Harness(tmp_path, settings=Settings(), resource_factory=engine.default_resources)

    assert harness.client.post("/Init_RAG").status_code == 202
    harness.wait_for_build()

    log = "".join(path.read_text(encoding="utf-8") for path in (tmp_path / "logs").iterdir())
    assert "resource google_drive failed: MissingSettingError: FUXI_DB_HOST is not set" in log


def test_drive_photo_data_url_is_answered_unchanged(tmp_path):
    # Phase 5b H1
    content = f'{{"method":"photo","image_url":"data:image/jpeg;base64,{picture_text()}"}}'
    harness = Harness(tmp_path, llm=FakeLlm({"serendipity": content}))
    harness.build_ready()

    answer = harness.client.post("/GetWordContent", json=WORDS_BODY)

    assert answer.status_code == 200
    assert without_timings(answer) == [{"name": "serendipity", "translation": "şans", "content": content}]


def test_missing_google_client_setting_is_reported_without_the_name_and_the_update_goes_on(tmp_path):
    # Phase 5b H2, Phase 6c D8
    resources: list[Resource] = [NotesResource()]
    harness = Harness(tmp_path, resource_factory=lambda settings: list(resources))
    harness.build_ready()
    connected = GoogleDriveRows(refresh_token="1//refresh-token-of-a-test", folder_id="1dRvFolderPhotos00000000000000a")
    resources.append(create_google_drive_resource(harness.dependencies.settings, read_rows=lambda settings: connected))

    answer = harness.client.post("/Update_Collections")

    assert answer.status_code == 200
    assert answer.json()["failed_resources"] == ["google_drive"]
    assert "GOOGLE_CLIENT_ID" not in answer.text
    assert harness.stored_documents() == ["note 2"]  # rebuilt from the sources that worked
    assert harness.client.post("/Init_RAG").json() == {"status": "ready"}


def movies_without_a_token(settings: Settings) -> LetterboxdTmdbResource:
    """A movies resource that has an uploaded list (it is read first) but no TMDB token."""
    csv_text = "Date,Name,Year,Letterboxd URI\n2026-01-05,The Matrix,1999,https://boxd.it/2a1m\n"
    return LetterboxdTmdbResource(liked_films_factory=lambda: csv_text, token_factory=settings.require_tmdb_token)


def test_engine_starts_without_the_movie_settings_and_names_the_key_when_the_movies_are_read(tmp_path):
    # Phase 5c B3
    harness = Harness(tmp_path, settings=Settings(), resource_factory=lambda settings: [movies_without_a_token(settings)])

    assert harness.client.post("/Init_RAG").status_code == 202
    harness.wait_for_build()

    log = "".join(path.read_text(encoding="utf-8") for path in (tmp_path / "logs").iterdir())
    assert "resource letterboxd_tmdb failed: MissingSettingError: RAG_TMDB_TOKEN is not set" in log


def test_engine_names_the_database_key_when_only_the_token_is_set(tmp_path):
    # Phase 5c B3, Phase 6d C7: the liked movies are read from the Settings table
    harness = Harness(
        tmp_path,
        settings=Settings(tmdb_token=SECRET),
        resource_factory=lambda settings: [create_letterboxd_tmdb_resource(settings)],
    )

    assert harness.client.post("/Init_RAG").status_code == 202
    harness.wait_for_build()

    log = "".join(path.read_text(encoding="utf-8") for path in (tmp_path / "logs").iterdir())
    assert "resource letterboxd_tmdb failed: MissingSettingError: FUXI_DB_HOST is not set" in log
    assert SECRET not in log


def test_missing_tmdb_token_is_reported_without_the_name_and_the_update_goes_on(tmp_path):
    # Phase 5c F4
    resources: list[Resource] = [NotesResource()]
    harness = Harness(tmp_path, resource_factory=lambda settings: list(resources))
    harness.build_ready()
    resources.append(movies_without_a_token(harness.dependencies.settings))

    answer = harness.client.post("/Update_Collections")

    assert answer.status_code == 200
    assert answer.json()["failed_resources"] == ["letterboxd_tmdb"]
    assert "RAG_TMDB_TOKEN" not in answer.text
    log = "".join(path.read_text(encoding="utf-8") for path in (tmp_path / "logs").iterdir())
    assert "resource letterboxd_tmdb failed: MissingSettingError: RAG_TMDB_TOKEN is not set" in log
    assert harness.stored_documents() == ["note 2"]  # rebuilt from the sources that worked
    assert harness.client.post("/Init_RAG").json() == {"status": "ready"}


class NamedFakeEmbedder(FakeEmbedder):
    def __init__(self, identity: str, vector: list[float] | None = None):
        super().__init__(vector)
        self.identity = identity


def test_init_builds_again_when_the_stored_vectors_come_from_another_text_model(tmp_path):
    # Phase 8 text model choice: the stored vectors could not be searched with the new model (another size)
    old = Harness(tmp_path, embedders=Embedders(text=NamedFakeEmbedder("model-a"), image=FakeEmbedder()))
    old.build_ready()
    assert old.client.post("/Init_RAG").json() == {"status": "ready"}
    new = Harness(
        tmp_path, embedders=Embedders(text=NamedFakeEmbedder("model-b", [2.0] * 16), image=FakeEmbedder())
    )

    answer = new.client.post("/Init_RAG")

    assert answer.status_code == 202
    assert answer.json() == {"status": "building"}
    new.wait_for_build()
    assert new.factory_calls == 1
    assert new.client.post("/Init_RAG").json() == {"status": "ready"}


def test_get_word_content_returns_the_seconds_of_each_step_ending_with_the_total(tmp_path):
    harness = Harness(tmp_path, llm=FakeLlm({"serendipity": "content"}))
    harness.build_ready()

    timings = harness.client.post("/GetWordContent", json=WORDS_BODY).json()[0]["timings"]

    steps = [timing["step"] for timing in timings]
    assert steps == ["retrieval: text", "retrieval: images", "total"]
    assert all(timing["seconds"] >= 0 for timing in timings)
    assert timings[-1]["seconds"] >= timings[0]["seconds"]


def test_the_engine_reports_how_long_ago_a_request_ended_for_the_background_worker(tmp_path):
    now = [100.0]
    harness = Harness(tmp_path, llm=FakeLlm({"serendipity": "content"}), clock=lambda: now[0])
    engine = harness.app.state.engine
    assert engine.seconds_since_request() == float("inf")
    harness.build_ready()

    harness.client.post("/GetWordContent", json=WORDS_BODY)
    now[0] = 130.0

    assert engine.seconds_since_request() == 30.0
    assert engine.is_ready()


def test_warm_up_models_loads_both_embedders_in_the_background_and_survives_a_failure():
    class Warmable:
        def __init__(self, error=None):
            self.error, self.loaded = error, threading.Event()

        def warm_up(self):
            self.loaded.set()
            if self.error:
                raise self.error

    text, image = Warmable(RuntimeError("no network")), Warmable()

    engine.warm_up_models(Embedders(text=text, image=image))

    assert text.loaded.wait(5) and image.loaded.wait(5)  # the failed text load does not stop the image load
