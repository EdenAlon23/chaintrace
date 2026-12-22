"""Internal endpoint wiring, validation and determinism. SYNTHETIC Etherscan responses (see fakes)."""

from collections.abc import Iterator
from contextlib import contextmanager
from datetime import UTC, datetime
from typing import Any

import pytest
from fastapi.testclient import TestClient

from app.config import get_settings
from app.main import app
from tests.conftest import TEST_TOKEN
from tests.fakes.etherscan import TEST_API_KEY, FakeEtherscan, amount_word, empty, hex_topic, ok, rpc

AUTH = {"X-Internal-Token": TEST_TOKEN}
ALICE = "0x" + "a" * 40
BOB = "0x" + "b" * 40
CAROL = "0x" + "d" * 40
TOKEN = "0x" + "c" * 40
TX1 = "0x" + "1" * 64
TX2 = "0x" + "2" * 64
TRANSFER_TOPIC = "0xddf252ad1be2c89b69c2b068fc378daa952ba7f163c4a11628f55a4df523b3ef"


def activity_handlers() -> dict[str, Any]:
    def logs(params: dict[str, str]) -> tuple[int, Any]:
        if params.get("topic1") == hex_topic(ALICE):  # Alice sends tokens to Carol
            return ok(
                [
                    {
                        "address": TOKEN,
                        "topics": [TRANSFER_TOPIC, hex_topic(ALICE), hex_topic(CAROL)],
                        "data": amount_word(250),
                        "blockNumber": "0xc8",
                        "timeStamp": "0x6553f200",
                        "logIndex": "0x3",
                        "transactionHash": TX2,
                        "transactionIndex": "0x0",
                    }
                ]
            )
        return empty()

    return {
        "txlist": lambda _: ok(
            [
                {
                    "blockNumber": "100",
                    "timeStamp": "1700000000",
                    "hash": TX1,
                    "from": BOB,
                    "to": ALICE,
                    "value": "9",
                    "gasPrice": "2",
                    "gasUsed": "21000",
                    "isError": "0",
                    "txreceipt_status": "1",
                    "contractAddress": "",
                }
            ]
        ),
        "txlistinternal": lambda _: empty(),
        "getLogs": logs,
        "tokentx": lambda _: ok(
            [{"tokenSymbol": "TST\u202e", "tokenName": "Test token", "tokenDecimal": "6"}]
        ),
    }


@contextmanager
def eth_client(
    monkeypatch: pytest.MonkeyPatch, fake: FakeEtherscan | None, *, with_key: bool = True
) -> Iterator[TestClient]:
    monkeypatch.setenv("ANALYTICS_INTERNAL_TOKEN", TEST_TOKEN)
    if with_key:
        monkeypatch.setenv("ANALYTICS_ETHERSCAN_API_KEY", TEST_API_KEY)
        monkeypatch.setenv("ANALYTICS_ETHERSCAN_CALLS_PER_SECOND", "1000")
    else:
        monkeypatch.delenv("ANALYTICS_ETHERSCAN_API_KEY", raising=False)
    get_settings.cache_clear()
    app.state.etherscan_transport = fake.transport() if fake else None
    app.state.etherscan_clock = lambda: datetime(2026, 12, 22, tzinfo=UTC)
    try:
        with TestClient(app) as client:
            yield client
    finally:
        app.state.etherscan_transport = None
        app.state.etherscan_clock = None
        get_settings.cache_clear()


def test_chain_endpoints_require_the_internal_token(monkeypatch: pytest.MonkeyPatch) -> None:
    with eth_client(monkeypatch, FakeEtherscan(activity_handlers())) as client:
        assert client.post("/internal/v1/eth/address-activity", json={"address": ALICE}).status_code == 401
        assert client.post("/internal/v1/eth/transaction", json={"txHash": TX1}).status_code == 401


def test_without_an_etherscan_key_the_service_says_so(monkeypatch: pytest.MonkeyPatch) -> None:
    with eth_client(monkeypatch, None, with_key=False) as client:
        response = client.post("/internal/v1/eth/address-activity", json={"address": ALICE}, headers=AUTH)
        assert response.status_code == 503


@pytest.mark.parametrize(
    "body",
    [
        {"address": "0x123"},
        {"address": ALICE, "fromBlock": 10, "toBlock": 5},
        {"address": ALICE, "maxRecords": 0},
        {"address": ALICE, "unexpected": True},
        {"address": ALICE, "knownTokenContracts": ["nope"]},
    ],
)
def test_invalid_requests_are_rejected(monkeypatch: pytest.MonkeyPatch, body: dict[str, Any]) -> None:
    with eth_client(monkeypatch, FakeEtherscan(activity_handlers())) as client:
        assert client.post("/internal/v1/eth/address-activity", json=body, headers=AUTH).status_code == 422


