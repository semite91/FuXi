"""LLM calls for the Word Content of one word: NVIDIA first, Gemini when NVIDIA is not set or fails."""

import json
import logging
import random
import re
import threading
import time
from collections.abc import Callable, Sequence
from pathlib import Path
from typing import Any

from google import genai
from google.genai import errors, types

from base import METADATA_NAME, METADATA_PATH, RetrievedItem
from resources.http_retry import MIN_SERVER_ERROR_STATUS, RATE_LIMITED_STATUS, ReadStats, Wait, backoff_seconds, call_with_retry
from settings import REPO_ROOT, Settings
from nvidia_client import NvidiaClient
from rate_limiter import RequestLimiter
from step_timer import record, timed_step
from web_finders import OpenverseImageFinder, SpotifySongFinder

PROMPTS_DIR = REPO_ROOT / "prompts"
TEXT_PROMPT_FILE = "llm.txt"
SUGGEST_PROMPT_FILE = "llm_suggest.txt"
EXAMPLE_PROMPT_FILE = "llm_example.txt"
PROMPT_ENCODING = "utf-8"

STORY = "story"
# Not one of METHODS: it is never chosen, only tried last when two methods failed.
EXAMPLE = "example"
QUOTE = "quote"
FILM_REFERENCE = "film reference"
PHOTO = "photo"
MUSIC = "music"
TEXT_METHODS = (STORY, QUOTE, FILM_REFERENCE)
WEB_METHODS = (PHOTO, MUSIC)
METHODS = TEXT_METHODS + WEB_METHODS
MAX_METHOD_ATTEMPTS = 2

JSON_MIME_TYPE = "application/json"
COMPACT_JSON_SEPARATORS = (",", ":")
SUCCESS_STATUS = "success"
# Drive images are sent to Gemini with the image_url "drive:<n>", n being the image's 1-based place in the results.
DRIVE_IMAGE_URL_FORMAT = "drive:{position}"
DRIVE_IMAGE_URL_PATTERN = re.compile(r"drive:(\d+)")
FIRST_IMAGE_POSITION = 1
JPEG_DATA_URL_FORMAT = "data:image/jpeg;base64,{data}"
QUERY_FORMAT = "{word}: {meaning}"
CODE_FENCE_PATTERN = re.compile(r"^```(?:json)?\s*|\s*```$", re.IGNORECASE)
METHOD_SEPARATOR_PATTERN = re.compile(r"[\s_\-]+")

TEXT_FIELDS = ("title", "content")
SOURCE_REFERENCE_FIELD = "source_reference"
# The free Gemini tier allows 15 requests a minute; staying under it means no call is ever answered 429.
GEMINI_REQUESTS_PER_MINUTE = 12
SECONDS_PER_MINUTE = 60.0
# build.nvidia.com allows about 40 requests a minute on a free key; 30 are used.
NVIDIA_REQUESTS_PER_MINUTE = 30
# A limiter wait shorter than this is not worth a step in the timings.
MIN_RECORDED_WAIT_SECONDS = 0.01
# A Gemini call this slow is logged with its retries.
SLOW_CALL_SECONDS = 8.0
IMAGE_URL_FIELD = "image_url"
SONG_URL_FIELD = "song_url"
IMAGE_QUERY_FIELD = "image_query"
SONG_TITLE_FIELD = "song_title"
ARTIST_FIELD = "artist"

logger = logging.getLogger(__name__)

GeminiClientFactory = Callable[[], Any]
CLOSED_CLIENT_MESSAGE = "client has been closed"


def gemini_retry_wait(error: Exception, attempt: int) -> Wait | None:
    """Gemini answers 429 (quota) and 5xx (503 high demand) for a moment only: wait, backing off, and ask again."""
    if isinstance(error, errors.APIError) and (error.code == RATE_LIMITED_STATUS or error.code >= MIN_SERVER_ERROR_STATUS):
        return Wait(backoff_seconds(attempt), rate_limited=error.code == RATE_LIMITED_STATUS)
    if _is_closed_client(error):
        return Wait(backoff_seconds(attempt), rate_limited=False)
    return None


def _is_closed_client(error: Exception) -> bool:
    """httpx raises this RuntimeError for every call on a client that was closed."""
    return isinstance(error, RuntimeError) and CLOSED_CLIENT_MESSAGE in str(error)


class MethodFailedError(Exception):
    """Gemini's answer cannot be used as Word Content."""


