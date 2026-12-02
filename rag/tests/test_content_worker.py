import uuid

import psycopg

from content_worker import BUSY_SECONDS, IDLE_SECONDS, QUIET_SECONDS, RESERVED_REQUESTS, ContentWorker, EngineNotReadyError, WordToFill
from rag_client import Word

FIRST = WordToFill(uuid.uuid4(), "mighty", "güçlü")
SECOND = WordToFill(uuid.uuid4(), "scarce", "az bulunur")


class FakeStore:
    def __init__(self, words):
        self.words = list(words)
        self.saved = {}
        self.skipped_seen = []

    def next_word(self, skipped):
        self.skipped_seen.append(list(skipped))
        return next((word for word in self.words if word.id not in skipped and word.id not in self.saved), None)

    def save_content(self, word_id, content):
        self.saved[word_id] = content


def make_worker(store, generate=None, ready=True, quiet_for=QUIET_SECONDS + 1, free=12):
    asked = []

    def default_generate(word):
        asked.append(word)
        return f"content of {word.name}"

    worker = ContentWorker(store, generate or default_generate, lambda: ready, lambda: quiet_for, lambda: free)
    return worker, asked


def test_a_step_makes_and_stores_the_content_of_the_next_word():
    store = FakeStore([FIRST, SECOND])
    worker, asked = make_worker(store)

    assert worker.step() == 0.0

    assert asked == [Word("mighty", "güçlü")]
    assert store.saved == {FIRST.id: "content of mighty"}


def test_the_worker_waits_while_requests_are_recent():
    store = FakeStore([FIRST])
    worker, asked = make_worker(store, quiet_for=QUIET_SECONDS - 1)

    assert worker.step() == BUSY_SECONDS
    assert asked == [] and store.saved == {}


def test_the_worker_leaves_a_reserve_of_gemini_requests_to_the_learner():
    store = FakeStore([FIRST])
    worker, asked = make_worker(store, free=RESERVED_REQUESTS)

    assert worker.step() == BUSY_SECONDS
    assert asked == []


def test_the_worker_waits_while_the_collections_are_not_ready_or_no_word_is_left():
    not_ready, _ = make_worker(FakeStore([FIRST]), ready=False)
    nothing_left, _ = make_worker(FakeStore([]))

    assert not_ready.step() == IDLE_SECONDS
    assert nothing_left.step() == IDLE_SECONDS


def test_a_word_whose_generation_failed_is_skipped_afterwards():
    store = FakeStore([FIRST, SECOND])
    worker, _ = make_worker(store, generate=lambda word: None if word.name == "mighty" else "ok")

    worker.step()
    worker.step()

    assert store.saved == {SECOND.id: "ok"}
    assert store.skipped_seen[1] == [FIRST.id]


def test_a_running_build_or_a_database_error_only_makes_the_worker_wait():
    def building(_word):
        raise EngineNotReadyError

    def broken(_skipped):
        raise psycopg.OperationalError("password for user fuxi")

    store = FakeStore([FIRST])
    assert make_worker(store, generate=building)[0].step() == IDLE_SECONDS
    store.next_word = broken
    assert make_worker(store)[0].step() == IDLE_SECONDS
    assert store.saved == {}
