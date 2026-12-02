"""NVIDIA chat completions (build.nvidia.com, OpenAI compatible) over HTTP: the first provider of the Word Content; Gemini answers when NVIDIA cannot."""

from collections.abc import Callable
from typing import Any

import httpx

from resources.http_retry import bearer_header, create_http_client
from settings import Settings

NVIDIA_URL = "https://integrate.api.nvidia.com/v1/chat/completions"
SYSTEM_ROLE = "system"
USER_ROLE = "user"

HttpClientFactory = Callable[[], httpx.Client]


class NvidiaClient:
    def __init__(self, settings: Settings, http_client_factory: HttpClientFactory = create_http_client) -> None:
        self._settings = settings
        self._http_client_factory = http_client_factory
        self._http_client: httpx.Client | None = None

    @property
    def is_configured(self) -> bool:
        return bool(self._settings.nvidia_api_key)

    def complete(self, system_prompt: str, contents: str) -> str:
        """The model's answer text; an HTTP error status raises httpx.HTTPStatusError."""
        if self._http_client is None:
            self._http_client = self._http_client_factory()
        response = self._http_client.post(
            NVIDIA_URL,
            headers=bearer_header(self._settings.nvidia_api_key or ""),
            json={
                "model": self._settings.nvidia_model,
                "messages": [
                    {"role": SYSTEM_ROLE, "content": system_prompt},
                    {"role": USER_ROLE, "content": contents},
                ],
            },
        )
        response.raise_for_status()
        return _answer_text(response.json())


def _answer_text(body: Any) -> str:
    choices = body.get("choices") if isinstance(body, dict) else None
    message = choices[0].get("message") if choices else None
    content = message.get("content") if isinstance(message, dict) else None
    return content if isinstance(content, str) else ""
