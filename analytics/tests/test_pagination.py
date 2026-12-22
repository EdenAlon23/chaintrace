import asyncio
from typing import Any

import httpx
import pytest

from app.etherscan.client import EtherscanClient, EtherscanError
from app.etherscan.pagination import Collected, collect
from app.etherscan.rate_limit import TokenBucket
from tests.fakes.etherscan import TEST_API_KEY, FakeEtherscan, empty, ok

# SYNTHETIC: rows are (block, index) pairs, three rows per block.
ROWS = [
    {"blockNumber": str(block), "hash": f"0x{block:032x}{i:032x}"}
    for block in range(1, 9001)
    for i in range(3)
]


def serve_rows(rows: list[dict[str, Any]]) -> FakeEtherscan:
    def handler(params: dict[str, str]) -> tuple[int, Any]:
        start, page, size = int(params["startblock"]), int(params["page"]), int(params["offset"])
        if page * size > 10_000:
            return 200, {"status": "0", "message": "NOTOK", "result": "Result window is too large"}
        window = [r for r in rows if int(r["blockNumber"]) >= start]
        chunk = window[(page - 1) * size : page * size]
        return ok(chunk) if chunk else empty()

    return FakeEtherscan({"txlist": handler})


def run(fake: FakeEtherscan, max_records: int, page_size: int = 1000) -> Collected:
    async def go() -> Collected:
        async with httpx.AsyncClient(transport=fake.transport()) as http:
            client = EtherscanClient(http, api_key=TEST_API_KEY, bucket=TokenBucket(10_000))
            return await collect(
                client,
                module="account",
                action="txlist",
                params={"address": "0x" + "1" * 40},
                start_param="startblock",
                end_param="endblock",
                start_block=0,
                end_block=999_999_999,
                block_of=lambda r: int(r["blockNumber"]),
                key_of=lambda r: r["hash"],
                max_records=max_records,
                page_size=page_size,
            )

    return asyncio.run(go())


def test_slides_past_the_result_window_without_gaps_or_duplicates() -> None:
    collected = run(serve_rows(ROWS), max_records=50_000, page_size=5000)
    assert [r["hash"] for r, _ in collected.items] == [r["hash"] for r in ROWS]
    assert not collected.truncated
    # 27,000 rows: 2 pages, slide, 2 pages, slide, 2 pages (last one partial) = 6 or 7 calls.
    assert len(collected.snapshots) <= 7


def test_every_record_points_at_the_page_that_contained_it() -> None:
    collected = run(serve_rows(ROWS[:2500]), max_records=50_000)
    assert [page for _, page in collected.items[999:1001]] == [0, 1]
    assert collected.items[-1][1] == 2


def test_max_records_truncates_and_says_so() -> None:
    collected = run(serve_rows(ROWS), max_records=1500)
    assert len(collected.items) == 1500
    assert collected.truncated


def test_exactly_max_records_is_not_reported_as_truncated() -> None:
    collected = run(serve_rows(ROWS[:1500]), max_records=1500)
    assert len(collected.items) == 1500
    assert not collected.truncated


def test_a_block_with_more_records_than_the_window_is_an_error() -> None:
    crowded = [{"blockNumber": "7", "hash": f"0x{i:064x}"} for i in range(10_001)]
    with pytest.raises(EtherscanError, match="more than 10000 records in block 7"):
        run(serve_rows(crowded), max_records=50_000, page_size=5000)


def test_page_size_must_divide_the_window() -> None:
    with pytest.raises(ValueError):
        run(serve_rows(ROWS), max_records=10, page_size=3000)
