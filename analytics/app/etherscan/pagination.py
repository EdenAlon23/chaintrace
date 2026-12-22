"""Collects every record of an Etherscan list endpoint, past its 10,000-record window."""

from collections.abc import Callable, Hashable
from dataclasses import dataclass, field
from typing import Any

from app.etherscan.client import EtherscanClient, EtherscanError
from app.evidence.snapshot import Snapshot

# Etherscan rejects page * offset above 10,000 ("Result window is too large"). Past that we
# restart at page 1 from the last block we saw, and drop the records of that block we already have.
RESULT_WINDOW = 10_000


@dataclass(slots=True)
class Collected:
    # Each record with the index (into `snapshots`) of the page it was read from.
    items: list[tuple[dict[str, Any], int]] = field(default_factory=list)
    snapshots: list[Snapshot] = field(default_factory=list)
    # True when max_records stopped us early: the report must say the data is incomplete.
    truncated: bool = False


async def collect(
    client: EtherscanClient,
    *,
    module: str,
    action: str,
    params: dict[str, str],
    start_param: str,
    end_param: str,
    start_block: int,
    end_block: int,
    block_of: Callable[[dict[str, Any]], int],
    key_of: Callable[[dict[str, Any]], Hashable],
    max_records: int,
    page_size: int = 1000,
) -> Collected:
    """Pages through results in ascending block order.

    `key_of` identifies a record uniquely (tx hash, hash + trace id, hash + log index), so records
    seen twice when the window slides are kept once.
    """
    if page_size <= 0 or RESULT_WINDOW % page_size:
        raise ValueError("page_size must divide the 10,000-record window")
    collected = Collected()
    seen: set[Hashable] = set()
    window_start = start_block
    page = 1
    while True:
        fetched = await client.call(
            module,
            action,
            **params,
            **{start_param: str(window_start), end_param: str(end_block)},
            page=str(page),
            offset=str(page_size),
            sort="asc",
        )
        collected.snapshots.append(fetched.snapshot)
        rows = fetched.result
        if not isinstance(rows, list):
            raise EtherscanError(f"{action}: expected a list result")

        for row in rows:
            if not isinstance(row, dict):
                raise EtherscanError(f"{action}: expected list items to be objects")
            key = key_of(row)
            if key in seen:
                continue
            if len(collected.items) >= max_records:
                collected.truncated = True
                return collected
            seen.add(key)
            collected.items.append((row, len(collected.snapshots) - 1))

        if len(rows) < page_size:
            return collected
        if page * page_size < RESULT_WINDOW:
            page += 1
            continue
        next_start = block_of(rows[-1])
        if next_start <= window_start:
            # A single block holds more than 10,000 records: sliding cannot make progress.
            raise EtherscanError(f"{action}: more than {RESULT_WINDOW} records in block {window_start}")
        window_start, page = next_start, 1
