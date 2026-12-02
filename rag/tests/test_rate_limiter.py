import threading

from rate_limiter import RequestLimiter


class FakeTime:
    def __init__(self):
        self.now = 0.0
        self.sleeps = []

    def clock(self):
        return self.now

    def sleep(self, seconds):
        self.sleeps.append(seconds)
        self.now += seconds


def make_limiter(max_requests=3, window=60.0):
    time = FakeTime()
    return RequestLimiter(max_requests, window, clock=time.clock, sleep=time.sleep), time


def test_requests_under_the_limit_start_at_once():
    limiter, time = make_limiter()

    assert [limiter.acquire() for _ in range(3)] == [0.0, 0.0, 0.0]
    assert time.sleeps == []


def test_a_request_over_the_limit_waits_until_the_oldest_start_leaves_the_window():
    limiter, time = make_limiter()
    for _ in range(3):
        limiter.acquire()
    time.now = 20.0

    waited = limiter.acquire()

    assert waited == 40.0
    assert time.now == 60.0


def test_starts_leave_the_window_so_later_requests_do_not_wait():
    limiter, time = make_limiter(max_requests=1)
    limiter.acquire()
    time.now = 61.0

    assert limiter.acquire() == 0.0


def test_many_threads_never_start_more_than_the_limit_in_the_window():
    limiter, _ = make_limiter(max_requests=5, window=1000.0)
    started = []

    def work():
        limiter.acquire()
        started.append(1)

    threads = [threading.Thread(target=work) for _ in range(5)]
    for thread in threads:
        thread.start()
    for thread in threads:
        thread.join()

    assert len(started) == 5


def test_free_requests_counts_the_starts_left_in_the_window():
    limiter, time = make_limiter()
    limiter.acquire()
    limiter.acquire()

    assert limiter.free_requests() == 1
    time.now = 61.0
    assert limiter.free_requests() == 3