class LlmClient:
    def __init__(
        self,
        settings: Settings,
        gemini_client_factory: GeminiClientFactory | None = None,
        random_source: Any = None,
        prompts_dir: Path = PROMPTS_DIR,
        sleep: Callable[[float], None] = time.sleep,
        song_finder: Any = None,
        image_finder: Any = None,
        limiter: RequestLimiter | None = None,
        nvidia_client: NvidiaClient | None = None,
        nvidia_limiter: RequestLimiter | None = None,
    ) -> None:
        self._sleep = sleep
        self._limiter = limiter or RequestLimiter(GEMINI_REQUESTS_PER_MINUTE, SECONDS_PER_MINUTE)
        self._nvidia = nvidia_client or NvidiaClient(settings)
        self._nvidia_limiter = nvidia_limiter or RequestLimiter(NVIDIA_REQUESTS_PER_MINUTE, SECONDS_PER_MINUTE)
        self._song_finder = song_finder or SpotifySongFinder(settings)
        self._image_finder = image_finder or OpenverseImageFinder()
        self._settings = settings
        self._gemini_client_factory = gemini_client_factory or (
            lambda: genai.Client(api_key=settings.require_gemini_api_key())
        )
        self._gemini_client: Any = None
        self._random = random_source or random.SystemRandom()
        self._prompts_dir = prompts_dir
        self._prompts: dict[str, str] = {}
        self._prompts_lock = threading.Lock()

    def free_requests(self) -> int:
        """How many requests of the first provider could start now without waiting for its limiter."""
        return (self._nvidia_limiter if self._nvidia.is_configured else self._limiter).free_requests()

    def gemini_client(self) -> Any:
        """Created on first use, so a missing key fails only when Gemini is needed."""
        if self._gemini_client is None:
            self._gemini_client = self._gemini_client_factory()
        return self._gemini_client

    def prompt(self, prompt_file: str) -> str:
        """The prompt text; each file is read on its own first use and kept, so a missing file breaks only its calls."""
        with self._prompts_lock:
            if prompt_file not in self._prompts:
                self._prompts[prompt_file] = (self._prompts_dir / prompt_file).read_text(encoding=PROMPT_ENCODING)
            return self._prompts[prompt_file]

    @staticmethod
    def build_search_queries(word: str, meaning: str) -> list[str]:
        """The word, its meaning and both together, searched by the local embedders: no Gemini call, so no wait."""
        return list(dict.fromkeys(query for query in (word, meaning, QUERY_FORMAT.format(word=word, meaning=meaning)) if query.strip()))

    def generate(
        self,
        word: str,
        meaning: str,
        text_results: Sequence[RetrievedItem],
        image_results: Sequence[RetrievedItem],
    ) -> str | None:
        """Word Content as a compact JSON string. When two attempts fail, a plain example sentence is asked for; None when that fails too.

        An attempt offers Gemini a set of methods that retrieval has evidence for: all the text methods when text was found
        (Gemini picks the one the text suits, so a method that does not fit costs no call), photo when Drive images were found.
        Music and the web photo are tried when nothing was found or the found ones failed. Attempts use the same retrieved
        results, so a retry costs one Gemini call."""
        tried: set[tuple[str, ...]] = set()
        for _ in range(MAX_METHOD_ATTEMPTS):
            options = _candidate_options(text_results, image_results, tried)
            if not options:
                break
            option = self._random.choice(options)
            tried.add(option)
            try:
                context = _build_context(text_results, image_results)
                content = self._generate_with_method(word, meaning, option, context, image_results)
                return json.dumps(content, ensure_ascii=False, separators=COMPACT_JSON_SEPARATORS)
            except Exception as error:
                logger.warning("Methods %s for %s failed: %s", "/".join(option), word, _describe(error))
        return self._example_content(word, meaning)

    def _example_content(self, word: str, meaning: str) -> str | None:
        """The last fallback: a plain example sentence from Gemini alone, so a card is not left without content."""
        try:
            answer = self._ask(EXAMPLE_PROMPT_FILE, {"word": word, "meaning": meaning})
            content = _text_content(EXAMPLE, _checked_memory_aid((EXAMPLE,), answer)[1])
            return json.dumps(content, ensure_ascii=False, separators=COMPACT_JSON_SEPARATORS)
        except Exception as error:
            logger.warning("Method %s for %s failed: %s", EXAMPLE, word, _describe(error))
            return None

    def _generate_with_method(
        self,
        word: str,
        meaning: str,
        option: tuple[str, ...],
        context: dict[str, Any],
        image_results: Sequence[RetrievedItem],
    ) -> dict[str, Any]:
        payload = {"word": word, "meaning": meaning, "available_methods": list(option), "retrieved_context": context}
        answer = self._ask(SUGGEST_PROMPT_FILE if option[0] in WEB_METHODS else TEXT_PROMPT_FILE, payload)
        method, memory_aid = _checked_memory_aid(option, answer)
        if method == PHOTO:
            return {"method": method, IMAGE_URL_FIELD: self._photo_url(memory_aid, image_results)}
        if method == MUSIC:
            return self._music_content(memory_aid)
        return _text_content(method, memory_aid)

    def _photo_url(self, memory_aid: dict[str, Any], image_results: Sequence[RetrievedItem]) -> str:
        """The Learner's own Drive image when Gemini chose one; otherwise the first web image found for its phrase."""
        reference = memory_aid.get(IMAGE_URL_FIELD)
        if isinstance(reference, str) and DRIVE_IMAGE_URL_PATTERN.fullmatch(reference.strip()):
            return _drive_image(reference.strip(), image_results)
        with timed_step("openverse image search"):
            url = self._image_finder.find_image(_text(memory_aid, IMAGE_QUERY_FIELD))
        if url is None:
            raise MethodFailedError("no web image was found")
        return url

    def _music_content(self, memory_aid: dict[str, Any]) -> dict[str, Any]:
        """A song Gemini named, as Spotify has it; the lyrics are never quoted."""
        with timed_step("spotify song search"):
            song = self._song_finder.find_song(_text(memory_aid, SONG_TITLE_FIELD), _text(memory_aid, ARTIST_FIELD))
        if song is None:
            raise MethodFailedError("the song was not found on Spotify")
        return {
            "method": MUSIC,
            "song_title": song.title,
            "artist": song.artist,
            SONG_URL_FIELD: song.url,
            "lyrics_excerpt": None,
        }

    def _ask(self, prompt_file: str, payload: dict[str, Any]) -> dict[str, Any]:
        """NVIDIA answers first; when it is not set, is rate limited or fails, Gemini answers the same question."""
        contents = json.dumps(payload, ensure_ascii=False)
        if self._nvidia.is_configured:
            try:
                return _parse_json_object(self._ask_nvidia(prompt_file, contents))
            except Exception as error:
                logger.warning("NVIDIA call %s failed, Gemini answers: %s", prompt_file, _describe(error))
        return _parse_json_object(self._ask_gemini(prompt_file, contents))

    def _ask_nvidia(self, prompt_file: str, contents: str) -> str | None:
        waited = self._nvidia_limiter.acquire()
        if waited >= MIN_RECORDED_WAIT_SECONDS:
            record("nvidia: limiter wait", waited)
        with timed_step(f"nvidia: {prompt_file}"):
            return self._nvidia.complete(self.prompt(prompt_file), contents)

    def _ask_gemini(self, prompt_file: str, contents: str) -> str | None:
        config = self._config(prompt_file)
        stats = ReadStats()
        started = time.monotonic()
        try:
            response = call_with_retry(
                lambda: self._generate_content(contents, config), gemini_retry_wait, stats, self._sleep
            )
        finally:
            seconds = time.monotonic() - started
            record(f"gemini: {prompt_file}", seconds)
            if stats.rate_limit_waits:
                record(f"gemini: {prompt_file} rate limit waits", stats.rate_limit_seconds)
            self._log_slow_call(prompt_file, stats, seconds)
        return response.text

    @staticmethod
    def _log_slow_call(prompt_file: str, stats: ReadStats, seconds: float) -> None:
        """A call that waited or took long says why: how many requests it made and how long it waited."""
        if stats.rate_limit_waits or stats.network_retries or seconds >= SLOW_CALL_SECONDS:
            logger.warning(
                "Gemini call %s took %.1f s: %d requests, %d rate limit waits (%.1f s), %d other retries",
                prompt_file, seconds, stats.calls, stats.rate_limit_waits, stats.rate_limit_seconds, stats.network_retries,
            )

    def _generate_content(self, contents: str, config: types.GenerateContentConfig) -> Any:
        """A closed client is dropped, so the retry of this call builds a new one."""
        waited = self._limiter.acquire()
        if waited >= MIN_RECORDED_WAIT_SECONDS:
            record("gemini: limiter wait", waited)
        try:
            return self.gemini_client().models.generate_content(
                model=self._settings.gemini_model, contents=contents, config=config
            )
        except RuntimeError as error:
            if _is_closed_client(error):
                logger.warning("The Gemini client was closed; a new one is made for the next try")
                self._gemini_client = None
            raise

    def _config(self, prompt_file: str) -> types.GenerateContentConfig:
        return types.GenerateContentConfig(
            system_instruction=self.prompt(prompt_file), response_mime_type=JSON_MIME_TYPE
        )


