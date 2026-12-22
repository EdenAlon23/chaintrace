"""Record real Etherscan responses once, replay them byte for byte in tests.

Why: tests must not depend on the network, the daily quota or the API key, yet they must run on
real responses, not hand-written ones that only show what we expect Etherscan to send. A cassette
stores each response's exact bytes, so a replayed response hashes exactly like the original.
The API key is removed from every stored request.
"""

import base64
import json
from collections import defaultdict, deque
from datetime import UTC, datetime
from pathlib import Path
from typing import Any

import httpx

from app.evidence.canonical import canonical_bytes

SECRET_PARAMS = frozenset({"apikey"})

# aread() has already undone these, so they no longer describe the body we pass on.
# Keeping content-encoding makes httpx decompress the body a second time and fail.
_DECODED_AWAY = frozenset({"content-encoding", "content-length", "transfer-encoding"})


def request_key(request: httpx.Request) -> str:
    params = {k: v for k, v in request.url.params.items() if k not in SECRET_PARAMS}
    return canonical_bytes(params).decode("utf-8")


class CassetteMissError(LookupError):
    """A test made a request the cassette does not contain."""


class ReplayTransport(httpx.AsyncBaseTransport):
    def __init__(self, path: Path) -> None:
        document = json.loads(path.read_text(encoding="utf-8"))
        self._queues: dict[str, deque[dict[str, Any]]] = defaultdict(deque)
        for interaction in document["interactions"]:
            self._queues[canonical_bytes(interaction["request"]).decode("utf-8")].append(interaction)
        self.last_fetched_at = datetime.fromtimestamp(0, tz=UTC)

    def clock(self) -> datetime:
        """The recorded fetch time of the response served last, so replayed snapshots match."""
        return self.last_fetched_at

    async def handle_async_request(self, request: httpx.Request) -> httpx.Response:
        key = request_key(request)
        queue = self._queues.get(key)
        if not queue:
            raise CassetteMissError(f"no recorded response for {key}")
        interaction = queue.popleft()
        self.last_fetched_at = datetime.fromisoformat(interaction["fetchedAt"])
        return httpx.Response(
            interaction["status"],
            headers={"content-type": interaction.get("contentType", "application/json")},
            content=base64.b64decode(interaction["bodyB64"]),
            request=request,
        )


class RecordingTransport(httpx.AsyncBaseTransport):
    def __init__(self, inner: httpx.AsyncBaseTransport | None = None) -> None:
        self._inner = inner or httpx.AsyncHTTPTransport()
        self.interactions: list[dict[str, Any]] = []

    async def handle_async_request(self, request: httpx.Request) -> httpx.Response:
        response = await self._inner.handle_async_request(request)
        body = await response.aread()
        self.interactions.append(
            {
                "request": {k: v for k, v in request.url.params.items() if k not in SECRET_PARAMS},
                "status": response.status_code,
                "contentType": response.headers.get("content-type", ""),
                "fetchedAt": datetime.now(UTC).isoformat(),
                "bodyB64": base64.b64encode(body).decode("ascii"),
            }
        )
        headers = [(k, v) for k, v in response.headers.multi_items() if k.lower() not in _DECODED_AWAY]
        return httpx.Response(response.status_code, headers=headers, content=body, request=request)

    def save(self, path: Path, description: str) -> None:
        document = {
            "description": description,
            "source": "https://api.etherscan.io/v2/api",
            "interactions": self.interactions,
        }
        serialized = json.dumps(document, indent=2, ensure_ascii=False) + "\n"
        if any(secret in serialized.lower() for secret in ("apikey=", '"apikey"')):
            raise RuntimeError("refusing to save a cassette that contains an API key")
        path.write_text(serialized, encoding="utf-8")
