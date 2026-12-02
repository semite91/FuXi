import httpx
import pytest

from nvidia_client import NVIDIA_URL, NvidiaClient
from settings import Settings

SETTINGS = Settings(nvidia_api_key="nvidia-test-key", nvidia_model="nvidia-test-model")


def client_answering(handler):
    return NvidiaClient(SETTINGS, lambda: httpx.Client(transport=httpx.MockTransport(handler)))


def test_the_answer_text_is_returned_and_the_request_carries_model_prompt_and_key():
    seen = {}

    def handler(request):
        seen["request"] = request
        return httpx.Response(200, json={"choices": [{"message": {"content": '{"status":"success"}'}}]})

    assert client_answering(handler).complete("system text", "user text") == '{"status":"success"}'
    request = seen["request"]
    assert str(request.url) == NVIDIA_URL
    assert request.headers["Authorization"] == "Bearer nvidia-test-key"
    body = request.read().decode()
    assert "nvidia-test-model" in body and "system text" in body and "user text" in body


def test_an_error_status_raises():
    client = client_answering(lambda request: httpx.Response(429))
    with pytest.raises(httpx.HTTPStatusError):
        client.complete("s", "u")


def test_it_is_configured_only_with_a_key():
    assert NvidiaClient(SETTINGS).is_configured
    assert not NvidiaClient(Settings()).is_configured
