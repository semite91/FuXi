"""A limit on how many requests may start within a time window; a request over the limit waits for its turn."""

import threading
import time
from collections import deque
from collections.abc import Callable


class RequestLimiter:
    """At most `max_requests` start in any `window_seconds`. Safe from many threads; waiting never holds the lock."""

    def __init__(
        self,
        max_requests: int,
        window_seconds: float,
        clock: Callable[[], float] = time.monotonic,
        sleep: Callable[[float], None] = time.sleep,
    ) -> None:
        self._max_requests = max_requests
        self._window_seconds = window_seconds
        self._clock = clock
        self._sleep = sleep
        self._starts: deque[float] = deque()
        self._lock = threading.Lock()

    def free_requests(self) -> int:
        """How many requests could start now without waiting."""
        with self._lock:
            now = self._clock()
            while self._starts and now - self._starts[0] >= self._window_seconds:
                self._starts.popleft()
            return self._max_requests - len(self._starts)

    def acquire(self) -> float:
        """Returns when a request may start, with the seconds it waited."""
        waited = 0.0
        while True:
            with self._lock:
                now = self._clock()
                while self._starts and now - self._starts[0] >= self._window_seconds:
                    self._starts.popleft()
                if len(self._starts) < self._max_requests:
                    self._starts.append(now)
                    return waited
                pause = self._window_seconds - (now - self._starts[0])
            self._sleep(pause)
            waited += pause
