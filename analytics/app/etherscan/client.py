"""Etherscan API V2 client: one rate limit, bounded retries, and a snapshot for every response."""

import asyncio
import json
import logging
import secrets
from collections.abc import Awaitable, Callable
from dataclasses import dataclass
from datetime import UTC, datetime
from typing import Any

import httpx

from app.etherscan.rate_limit import TokenBucket
from app.evidence.canonical import CanonicalizationError
from app.evidence.snapshot import Snapshot, build_snapshot

# httpx logs every request URL at INFO. Etherscan only accepts the API key as a query parameter,
# so those log lines would contain the key. Keep httpx quiet: secrets must never reach logs.
logging.getLogger("httpx").setLevel(logging.WARNING)
logging.getLogger("httpcore").setLevel(logging.WARNING)

SOURCE = "etherscan"
RETRYABLE_HTTP_STATUSES = frozenset({429, 500, 502, 503, 504})
# Etherscan answers status "0" both for errors and for valid queries with nothing to return.
EMPTY_RESULT_MESSAGES = ("no transactions found", "no records found", "no token transfers found")


class EtherscanError(Exception):
    """Etherscan refused the request (bad parameters, invalid key, ...). Retrying will not help."""


class EtherscanUnavailableError(Exception):
    """Etherscan stayed unreachable or rate-limited after every retry."""


class _RetryableError(Exception):
    pass


@dataclass(frozen=True, slots=True)
class FetchResult:
    """The decoded `result` field plus the snapshot that proves it."""

    result: Any
    snapshot: Snapshot


class EtherscanClient:
    def __init__(
        self,
        http: httpx.AsyncClient,
        *,
        api_key: str,
        bucket: TokenBucket,
        chain_id: int = 1,
        base_url: str = "https://api.etherscan.io/v2/api",
        max_attempts: int = 5,
        backoff_base_seconds: float = 1.0,
        now: Callable[[], datetime] = lambda: datetime.now(UTC),
        sleep: Callable[[float], Awaitable[None]] = asyncio.sleep,
    ) -> None:
        if not api_key:
            raise ValueError("api_key is required")
        self._http = http
        self._api_key = api_key
        self._bucket = bucket
        self._chain_id = chain_id
        self._base_url = base_url
        self._max_attempts = max_attempts
        self._backoff_base = backoff_base_seconds
        self._now = now
        self._sleep = sleep
        self._jitter = secrets.SystemRandom()
        self.calls_made = 0

    async def call(self, module: str, action: str, **params: str) -> FetchResult:
        """Calls one Etherscan action and returns its result with a snapshot of the final response.

        Responses that were rate-limited and retried are not evidence of anything, so only the
        response we actually used becomes a snapshot.
        """
        request = {"chainid": str(self._chain_id), "module": module, "action": action, **params}
        last_problem = "no attempt made"
        for attempt in range(self._max_attempts):
            if attempt:
                # Exponential backoff with jitter: waits 1s, 2s, 4s, ... so a burst of callers
                # spreads out instead of hitting the limit again at the same instant.
                delay = self._backoff_base * 2 ** (attempt - 1)
                await self._sleep(delay + self._jitter.uniform(0, delay / 2))
            await self._bucket.acquire()
            try:
                return await self._attempt(request)
            except _RetryableError as problem:
                last_problem = str(problem)
        raise EtherscanUnavailableError(
            f"Etherscan {module}/{action} failed after {self._max_attempts} attempts: {last_problem}"
        )

    async def _attempt(self, request: dict[str, str]) -> FetchResult:
        self.calls_made += 1
        try:
            response = await self._http.get(self._base_url, params={**request, "apikey": self._api_key})
        except httpx.TransportError as error:
            # Never include the exception text or URL: both can contain the API key.
            raise _RetryableError(f"transport error ({type(error).__name__})") from None
        if response.status_code in RETRYABLE_HTTP_STATUSES:
            raise _RetryableError(f"HTTP {response.status_code}")
        if response.status_code != 200:
            raise EtherscanError(f"unexpected HTTP {response.status_code}")

        raw = response.content
        try:
            body = json.loads(raw)
        except json.JSONDecodeError:
            raise _RetryableError("response was not JSON") from None
        result = _decode_envelope(body)

        try:
            snapshot = build_snapshot(
                source=SOURCE,
                endpoint=f"v2/{request['module']}/{request['action']}",
                request_params=request,
                response_raw=raw,
                http_status=response.status_code,
                fetched_at=self._now(),
            )
        except CanonicalizationError as error:
            raise EtherscanError(f"response cannot be canonicalised: {error}") from None
        return FetchResult(result=result, snapshot=snapshot)


def _decode_envelope(body: Any) -> Any:
    """Turns Etherscan's two response shapes into a result, an empty list, or an error."""
    if not isinstance(body, dict):
        raise EtherscanError("response is not a JSON object")

    if "jsonrpc" in body:  # module=proxy returns JSON-RPC 2.0
        if "error" in body:
            message = str(body["error"].get("message", "")) if isinstance(body["error"], dict) else ""
            raise EtherscanError(f"JSON-RPC error: {message[:200]}")
        return body.get("result")

    status, message, result = body.get("status"), str(body.get("message", "")), body.get("result")
    if status == "1":
        return result
    if isinstance(result, str) and "rate limit" in result.lower():
        raise _RetryableError("rate limited")
    if isinstance(result, list) and not result and message.lower().startswith(EMPTY_RESULT_MESSAGES):
        return []
    detail = result if isinstance(result, str) else message
    raise EtherscanError(f"Etherscan error: {detail[:200]}")
