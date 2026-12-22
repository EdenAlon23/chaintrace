import asyncio

import pytest

from app.etherscan.rate_limit import TokenBucket


class FakeClock:
    def __init__(self) -> None:
        self.now = 0.0

    def __call__(self) -> float:
        return self.now

    async def sleep(self, seconds: float) -> None:
        self.now += seconds


def call_times(rate: float, calls: int) -> list[float]:
    clock = FakeClock()
    bucket = TokenBucket(rate, clock=clock, sleep=clock.sleep)
    times: list[float] = []

    async def run() -> None:
        for _ in range(calls):
            await bucket.acquire()
            times.append(clock.now)

    asyncio.run(run())
    return times


def test_no_one_second_window_holds_more_than_the_rate() -> None:
    times = call_times(3.0, 30)
    for start in times:
        assert sum(1 for t in times if start <= t < start + 1.0 - 1e-9) <= 3


def test_steady_state_throughput_matches_the_rate() -> None:
    times = call_times(3.0, 31)
    assert times[-1] == pytest.approx(10.0)


def test_concurrent_callers_share_one_budget() -> None:
    clock = FakeClock()
    bucket = TokenBucket(3.0, clock=clock, sleep=clock.sleep)
    times: list[float] = []

    async def caller() -> None:
        await bucket.acquire()
        times.append(clock.now)

    async def run() -> None:
        await asyncio.gather(*(caller() for _ in range(9)))

    asyncio.run(run())
    assert sorted(times)[-1] == pytest.approx(8 / 3)


@pytest.mark.parametrize(("rate", "capacity"), [(0, 1), (-1, 1), (3, 0.5)])
def test_invalid_configuration_is_rejected(rate: float, capacity: float) -> None:
    with pytest.raises(ValueError):
        TokenBucket(rate, capacity=capacity)
