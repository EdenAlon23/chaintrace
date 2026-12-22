"""A token bucket shared by every Etherscan call in the process."""

import asyncio
import time
from collections.abc import Awaitable, Callable


class TokenBucket:
    """Spaces calls so that no one-second window holds more than `rate_per_second` calls.

    Why capacity 1 by default: Etherscan counts calls per second. A bucket of capacity 3 at 3/s
    allows a burst of 3 at t=0 and 2 more before t=1s, i.e. 5 calls in one second, which gets
    rejected. Capacity 1 sends one call every 1/rate seconds, so any one-second window holds at
    most `rate` calls. The lock makes concurrent requests queue fairly instead of racing.
    """

    def __init__(
        self,
        rate_per_second: float,
        *,
        capacity: float = 1.0,
        clock: Callable[[], float] = time.monotonic,
        sleep: Callable[[float], Awaitable[None]] = asyncio.sleep,
    ) -> None:
        if rate_per_second <= 0:
            raise ValueError("rate_per_second must be positive")
        if capacity < 1:
            raise ValueError("capacity must be at least 1")
        self._rate = rate_per_second
        self._capacity = capacity
        self._tokens = capacity
        self._clock = clock
        self._sleep = sleep
        self._updated = clock()
        self._lock = asyncio.Lock()

    async def acquire(self) -> None:
        async with self._lock:
            while True:
                now = self._clock()
                self._tokens = min(self._capacity, self._tokens + (now - self._updated) * self._rate)
                self._updated = now
                # Tolerance: float rounding can leave 0.9999999 tokens after an exact wait, and a
                # wait too small to move the clock would then loop forever.
                if self._tokens >= 1 - 1e-9:
                    self._tokens = max(0.0, self._tokens - 1)
                    return
                await self._sleep((1 - self._tokens) / self._rate)
