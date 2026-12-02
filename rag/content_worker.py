"""Background generation of Word Content: a word's content is made before its card is shown, so the card only reads it.

The worker takes the Rotation's words without content one at a time and stores each content
in the UserWords table of the User who has the word. Every Gemini call goes through the engine's limiter, so the worker never causes a 429."""

import logging
import threading
import uuid
from collections.abc import Callable
from dataclasses import dataclass
from typing import Protocol

import psycopg

from rag_client import Word
from settings import Settings

CONNECT_TIMEOUT_SECONDS = 10
# The worker waits this long for the Learner's requests to stop, so a request never queues behind the backlog.
QUIET_SECONDS = 15.0
# The worker leaves this many Gemini requests of every minute to the Learner's requests (a word needs up to 3).
RESERVED_REQUESTS = 4
IDLE_SECONDS = 60.0
BUSY_SECONDS = 2.0
THREAD_NAME = "content-worker"

# Only the Words of the Rotation, the longest unseen first: they are the ones the Learner meets next, and the
# few of them keep the worker far below Gemini's daily quota, which the per-minute limiter does not cover.
SELECT_NEXT_WORD = """
SELECT u."Id", w."Name", w."Translation"
FROM "UserWords" u
JOIN "Words" w ON w."Id" = u."WordId"
JOIN "RotatedWords" r ON r."UserWordId" = u."Id"
WHERE (u."Content" IS NULL OR btrim(u."Content") = '') AND NOT (u."Id" = ANY(%s))
ORDER BY r."LastShownDate" NULLS FIRST, w."Name"
LIMIT 1
"""
# A content the Learner's card stored meanwhile is never replaced.
UPDATE_CONTENT = """
UPDATE "UserWords" SET "Content" = %s
WHERE "Id" = %s AND ("Content" IS NULL OR btrim("Content") = '')
"""

logger = logging.getLogger(__name__)


class EngineNotReadyError(Exception):
    """A build or update runs, so no content can be made now."""


@dataclass(frozen=True)
class WordToFill:
    id: uuid.UUID
    name: str
    translation: str


class WordStore(Protocol):
    def next_word(self, skipped: list[uuid.UUID]) -> WordToFill | None: ...

    def save_content(self, word_id: uuid.UUID, content: str) -> None: ...


class PostgresWordStore:
    """The UserWords table of the FuXi database; it is written only to fill a content that is still empty."""

    def __init__(self, settings: Settings) -> None:
        self._settings = settings

    def _connect(self) -> psycopg.Connection:
        database = self._settings.require_database()
        return psycopg.connect(
            host=database.host,
            port=database.port,
            dbname=database.name,
            user=database.user,
            password=database.password,
            connect_timeout=CONNECT_TIMEOUT_SECONDS,
        )

    def next_word(self, skipped: list[uuid.UUID]) -> WordToFill | None:
        with self._connect() as connection:
            row = connection.execute(SELECT_NEXT_WORD, (skipped,)).fetchone()
        return None if row is None else WordToFill(row[0], row[1].strip(), row[2].strip())

    def save_content(self, word_id: uuid.UUID, content: str) -> None:
        with self._connect() as connection:
            connection.execute(UPDATE_CONTENT, (content, word_id))


class ContentWorker:
    """Fills one word per step. Steps return how long to wait before the next one."""

    def __init__(
        self,
        store: WordStore,
        generate: Callable[[Word], str | None],
        is_ready: Callable[[], bool],
        seconds_since_request: Callable[[], float],
        free_requests: Callable[[], int],
    ) -> None:
        self._store = store
        self._generate = generate
        self._is_ready = is_ready
        self._seconds_since_request = seconds_since_request
        self._free_requests = free_requests
        # Words whose generation failed in this run are not tried again until the engine restarts.
        self._failed: list[uuid.UUID] = []
        self._stopped = threading.Event()
        self._thread: threading.Thread | None = None

    def start(self) -> None:
        self._thread = threading.Thread(target=self._run, name=THREAD_NAME, daemon=True)
        self._thread.start()

    def stop(self) -> None:
        self._stopped.set()

    def _run(self) -> None:
        while not self._stopped.is_set():
            self._stopped.wait(self.step())

    def step(self) -> float:
        if self._seconds_since_request() < QUIET_SECONDS or self._free_requests() <= RESERVED_REQUESTS:
            return BUSY_SECONDS
        try:
            if not self._is_ready():
                return IDLE_SECONDS
            word = self._store.next_word(self._failed)
            if word is None:
                return IDLE_SECONDS
            content = self._generate(Word(word.name, word.translation))
            if content:
                self._store.save_content(word.id, content)
            else:
                self._failed.append(word.id)
            return 0.0
        except EngineNotReadyError:
            return IDLE_SECONDS
        except psycopg.Error as error:
            # psycopg's message can name the host and the user; only the error type is kept.
            logger.warning("Content worker database error: %s", type(error).__name__)
            return IDLE_SECONDS
        except Exception as error:
            logger.warning("Content worker step failed: %s: %s", type(error).__name__, error)
            return IDLE_SECONDS
