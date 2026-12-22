import asyncio
import json
from datetime import UTC, datetime

import httpx
import pytest

from app.etherscan.client import EtherscanClient, EtherscanError, EtherscanUnavailableError, FetchResult
from app.etherscan.rate_limit import TokenBucket
from tests.fakes.etherscan import TEST_API_KEY, FakeEtherscan, Handler, empty, ok, rate_limited, rpc

FIXED_TIME = datetime(2026, 12, 22, 12, 0, tzinfo=UTC)


async def _no_sleep(_: float) -> None:
    return None


def run_call(
    handler: Handler, action: str = "txlist", module: str = "account"
) -> tuple[FetchResult, FakeEtherscan]:
    fake = FakeEtherscan({action: handler})

    async def go() -> FetchResult:
        async with httpx.AsyncClient(transport=fake.transport()) as http:
            client = EtherscanClient(
                http, api_key=TEST_API_KEY, bucket=TokenBucket(1000), now=lambda: FIXED_TIME, sleep=_no_sleep
            )
            return await client.call(module, action, address="0x" + "1" * 40)

    return asyncio.run(go()), fake


def test_success_returns_result_and_a_snapshot_without_the_key() -> None:
    fetched, fake = run_call(lambda _: ok([{"hash": "0xab"}]))
    assert fetched.result == [{"hash": "0xab"}]
    assert fake.requests[0]["apikey"] == TEST_API_KEY  # sent to Etherscan...
    assert TEST_API_KEY not in fetched.snapshot.model_dump_json()  # ...but never kept in evidence
    assert json.loads(fetched.snapshot.request_canonical) == {
        "action": "txlist",
        "address": "0x" + "1" * 40,
        "chainid": "1",
        "module": "account",
    }
    assert fetched.snapshot.fetched_at == FIXED_TIME
    assert fetched.snapshot.endpoint == "v2/account/txlist"


def test_no_records_is_an_empty_result_not_an_error() -> None:
    fetched, _ = run_call(lambda _: empty())
    assert fetched.result == []
    assert fetched.snapshot.http_status == 200  # absence of activity is evidence too


def test_rate_limited_reply_is_retried_and_only_the_final_reply_is_kept() -> None:
    replies = iter([rate_limited(), rate_limited(), ok([])])
    fetched, fake = run_call(lambda _: next(replies))
    assert len(fake.requests) == 3
    assert "rate limit" not in fetched.snapshot.response_raw_b64


@pytest.mark.parametrize("status", [429, 502, 503])
def test_server_errors_are_retried_then_reported_as_unavailable(status: int) -> None:
    with pytest.raises(EtherscanUnavailableError, match=f"HTTP {status}"):
        run_call(lambda _: (status, b"busy"))


def test_refusal_is_not_retried() -> None:
    fake_calls: list[int] = []

    def refuse(_: dict[str, str]) -> tuple[int, object]:
        fake_calls.append(1)
        return 200, {"status": "0", "message": "NOTOK", "result": "Invalid API Key"}

    with pytest.raises(EtherscanError, match="Invalid API Key"):
        run_call(refuse)
    assert len(fake_calls) == 1


def test_json_rpc_error_is_reported() -> None:
    with pytest.raises(EtherscanError, match="JSON-RPC"):
        run_call(
            lambda _: (200, {"jsonrpc": "2.0", "id": 1, "error": {"code": -32602, "message": "bad"}}),
            action="eth_getTransactionByHash",
            module="proxy",
        )


def test_json_rpc_result_is_returned() -> None:
    fetched, _ = run_call(lambda _: rpc({"hash": "0xab"}), action="eth_getTransactionByHash", module="proxy")
    assert fetched.result == {"hash": "0xab"}


def test_transport_errors_never_leak_the_key() -> None:
    def explode(request: httpx.Request) -> httpx.Response:
        raise httpx.ConnectError(f"cannot connect to {request.url}")

    async def go() -> None:
        async with httpx.AsyncClient(transport=httpx.MockTransport(explode)) as http:
            client = EtherscanClient(http, api_key=TEST_API_KEY, bucket=TokenBucket(1000), sleep=_no_sleep)
            await client.call("account", "txlist")

    with pytest.raises(EtherscanUnavailableError) as raised:
        asyncio.run(go())
    assert TEST_API_KEY not in str(raised.value)
    assert (
        raised.value.__cause__ is None
        and raised.value.__context__ is None
        or TEST_API_KEY not in repr(raised.value.__context__)
    )
