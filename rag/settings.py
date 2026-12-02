"""RAG engine settings, read from the process environment and the root .env file."""

import os
from collections.abc import Mapping
from dataclasses import dataclass, field
from pathlib import Path

from dotenv import dotenv_values

from embedders import (
    AUTO_DEVICE,
    DEFAULT_MAX_SEQ_LENGTH,
    DEVICE_CHOICES,
    DTYPE_CHOICES,
    FLOAT32,
    SPECIAL_TOKENS_MARGIN,
    TEXT_MODEL_ID,
    text_model_spec,
)

RAG_DIR = Path(__file__).resolve().parent
REPO_ROOT = RAG_DIR.parent
ROOT_ENV_PATH = REPO_ROOT / ".env"
TEST_ENV_PATH = REPO_ROOT / ".env.test"

DB_HOST_KEY = "FUXI_DB_HOST"
DB_PORT_KEY = "FUXI_DB_PORT"
DB_NAME_KEY = "FUXI_DB_NAME"
DB_USER_KEY = "FUXI_DB_USER"
DB_PASSWORD_KEY = "FUXI_DB_PASSWORD"
GEMINI_API_KEY_KEY = "RAG_GEMINI_API_KEY"
# The Google sign-in client, the same keys the API reads; the engine uses them to refresh the Drive token.
GOOGLE_CLIENT_ID_KEY = "GOOGLE_CLIENT_ID"
GOOGLE_CLIENT_SECRET_KEY = "GOOGLE_CLIENT_SECRET"
# The Spotify sign-in client, the same keys the API reads; the engine uses them to refresh the Spotify token.
SPOTIFY_CLIENT_ID_KEY = "SPOTIFY_CLIENT_ID"
SPOTIFY_CLIENT_SECRET_KEY = "SPOTIFY_CLIENT_SECRET"
TMDB_TOKEN_KEY = "RAG_TMDB_TOKEN"
GEMINI_MODEL_KEY = "RAG_GEMINI_MODEL"
NVIDIA_API_KEY_KEY = "RAG_NVIDIA_API_KEY"
NVIDIA_MODEL_KEY = "RAG_NVIDIA_MODEL"
TEXT_THRESHOLD_KEY = "RAG_TEXT_THRESHOLD"
IMAGE_THRESHOLD_KEY = "RAG_IMAGE_THRESHOLD"
BATCH_SIZE_KEY = "RAG_BATCH_SIZE"
MAX_NOTION_PAGES_KEY = "RAG_MAX_NOTION_PAGES"
MAX_DRIVE_IMAGES_KEY = "RAG_MAX_DRIVE_IMAGES"
EMBEDDING_DEVICE_KEY = "RAG_EMBEDDING_DEVICE"
EMBEDDING_DTYPE_KEY = "RAG_EMBEDDING_DTYPE"
MAX_SEQ_LENGTH_KEY = "RAG_MAX_SEQ_LENGTH"
TEXT_MODEL_KEY = "RAG_TEXT_MODEL"
LIVE_TESTS_KEY = "RAG_LIVE_TESTS"
CORS_ORIGINS_KEY = "FUXI_CORS_ORIGINS"
REBUILD_COOLDOWN_MINUTES_KEY = "RAG_REBUILD_COOLDOWN_MINUTES"
DB_KEYS = (DB_HOST_KEY, DB_PORT_KEY, DB_NAME_KEY, DB_USER_KEY, DB_PASSWORD_KEY)

DEFAULT_GEMINI_MODEL = "gemini-3.8-flash"
DEFAULT_NVIDIA_MODEL = "nvidia/nemotron-3.5-bolt-e4b"
DEFAULT_TEXT_THRESHOLD = 0.5
DEFAULT_IMAGE_THRESHOLD = 0.25
DEFAULT_BATCH_SIZE = 8
# Most Notion pages read and Google Drive images embedded by one create or update; the rest wait for the next update.
DEFAULT_MAX_NOTION_PAGES = 125
DEFAULT_MAX_DRIVE_IMAGES = 250
MIN_THRESHOLD = 0.0
MAX_THRESHOLD = 1.0
MIN_BATCH_SIZE = 1
MIN_MAX_SEQ_LENGTH = 16
DEFAULT_REBUILD_COOLDOWN_MINUTES = 10.0
MIN_REBUILD_COOLDOWN_MINUTES = 0.0

TRUE_VALUE = "true"
LIST_SEPARATOR = ","
ENV_FILE_ENCODING = "utf-8"


class SettingsError(ValueError):
    """A setting has an invalid value."""


class MissingSettingError(RuntimeError):
    """A required setting is used but has no value."""


@dataclass(frozen=True)
class DatabaseSettings:
    """Where the FuXi PostgreSQL database is, from the same FUXI_DB_* keys the API reads."""

    host: str
    port: int
    name: str
    user: str
    password: str = field(repr=False)