def _candidate_options(
    text_results: Sequence[RetrievedItem], image_results: Sequence[RetrievedItem], tried: set[tuple[str, ...]]
) -> list[tuple[str, ...]]:
    """The method sets retrieval has evidence for come first: the text methods together for found text, photo for found images.
    The web methods, which need a lookup that can fail, are used when there is no evidence or all of it was tried."""
    evidence = [TEXT_METHODS] if text_results else []
    if image_results:
        evidence.append((PHOTO,))
    untried_evidence = [option for option in evidence if option not in tried]
    return untried_evidence or [(method,) for method in WEB_METHODS if (method,) not in tried]


def _build_context(
    text_results: Sequence[RetrievedItem], image_results: Sequence[RetrievedItem]
) -> dict[str, list[dict[str, Any]]]:
    return {
        "texts": [
            {"document": item.document, "name": item.metadata.get(METADATA_NAME), "path": item.metadata.get(METADATA_PATH)}
            for item in text_results
        ],
        # Image documents are Base64 data, so only a drive: URL, the name and the path are sent.
        "images": [
            {
                IMAGE_URL_FIELD: DRIVE_IMAGE_URL_FORMAT.format(position=position),
                "name": item.metadata.get(METADATA_NAME),
                "path": item.metadata.get(METADATA_PATH),
            }
            for position, item in enumerate(image_results, start=FIRST_IMAGE_POSITION)
        ],
    }


