"""Step timers for one GetWordContent word: each step's name and seconds, shown by the frontend.

A recorder is bound to the running thread's context, so the code that does a step needs no timer argument;
outside a recorder every step runs untimed."""

import time
from collections.abc import Iterator
from contextlib import contextmanager
from contextvars import ContextVar
from dataclasses import dataclass

SECONDS_DECIMALS = 3


@dataclass(frozen=True)
class StepTiming:
    step: str
    seconds: float


_recorder: ContextVar[list[StepTiming] | None] = ContextVar("step_recorder", default=None)


@contextmanager
def recording() -> Iterator[list[StepTiming]]:
    """Collects the steps timed inside the block, in the order they end."""
    steps: list[StepTiming] = []
    token = _recorder.set(steps)
    try:
        yield steps
    finally:
        _recorder.reset(token)


def record(step: str, seconds: float) -> None:
    steps = _recorder.get()
    if steps is not None:
        steps.append(StepTiming(step, round(seconds, SECONDS_DECIMALS)))


@contextmanager
def timed_step(step: str) -> Iterator[None]:
    """Times the block, also when it fails."""
    started = time.perf_counter()
    try:
        yield
    finally:
        record(step, time.perf_counter() - started)