@dataclass(frozen=True)
class Settings:
    gemini_model: str = DEFAULT_GEMINI_MODEL
    nvidia_model: str = DEFAULT_NVIDIA_MODEL
    text_threshold: float = DEFAULT_TEXT_THRESHOLD
    image_threshold: float = DEFAULT_IMAGE_THRESHOLD
    # Documents per embedding batch, and texts per forward pass of the models.
    batch_size: int = DEFAULT_BATCH_SIZE
    max_notion_pages: int = DEFAULT_MAX_NOTION_PAGES
    max_drive_images: int = DEFAULT_MAX_DRIVE_IMAGES
    # auto (GPU only when torch can run it, else CPU), cpu or cuda; float32, float16 or bfloat16; tokens of the text model.
    embedding_device: str = AUTO_DEVICE
    embedding_dtype: str = FLOAT32
    max_seq_length: int = DEFAULT_MAX_SEQ_LENGTH
    # The text model (another model changes the vector size: every stored text vector is built again).
    text_model: str = TEXT_MODEL_ID
    live_tests: bool = False
    cors_origins: tuple[str, ...] = ()
    # After a failed or empty build, Init_RAG answers empty for this long before it builds again.
    rebuild_cooldown_minutes: float = DEFAULT_REBUILD_COOLDOWN_MINUTES
    # The FUXI_DB_* values as written; require_database checks them when they are used.
    # hash=False: a dict cannot be hashed; equal Settings still compare these values.
    database_values: Mapping[str, str | None] = field(default_factory=dict, repr=False, hash=False)
    gemini_api_key: str | None = field(default=None, repr=False)
    # The first provider of the Word Content when set; Gemini answers when it is not set or fails.
    nvidia_api_key: str | None = field(default=None, repr=False)
    google_client_id: str | None = field(default=None, repr=False)
    google_client_secret: str | None = field(default=None, repr=False)
    spotify_client_id: str | None = field(default=None, repr=False)
    spotify_client_secret: str | None = field(default=None, repr=False)
    tmdb_token: str | None = field(default=None, repr=False)

    def require_database(self) -> DatabaseSettings:
        """The FuXi database; it holds the Settings table with the Notion, Google Drive, Spotify and Letterboxd rows."""
        # Checked in .env order, so the first missing key is the one named.
        host, raw_port, name, user, password = (_require(self.database_values.get(key), key) for key in DB_KEYS)
        try:
            port = int(raw_port)
        except ValueError as error:
            raise SettingsError(f"{DB_PORT_KEY} must be a whole number") from error
        return DatabaseSettings(host=host, port=port, name=name, user=user, password=password)

    def require_gemini_api_key(self) -> str:
        return _require(self.gemini_api_key, GEMINI_API_KEY_KEY)

    def require_google_client(self) -> tuple[str, str]:
        """The Google client ID and secret, in .env order, so the first missing key is the one named."""
        return _require(self.google_client_id, GOOGLE_CLIENT_ID_KEY), _require(self.google_client_secret, GOOGLE_CLIENT_SECRET_KEY)

    def require_spotify_client(self) -> tuple[str, str]:
        """The Spotify client ID and secret, in .env order, so the first missing key is the one named."""
        return (
            _require(self.spotify_client_id, SPOTIFY_CLIENT_ID_KEY),
            _require(self.spotify_client_secret, SPOTIFY_CLIENT_SECRET_KEY),
        )

    def require_tmdb_token(self) -> str:
        return _require(self.tmdb_token, TMDB_TOKEN_KEY)


def load_settings(
    env_path: Path = ROOT_ENV_PATH, environ: Mapping[str, str] | None = None
) -> Settings:
    """Read settings; process environment values win over the .env file."""
    values = {**read_env_file(env_path), **(os.environ if environ is None else environ)}
    text_model = _text(values, TEXT_MODEL_KEY) or TEXT_MODEL_ID
    return Settings(
        database_values={key: _text(values, key) for key in DB_KEYS},
        gemini_api_key=_text(values, GEMINI_API_KEY_KEY),
        nvidia_api_key=_text(values, NVIDIA_API_KEY_KEY),
        google_client_id=_text(values, GOOGLE_CLIENT_ID_KEY),
        google_client_secret=_text(values, GOOGLE_CLIENT_SECRET_KEY),
        spotify_client_id=_text(values, SPOTIFY_CLIENT_ID_KEY),
        spotify_client_secret=_text(values, SPOTIFY_CLIENT_SECRET_KEY),
        tmdb_token=_text(values, TMDB_TOKEN_KEY),
        gemini_model=_text(values, GEMINI_MODEL_KEY) or DEFAULT_GEMINI_MODEL,
        nvidia_model=_text(values, NVIDIA_MODEL_KEY) or DEFAULT_NVIDIA_MODEL,
        text_threshold=_threshold(values, TEXT_THRESHOLD_KEY, text_model_spec(text_model).default_threshold),
        image_threshold=_threshold(values, IMAGE_THRESHOLD_KEY, DEFAULT_IMAGE_THRESHOLD),
        batch_size=_batch_size(values),
        max_notion_pages=_whole_number(values, MAX_NOTION_PAGES_KEY, DEFAULT_MAX_NOTION_PAGES),
        max_drive_images=_whole_number(values, MAX_DRIVE_IMAGES_KEY, DEFAULT_MAX_DRIVE_IMAGES),
        embedding_device=_choice(values, EMBEDDING_DEVICE_KEY, DEVICE_CHOICES, AUTO_DEVICE),
        embedding_dtype=_choice(values, EMBEDDING_DTYPE_KEY, DTYPE_CHOICES, FLOAT32),
        max_seq_length=_max_seq_length(values),
        text_model=text_model,
        live_tests=(_text(values, LIVE_TESTS_KEY) or "").lower() == TRUE_VALUE,
        cors_origins=_list(values, CORS_ORIGINS_KEY),
        rebuild_cooldown_minutes=_rebuild_cooldown_minutes(values),
    )


