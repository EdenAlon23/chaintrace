import asyncio
from pathlib import Path

import httpx
import pytest

from app.chain.activity import ActivityResult, address_activity
from app.etherscan.cassette import CassetteMissError, RecordingTransport, ReplayTransport
from app.etherscan.client import EtherscanClient
from app.etherscan.rate_limit import TokenBucket
from tests.fakes.etherscan import TEST_API_KEY, FakeEtherscan, empty, ok

ALICE = "0x" + "a" * 40


def handlers() -> FakeEtherscan:
    # SYNTHETIC upstream, only to exercise record and replay mechanics.
    return FakeEtherscan(
        {
            "txlist": lambda _: ok(
                [
                    {
                        "blockNumber": "1",
                        "timeStamp": "1",
                        "hash": "0x" + "1" * 64,
                        "from": ALICE,
                        "to": "0x" + "b" * 40,
                        "value": "1",
                        "gasPrice": "1",
                        "gasUsed": "1",
                        "isError": "0",
                        "txreceipt_status": "1",
                        "contractAddress": "",
                    }
                ]
            ),
            "txlistinternal": lambda _: empty(),
            "getLogs": lambda _: empty(),
        }
    )


def run(transport: httpx.AsyncBaseTransport, clock: object = None) -> ActivityResult:
    async def go() -> ActivityResult:
        async with httpx.AsyncClient(transport=transport) as http:
            client = EtherscanClient(
                http,
                api_key=TEST_API_KEY,
                bucket=TokenBucket(1000),
                **({"now": clock} if clock else {}),  # type: ignore[arg-type]
            )
            return await address_activity(
                client,
                address_value=ALICE,
                from_block=0,
                to_block=100,
                max_records=10,
                known_token_contracts=frozenset(),
            )

    return asyncio.run(go())


def test_record_then_replay_gives_identical_snapshots_and_never_stores_the_key(tmp_path: Path) -> None:
    recorder = RecordingTransport(inner=handlers().transport())
    recorded = run(recorder)
    path = tmp_path / "cassette.json"
    recorder.save(path, "synthetic round trip")
    assert TEST_API_KEY not in path.read_text(encoding="utf-8")

    first = ReplayTransport(path)
    replayed_once = run(first, first.clock)
    second = ReplayTransport(path)
    replayed_twice = run(second, second.clock)

    hashes = [(s.raw_sha256, s.canonical_sha256) for s in recorded.snapshots]
    assert [(s.raw_sha256, s.canonical_sha256) for s in replayed_once.snapshots] == hashes
    assert [s.model_dump_json() for s in replayed_once.snapshots] == [
        s.model_dump_json() for s in replayed_twice.snapshots
    ]


def test_unrecorded_request_fails_loudly(tmp_path: Path) -> None:
    path = tmp_path / "empty.json"
    path.write_text('{"description": "empty", "interactions": []}', encoding="utf-8")
    with pytest.raises(CassetteMissError):
        run(ReplayTransport(path))