def _parse_json_object(text: str | None) -> dict[str, Any]:
    cleaned = CODE_FENCE_PATTERN.sub("", (text or "").strip())
    if not cleaned:
        raise MethodFailedError("empty answer")
    try:
        answer = json.loads(cleaned)
    except json.JSONDecodeError as error:
        raise MethodFailedError("answer is not JSON") from error
    if not isinstance(answer, dict):
        raise MethodFailedError("answer is not a JSON object")
    return answer


def _checked_memory_aid(methods: Sequence[str], answer: dict[str, Any]) -> tuple[str, dict[str, Any]]:
    """The method Gemini chose among the offered ones, under its canonical name, with its memory aid."""
    if answer.get("status") != SUCCESS_STATUS:
        raise MethodFailedError(f"status {answer.get('status')}")
    returned = _normalize_method(answer.get("method"))
    method = next((offered for offered in methods if _normalize_method(offered) == returned), None)
    if method is None:
        raise MethodFailedError(f"returned method {answer.get('method')}")
    memory_aid = answer.get("memory_aid")
    if not isinstance(memory_aid, dict):
        raise MethodFailedError("memory_aid is missing")
    return method, memory_aid


def _text_content(method: str, memory_aid: dict[str, Any]) -> dict[str, Any]:
    reference = memory_aid.get(SOURCE_REFERENCE_FIELD)
    return {
        "method": method,
        **{name: _text(memory_aid, name) for name in TEXT_FIELDS},
        SOURCE_REFERENCE_FIELD: reference if isinstance(reference, str) and reference else None,
    }


def _normalize_method(method: Any) -> str:
    """'Film_Reference', 'film-reference' and 'film reference' are the same method."""
    if not isinstance(method, str):
        return ""
    return METHOD_SEPARATOR_PATTERN.sub(" ", method).strip().lower()


def _text(memory_aid: dict[str, Any], name: str) -> str:
    value = memory_aid.get(name)
    if not isinstance(value, str) or not value.strip():
        raise MethodFailedError(f"{name} is missing")
    return value.strip()


def _drive_image(reference: str, image_results: Sequence[RetrievedItem]) -> str:
    """A "drive:<n>" reference becomes that sent image's JPEG data URL."""
    match = DRIVE_IMAGE_URL_PATTERN.fullmatch(reference)
    position = int(match.group(1)) if match else 0
    if not FIRST_IMAGE_POSITION <= position <= len(image_results):
        raise MethodFailedError(f"{IMAGE_URL_FIELD} refers to an image that was not sent")
    return JPEG_DATA_URL_FORMAT.format(data=image_results[position - FIRST_IMAGE_POSITION].document)


def _describe(error: Exception) -> str:
    """Short error text for logs: type and message, never a stack trace."""
    return f"{type(error).__name__}: {error}"