def read_env_file(env_path: Path) -> dict[str, str]:
    """The .env values (python-dotenv: comments, quotes, export lines); a key without a value is left out."""
    if not env_path.is_file():
        return {}
    values = dotenv_values(env_path, interpolate=False, encoding=ENV_FILE_ENCODING)
    return {key: value for key, value in values.items() if value is not None}


def _require(value: str | None, key: str) -> str:
    if not value:
        raise MissingSettingError(f"{key} is not set")
    return value


def _text(values: Mapping[str, str], key: str) -> str | None:
    value = values.get(key, "").strip()
    return value or None


def _threshold(values: Mapping[str, str], key: str, default: float) -> float:
    raw = _text(values, key)
    if raw is None:
        return default
    try:
        threshold = float(raw)
    except ValueError as error:
        raise SettingsError(f"{key} must be a number from 0 to 1") from error
    if not MIN_THRESHOLD <= threshold <= MAX_THRESHOLD:
        raise SettingsError(f"{key} must be a number from 0 to 1")
    return threshold


def _whole_number(values: Mapping[str, str], key: str, default: int) -> int:
    """A whole number of at least 1; the default when the key is empty."""
    raw = _text(values, key)
    if raw is None:
        return default
    try:
        number = int(raw)
    except ValueError as error:
        raise SettingsError(f"{key} must be a whole number of at least 1") from error
    if number < 1:
        raise SettingsError(f"{key} must be a whole number of at least 1")
    return number


def _batch_size(values: Mapping[str, str]) -> int:
    raw = _text(values, BATCH_SIZE_KEY)
    if raw is None:
        return DEFAULT_BATCH_SIZE
    try:
        batch_size = int(raw)
    except ValueError as error:
        raise SettingsError(f"{BATCH_SIZE_KEY} must be a whole number of at least 1") from error
    if batch_size < MIN_BATCH_SIZE:
        raise SettingsError(f"{BATCH_SIZE_KEY} must be a whole number of at least 1")
    return batch_size


def _choice(values: Mapping[str, str], key: str, choices: tuple[str, ...], default: str) -> str:
    raw = (_text(values, key) or default).lower()
    if raw not in choices:
        raise SettingsError(f"{key} must be one of: {', '.join(choices)}")
    return raw


def _max_seq_length(values: Mapping[str, str]) -> int:
    message = f"{MAX_SEQ_LENGTH_KEY} must be a whole number of tokens, at least {MIN_MAX_SEQ_LENGTH}"
    raw = _text(values, MAX_SEQ_LENGTH_KEY)
    if raw is None:
        return DEFAULT_MAX_SEQ_LENGTH
    try:
        length = int(raw)
    except ValueError as error:
        raise SettingsError(message) from error
    if length < MIN_MAX_SEQ_LENGTH + SPECIAL_TOKENS_MARGIN:
        raise SettingsError(message)
    return length


def _rebuild_cooldown_minutes(values: Mapping[str, str]) -> float:
    raw = _text(values, REBUILD_COOLDOWN_MINUTES_KEY)
    if raw is None:
        return DEFAULT_REBUILD_COOLDOWN_MINUTES
    message = f"{REBUILD_COOLDOWN_MINUTES_KEY} must be a number of minutes, at least 0"
    try:
        minutes = float(raw)
    except ValueError as error:
        raise SettingsError(message) from error
    if not minutes >= MIN_REBUILD_COOLDOWN_MINUTES:  # also rejects nan
        raise SettingsError(message)
    return minutes


def _list(values: Mapping[str, str], key: str) -> tuple[str, ...]:
    raw = _text(values, key) or ""
    return tuple(item.strip() for item in raw.split(LIST_SEPARATOR) if item.strip())
