"""Pure functions from Etherscan records to normalized transactions and transfers.

No I/O here: the same input always gives the same output, which is what the cassette tests rely on.
Anything that does not look exactly as expected raises MalformedRecordError rather than being
guessed at, because a silently wrong amount in evidence is worse than a visible failure.
"""

import re
from datetime import UTC, datetime
from typing import Any

from app.chain.models import Transaction, TransactionStatus, Transfer, TransferKind

ERC20_TRANSFER_TOPIC = "0xddf252ad1be2c89b69c2b068fc378daa952ba7f163c4a11628f55a4df523b3ef"
UINT256_MAX = 2**256 - 1

_ADDRESS = re.compile(r"^0x[0-9a-fA-F]{40}$")
_TX_HASH = re.compile(r"^0x[0-9a-fA-F]{64}$")
_TOPIC = re.compile(r"^0x[0-9a-fA-F]{64}$")
_DECIMAL = re.compile(r"^[0-9]+$")
_HEX = re.compile(r"^0x[0-9a-fA-F]*$")


class MalformedRecordError(ValueError):
    """A record from the data source does not have the expected shape."""


def address(value: Any, field: str) -> str:
    if not isinstance(value, str) or not _ADDRESS.match(value):
        raise MalformedRecordError(f"{field}: not an address")
    return value.lower()


def optional_address(value: Any, field: str) -> str | None:
    return None if value in ("", None) else address(value, field)


def tx_hash(value: Any, field: str = "hash") -> str:
    if not isinstance(value, str) or not _TX_HASH.match(value):
        raise MalformedRecordError(f"{field}: not a transaction hash")
    return value.lower()


def decimal_int(value: Any, field: str) -> int:
    if not isinstance(value, str) or not _DECIMAL.match(value):
        raise MalformedRecordError(f"{field}: not a decimal integer")
    return _uint256(int(value), field)


def hex_int(value: Any, field: str) -> int:
    """Parses JSON-RPC quantities. Etherscan writes zero in getLogs as a bare "0x"."""
    if not isinstance(value, str) or not _HEX.match(value):
        raise MalformedRecordError(f"{field}: not a hex quantity")
    return _uint256(int(value[2:] or "0", 16), field)


def unix_time(seconds: int) -> datetime:
    return datetime.fromtimestamp(seconds, tz=UTC)


def _uint256(number: int, field: str) -> int:
    if number > UINT256_MAX:
        raise MalformedRecordError(f"{field}: exceeds uint256")
    return number


def _evidence(index: int) -> tuple[int, ...]:
    return (index,)


def transaction_from_txlist(row: dict[str, Any], snapshot_index: int) -> Transaction:
    """txlist rows are transactions the address sent or received directly."""
    failed = row.get("isError") == "1" or row.get("txreceipt_status") == "0"
    return Transaction(
        hash=tx_hash(row.get("hash")),
        block_number=decimal_int(row.get("blockNumber"), "blockNumber"),
        block_time=unix_time(decimal_int(row.get("timeStamp"), "timeStamp")),
        from_address=address(row.get("from"), "from"),
        to_address=optional_address(row.get("to"), "to"),
        created_contract=optional_address(row.get("contractAddress"), "contractAddress"),
        value_wei=str(decimal_int(row.get("value"), "value")),
        # For mined transactions txlist's gasPrice is the price actually paid per unit of gas.
        fee_wei=str(
            decimal_int(row.get("gasUsed"), "gasUsed") * decimal_int(row.get("gasPrice"), "gasPrice")
        ),
        status=TransactionStatus.FAILED if failed else TransactionStatus.SUCCESS,
        evidence=_evidence(snapshot_index),
    )


def native_transfer(tx: Transaction) -> Transfer | None:
    """The transaction's own ETH value. A failed transaction moved nothing, so it has no transfer."""
    if tx.status is TransactionStatus.FAILED or tx.value_wei == "0":
        return None
    recipient = tx.to_address or tx.created_contract
    if recipient is None:
        raise MalformedRecordError(f"{tx.hash}: value transfer without a recipient")
    return Transfer(
        tx_hash=tx.hash,
        kind=TransferKind.NATIVE,
        block_number=tx.block_number,
        block_time=tx.block_time,
        from_address=tx.from_address,
        to_address=recipient,
        amount_raw=tx.value_wei,
        evidence=tx.evidence,
    )


