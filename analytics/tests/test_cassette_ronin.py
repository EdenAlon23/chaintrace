"""Replays a REAL Etherscan recording: the Ronin bridge exploiter, March 2022.

Recorded once from the live API (cassette tests/cassettes/ronin-exploiter.json, 14 responses, blocks
0..14,500,000, max 1,000 records per list). The two withdrawals asserted below are the publicly
reported core of the theft: 173,600 ETH and 25.5M USDC out of the Ronin bridge contract.
"""

import asyncio
import base64
import hashlib
import json
from pathlib import Path

import httpx

from app.chain.activity import ActivityResult, address_activity
from app.chain.models import TransferKind
from app.etherscan.cassette import ReplayTransport
from app.etherscan.client import EtherscanClient
from app.etherscan.rate_limit import TokenBucket

CASSETTE = Path(__file__).parent / "cassettes" / "ronin-exploiter.json"
EXPLOITER = "0x098b716b8aaf21512996dc57eb0615e2383e2f96"
RONIN_BRIDGE = "0x1a2a1c938ce3ec39b6d47113c7955baa9dd454f2"
USDC = "0xa0b86991c6218b36c1d19d4a2e9eb0ce3606eb48"


def replay() -> ActivityResult:
    transport = ReplayTransport(CASSETTE)

    async def go() -> ActivityResult:
        async with httpx.AsyncClient(transport=transport) as http:
            client = EtherscanClient(
                http, api_key="replay-no-key", bucket=TokenBucket(1000), now=transport.clock
            )
            return await address_activity(
                client,
                address_value=EXPLOITER,
                from_block=0,
                to_block=14_500_000,
                max_records=1000,
                known_token_contracts=frozenset(),
            )

    return asyncio.run(go())


def test_the_bridge_withdrawals_are_found_with_exact_amounts() -> None:
    result = replay()
    from_bridge = [t for t in result.transfers if t.from_address == RONIN_BRIDGE]

    eth = [t for t in from_bridge if t.kind is TransferKind.INTERNAL]
    assert [(t.tx_hash, t.amount_raw) for t in eth] == [
        ("0xc28fad5e8d5e0ce6a2eaf67b6687be5d58113e16be590824d6cfa1a94467d0b7", "173600" + "0" * 18)
    ]
    assert eth[0].block_number == 14_442_835

    usdc = [t for t in from_bridge if t.token_contract == USDC]
    assert [(t.tx_hash, t.log_index, t.amount_raw) for t in usdc] == [
        ("0xed2c72ef1a552ddaec6dd1f5cddf0b59a8f37f82bdda5257d9c7c37db7bb9b08", 29, "25500000" + "0" * 6)
    ]
    assert {a.contract: (a.symbol, a.decimals) for a in result.assets}[USDC] == ("USDC", 6)


def test_a_full_page_marks_the_result_as_truncated() -> None:
    # Outgoing token transfers filled both 1,000-record pages, so there may be more: the result
    # must say so instead of presenting a partial list as complete.
    result = replay()
    assert result.truncated
    assert len(result.snapshots) == 14


def test_snapshots_hash_the_exact_recorded_bytes() -> None:
    recorded = json.loads(CASSETTE.read_text(encoding="utf-8"))["interactions"]
    expected = [hashlib.sha256(base64.b64decode(i["bodyB64"])).hexdigest() for i in recorded]
    first, second = replay(), replay()
    assert [s.raw_sha256 for s in first.snapshots] == expected
    assert [s.model_dump_json() for s in first.snapshots] == [s.model_dump_json() for s in second.snapshots]


def test_the_cassette_holds_no_api_key() -> None:
    text = CASSETTE.read_text(encoding="utf-8").lower()
    assert "apikey" not in text