def test_address_activity_returns_normalized_data_with_evidence(monkeypatch: pytest.MonkeyPatch) -> None:
    fake = FakeEtherscan(activity_handlers())
    with eth_client(monkeypatch, fake) as client:
        response = client.post(
            "/internal/v1/eth/address-activity",
            json={"address": ALICE.upper().replace("0X", "0x")},
            headers=AUTH,
        )
    assert response.status_code == 200
    body = response.json()
    assert body["subject"] == ALICE and body["truncated"] is False
    kinds = [(t["kind"], t["fromAddress"], t["toAddress"], t["amountRaw"]) for t in body["transfers"]]
    assert kinds == [("Native", BOB, ALICE, "9"), ("Erc20", ALICE, CAROL, "250")]
    # txlist, txlistinternal, getLogs as sender, getLogs as receiver, tokentx metadata.
    assert [s["endpoint"] for s in body["snapshots"]] == [
        "v2/account/txlist",
        "v2/account/txlistinternal",
        "v2/logs/getLogs",
        "v2/logs/getLogs",
        "v2/account/tokentx",
    ]
    for transfer in body["transfers"]:
        assert all(0 <= i < len(body["snapshots"]) for i in transfer["evidence"])
    # The right-to-left override in the attacker-chosen symbol is stripped.
    assert body["assets"] == [
        {"contract": TOKEN, "symbol": "TST", "name": "Test token", "decimals": 6, "evidence": [4]}
    ]
    assert all(TEST_API_KEY not in s["requestCanonical"] for s in body["snapshots"])


def test_known_tokens_are_not_looked_up_again(monkeypatch: pytest.MonkeyPatch) -> None:
    fake = FakeEtherscan(activity_handlers())
    with eth_client(monkeypatch, fake) as client:
        body = client.post(
            "/internal/v1/eth/address-activity",
            json={"address": ALICE, "knownTokenContracts": [TOKEN]},
            headers=AUTH,
        ).json()
    assert body["assets"] == []
    assert all(r["action"] != "tokentx" for r in fake.requests)


def test_two_runs_over_the_same_responses_are_byte_identical(monkeypatch: pytest.MonkeyPatch) -> None:
    outputs = []
    for _ in range(2):
        with eth_client(monkeypatch, FakeEtherscan(activity_handlers())) as client:
            outputs.append(
                client.post(
                    "/internal/v1/eth/address-activity", json={"address": ALICE}, headers=AUTH
                ).content
            )
    assert outputs[0] == outputs[1]


def test_upstream_refusal_is_a_bad_gateway_without_the_key(monkeypatch: pytest.MonkeyPatch) -> None:
    handlers = {"txlist": lambda _: (200, {"status": "0", "message": "NOTOK", "result": "Invalid API Key"})}
    with eth_client(monkeypatch, FakeEtherscan(handlers)) as client:
        response = client.post("/internal/v1/eth/address-activity", json={"address": ALICE}, headers=AUTH)
    assert response.status_code == 502
    assert TEST_API_KEY not in response.text


def transaction_handlers(receipt_status: str = "0x1") -> dict[str, Any]:
    return {
        "eth_getTransactionByHash": lambda _: rpc(
            {"hash": TX2, "blockNumber": "0xc8", "from": ALICE, "to": TOKEN, "value": "0x0"}
        ),
        "eth_getTransactionReceipt": lambda _: rpc(
            {
                "status": receipt_status,
                "gasUsed": "0x5208",
                "effectiveGasPrice": "0x3",
                "contractAddress": None,
                "logs": [
                    {
                        "address": TOKEN,
                        "topics": [TRANSFER_TOPIC, hex_topic(ALICE), hex_topic(CAROL)],
                        "data": amount_word(250),
                        "blockNumber": "0xc8",
                        "logIndex": "0x3",
                        "transactionHash": TX2,
                    }
                ],
            }
        ),
        "eth_getBlockByNumber": lambda _: rpc({"number": "0xc8", "timestamp": "0x6553f200"}),
        "txlistinternal": lambda _: ok(
            [
                {
                    "blockNumber": "200",
                    "timeStamp": "1700000256",
                    "from": TOKEN,
                    "to": BOB,
                    "value": "4",
                    "contractAddress": "",
                    "type": "call",
                    "traceId": "0_1",
                    "isError": "0",
                }
            ]
        ),
        "tokentx": lambda _: ok([{"tokenSymbol": "TST", "tokenName": "Test token", "tokenDecimal": "6"}]),
    }


def test_transaction_detail_includes_receipt_logs_and_internal_calls(monkeypatch: pytest.MonkeyPatch) -> None:
    with eth_client(monkeypatch, FakeEtherscan(transaction_handlers())) as client:
        body = client.post("/internal/v1/eth/transaction", json={"txHash": TX2}, headers=AUTH).json()
    tx = body["transactions"][0]
    assert tx["feeWei"] == str(0x5208 * 3) and tx["status"] == "Success" and tx["evidence"] == [0, 1, 2]
    assert [(t["kind"], t.get("logIndex"), t.get("traceId")) for t in body["transfers"]] == [
        ("Erc20", 3, None),
        ("Internal", None, "0_1"),
    ]


def test_failed_transaction_has_no_transfers(monkeypatch: pytest.MonkeyPatch) -> None:
    with eth_client(monkeypatch, FakeEtherscan(transaction_handlers("0x0"))) as client:
        body = client.post("/internal/v1/eth/transaction", json={"txHash": TX2}, headers=AUTH).json()
    assert body["transactions"][0]["status"] == "Failed" and body["transfers"] == []


def test_unknown_transaction_is_404(monkeypatch: pytest.MonkeyPatch) -> None:
    with eth_client(monkeypatch, FakeEtherscan({"eth_getTransactionByHash": lambda _: rpc(None)})) as client:
        assert (
            client.post("/internal/v1/eth/transaction", json={"txHash": TX1}, headers=AUTH).status_code == 404
        )