def internal_transfer(
    row: dict[str, Any],
    snapshot_index: int,
    *,
    tx_hash_value: str | None = None,
    block_time: datetime | None = None,
) -> Transfer | None:
    """ETH moved by a contract call. Reverted calls and zero-value calls move nothing."""
    if row.get("isError") == "1":
        return None
    amount = decimal_int(row.get("value"), "value")
    if amount == 0:
        return None
    trace_id = row.get("traceId")
    if not isinstance(trace_id, str) or not re.fullmatch(r"[0-9]+(_[0-9]+)*", trace_id):
        raise MalformedRecordError("traceId: missing or malformed")
    recipient = optional_address(row.get("to"), "to") or optional_address(
        row.get("contractAddress"), "contractAddress"
    )
    if recipient is None:
        raise MalformedRecordError("internal transfer without a recipient")
    block_number = decimal_int(row.get("blockNumber"), "blockNumber")
    time = block_time or unix_time(decimal_int(row.get("timeStamp"), "timeStamp"))
    return Transfer(
        tx_hash=tx_hash_value or tx_hash(row.get("hash")),
        kind=TransferKind.INTERNAL,
        trace_id=trace_id,
        block_number=block_number,
        block_time=time,
        from_address=address(row.get("from"), "from"),
        to_address=recipient,
        amount_raw=str(amount),
        evidence=_evidence(snapshot_index),
    )


def erc20_transfer(
    row: dict[str, Any], snapshot_index: int, *, block_time: datetime | None = None
) -> Transfer | None:
    """Decodes a Transfer(address,address,uint256) event log.

    ERC-721 NFTs emit an event with the same signature but four topics (the token id is indexed)
    and no data, so only logs with exactly three topics and a 32-byte data word are ERC-20.
    """
    topics = row.get("topics")
    if not isinstance(topics, list) or not topics or str(topics[0]).lower() != ERC20_TRANSFER_TOPIC:
        return None
    data = row.get("data")
    if len(topics) != 3 or not isinstance(data, str) or len(data) != 66:
        return None
    if not all(isinstance(topic, str) and _TOPIC.match(topic) for topic in topics):
        raise MalformedRecordError("topics: malformed")
    time = block_time or unix_time(hex_int(row.get("timeStamp"), "timeStamp"))
    return Transfer(
        tx_hash=tx_hash(row.get("transactionHash"), "transactionHash"),
        kind=TransferKind.ERC20,
        log_index=hex_int(row.get("logIndex"), "logIndex"),
        block_number=hex_int(row.get("blockNumber"), "blockNumber"),
        block_time=time,
        # Indexed address topics are left-padded to 32 bytes; the address is the last 20 bytes.
        from_address="0x" + topics[1][-40:].lower(),
        to_address="0x" + topics[2][-40:].lower(),
        token_contract=address(row.get("address"), "address"),
        amount_raw=str(hex_int(data, "data")),
        evidence=_evidence(snapshot_index),
    )


def transfer_key(transfer: Transfer) -> tuple[str, str, str]:
    """Identity of a transfer inside its transaction."""
    position = str(transfer.log_index) if transfer.log_index is not None else (transfer.trace_id or "native")
    return (transfer.tx_hash, transfer.kind.value, position)


def merge_transfers(transfers: list[Transfer]) -> list[Transfer]:
    """Keeps one copy of each transfer, merges its evidence, and sorts deterministically.

    A self-transfer shows up in both the "sent" and "received" log queries, and the same
    transaction can appear in several endpoints; evidence from every sighting is kept.
    """
    merged: dict[tuple[str, str, str], Transfer] = {}
    for transfer in transfers:
        key = transfer_key(transfer)
        existing = merged.get(key)
        if existing is None:
            merged[key] = transfer
            continue
        if existing.model_dump(exclude={"evidence"}) != transfer.model_dump(exclude={"evidence"}):
            raise MalformedRecordError(f"conflicting records for transfer {key}")
        merged[key] = existing.model_copy(
            update={"evidence": tuple(sorted(set(existing.evidence) | set(transfer.evidence)))}
        )
    return sorted(merged.values(), key=lambda t: (t.block_number, t.tx_hash, t.kind.value, _position_sort(t)))


def _position_sort(transfer: Transfer) -> tuple[int, ...]:
    if transfer.log_index is not None:
        return (transfer.log_index,)
    if transfer.trace_id is not None:
        return tuple(int(part) for part in transfer.trace_id.split("_"))
    return ()
