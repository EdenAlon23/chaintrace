"""A fake Etherscan for tests of OUR logic (retries, paging, normalization, API wiring).

SYNTHETIC TEST DATA: response shapes follow the Etherscan V2 documentation, but every value
here is invented for the test and never reaches the product. Behaviour against real responses is
covered by the recorded cassettes in tests/cassettes/.
"""

import json
from collections.abc import Callable
from typing import Any

import httpx

TEST_API_KEY = "test-etherscan-key"  # noqa: S105 - fake value, only ever sent to the fake transport

Handler = Callable[[dict[str, str]], tuple[int, Any]]


def ok(result: Any) -> tuple[int, Any]:
    return 200, {"status": "1", "message": "OK", "result": result}


def empty() -> tuple[int, Any]:
    return 200, {"status": "0", "message": "No transactions found", "result": []}


def rate_limited() -> tuple[int, Any]:
    return 200, {"status": "0", "message": "NOTOK", "result": "Max calls per sec rate limit reached (3/sec)"}


def rpc(result: Any) -> tuple[int, Any]:
    return 200, {"jsonrpc": "2.0", "id": 1, "result": result}


class FakeEtherscan:
    """Routes each request to a handler by action; records what was asked."""

    def __init__(self, handlers: dict[str, Handler]) -> None:
        self.handlers = handlers
        self.requests: list[dict[str, str]] = []

    def transport(self) -> httpx.MockTransport:
        def handle(request: httpx.Request) -> httpx.Response:
            params = dict(request.url.params.items())
            self.requests.append(params)
            handler = self.handlers.get(params["action"])
            if handler is None:
                return httpx.Response(
                    200, json={"status": "0", "message": "NOTOK", "result": "unknown action"}
                )
            status, body = handler(params)
            content = body if isinstance(body, bytes) else json.dumps(body).encode()
            return httpx.Response(status, content=content)

        return httpx.MockTransport(handle)


def hex_topic(address: str) -> str:
    return "0x" + "0" * 24 + address[2:]


def amount_word(value: int) -> str:
    return "0x" + format(value, "064x")
