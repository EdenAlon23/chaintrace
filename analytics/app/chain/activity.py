"""Use cases: everything Etherscan knows about one address, or about one transaction."""

import unicodedata
from collections.abc import Callable, Hashable
from dataclasses import dataclass, field
from typing import Any

from app.chain.models import Asset, Transaction, TransactionStatus, Transfer
from app.chain.normalize import (
    ERC20_TRANSFER_TOPIC,
    MalformedRecordError,
    address,
    decimal_int,
    erc20_transfer,
    hex_int,
    internal_transfer,
    merge_transfers,
    native_transfer,
    optional_address,
    transaction_from_txlist,
    unix_time,
)
from app.etherscan.client import EtherscanClient
from app.etherscan.pagination import collect
from app.evidence.snapshot import Snapshot

MAX_TOKEN_TEXT = 64


@dataclass(slots=True)
class ActivityResult:
    transactions: list[Transaction] = field(default_factory=list)
    transfers: list[Transfer] = field(default_factory=list)
    assets: list[Asset] = field(default_factory=list)
    snapshots: list[Snapshot] = field(default_factory=list)
    truncated: bool = False

    def add_snapshot(self, snapshot: Snapshot) -> int:
        self.snapshots.append(snapshot)
        return len(self.snapshots) - 1


def address_topic(value: str) -> str:
    """An indexed address topic: the 20-byte address left-padded to 32 bytes."""
    return "0x" + "0" * 24 + value[2:]


async def address_activity(
    client: EtherscanClient,
    *,
    address_value: str,
    from_block: int,
    to_block: int,
    max_records: int,
    known_token_contracts: frozenset[str],
) -> ActivityResult:
    """Native transactions, internal ETH transfers and ERC-20 transfers that touch an address.

    ERC-20 transfers come from Transfer event logs (getLogs), not from tokentx, because only logs
    carry the log index: the stable position of a transfer inside its transaction. Without it the
    same transfer seen from the sender's and from the receiver's side could not be matched up.
    `max_records` applies to each source separately; `truncated` says whether any source hit it.
    """
    result = ActivityResult()
    transfers: list[Transfer] = []

    async def gather(
        module: str,
        action: str,
        params: dict[str, str],
        block_params: tuple[str, str],
        block_of: Callable[[dict[str, Any]], int],
        key_of: Callable[[dict[str, Any]], Hashable],
    ) -> list[tuple[dict[str, Any], int]]:
        collected = await collect(
            client,
            module=module,
            action=action,
            params=params,
            start_param=block_params[0],
            end_param=block_params[1],
            start_block=from_block,
            end_block=to_block,
            block_of=block_of,
            key_of=key_of,
            max_records=max_records,
        )
        result.truncated |= collected.truncated
        offset = len(result.snapshots)
        result.snapshots.extend(collected.snapshots)
        return [(row, offset + page) for row, page in collected.items]

    account_blocks = ("startblock", "endblock")

    def by_decimal_block(row: dict[str, Any]) -> int:
        return decimal_int(row.get("blockNumber"), "blockNumber")

    for row, evidence in await gather(
        "account",
        "txlist",
        {"address": address_value},
        account_blocks,
        by_decimal_block,
        lambda r: r.get("hash"),
    ):
        tx = transaction_from_txlist(row, evidence)
        result.transactions.append(tx)
        if (transfer := native_transfer(tx)) is not None:
            transfers.append(transfer)

    for row, evidence in await gather(
        "account",
        "txlistinternal",
        {"address": address_value},
        account_blocks,
        by_decimal_block,
        lambda r: (r.get("hash"), r.get("traceId")),
    ):
        if (transfer := internal_transfer(row, evidence)) is not None:
            transfers.append(transfer)

    topic = address_topic(address_value)
    for position in ("1", "2"):  # the address as sender (topic1), then as receiver (topic2)
        for row, evidence in await gather(
            "logs",
            "getLogs",
            {"topic0": ERC20_TRANSFER_TOPIC, f"topic0_{position}_opr": "and", f"topic{position}": topic},
            ("fromBlock", "toBlock"),
            lambda r: hex_int(r.get("blockNumber"), "blockNumber"),
            lambda r: (r.get("transactionHash"), r.get("logIndex")),
        ):
            if (transfer := erc20_transfer(row, evidence)) is not None:
                transfers.append(transfer)

    result.transfers = merge_transfers(transfers)
    result.transactions.sort(key=lambda t: (t.block_number, t.hash))
    await add_token_metadata(client, result, known_token_contracts)
    return result


async def transaction_detail(client: EtherscanClient, *, hash_value: str) -> ActivityResult | None:
    """One transaction with its receipt logs and internal calls; None if the chain does not know it.

    Used for transactions that touch a traced address only indirectly (e.g. a token transfer sent
    by someone else), whose sender, value, fee and status are not in the address queries.
    """
    result = ActivityResult()
    tx_fetch = await client.call("proxy", "eth_getTransactionByHash", txhash=hash_value)
    if tx_fetch.result is None:
        return None
    tx_index = result.add_snapshot(tx_fetch.snapshot)
    raw_tx = _object(tx_fetch.result, "transaction")

    receipt_fetch = await client.call("proxy", "eth_getTransactionReceipt", txhash=hash_value)
    if receipt_fetch.result is None:
        return None  # still pending: nothing final to record yet
    receipt_index = result.add_snapshot(receipt_fetch.snapshot)
    receipt = _object(receipt_fetch.result, "receipt")

    block_tag = raw_tx.get("blockNumber")
    block_fetch = await client.call("proxy", "eth_getBlockByNumber", tag=str(block_tag), boolean="false")
    block_index = result.add_snapshot(block_fetch.snapshot)
    block = _object(block_fetch.result, "block")
    block_time = unix_time(hex_int(block.get("timestamp"), "timestamp"))

    status = TransactionStatus.SUCCESS if receipt.get("status") == "0x1" else TransactionStatus.FAILED
    tx = Transaction(
        hash=hash_value,
        block_number=hex_int(block_tag, "blockNumber"),
        block_time=block_time,
        from_address=address(raw_tx.get("from"), "from"),
        to_address=optional_address(raw_tx.get("to"), "to"),
        created_contract=optional_address(receipt.get("contractAddress"), "contractAddress"),
        value_wei=str(hex_int(raw_tx.get("value"), "value")),
        # effectiveGasPrice is what was actually paid per gas unit after EIP-1559.
        fee_wei=str(
            hex_int(receipt.get("gasUsed"), "gasUsed")
            * hex_int(receipt.get("effectiveGasPrice"), "effectiveGasPrice")
        ),
        status=status,
        evidence=(tx_index, receipt_index, block_index),
    )
    result.transactions.append(tx)
    transfers: list[Transfer] = []
    if (native := native_transfer(tx)) is not None:
        transfers.append(native)

    if status is TransactionStatus.SUCCESS:
        logs = receipt.get("logs")
        if not isinstance(logs, list):
            raise MalformedRecordError("receipt.logs: expected a list")
        for log in logs:
            row = {**_object(log, "log"), "timeStamp": hex(int(block_time.timestamp()))}
            if (transfer := erc20_transfer(row, receipt_index)) is not None:
                transfers.append(transfer)

        internal_fetch = await client.call("account", "txlistinternal", txhash=hash_value)
        internal_index = result.add_snapshot(internal_fetch.snapshot)
        rows = internal_fetch.result
        if not isinstance(rows, list):
            raise MalformedRecordError("txlistinternal: expected a list")
        for row in rows:
            if (
                transfer := internal_transfer(
                    _object(row, "internal call"),
                    internal_index,
                    tx_hash_value=hash_value,
                    block_time=block_time,
                )
            ) is not None:
                transfers.append(transfer)

    result.transfers = merge_transfers(transfers)
    await add_token_metadata(client, result, frozenset())
    return result


async def add_token_metadata(client: EtherscanClient, result: ActivityResult, known: frozenset[str]) -> None:
    """Looks up symbol and decimals once per token contract the caller does not already know.

    tokentx with a contract address and offset=1 returns one transfer of that token, and every
    tokentx row carries the token's name, symbol and decimals.
    """
    contracts = sorted({t.token_contract for t in result.transfers if t.token_contract} - known)
    for contract in contracts:
        fetched = await client.call(
            "account", "tokentx", contractaddress=contract, page="1", offset="1", sort="asc"
        )
        index = result.add_snapshot(fetched.snapshot)
        rows = fetched.result if isinstance(fetched.result, list) else []
        first = rows[0] if rows and isinstance(rows[0], dict) else {}
        decimals_text = first.get("tokenDecimal")
        decimals = int(decimals_text) if isinstance(decimals_text, str) and decimals_text.isdigit() else None
        result.assets.append(
            Asset(
                contract=contract,
                symbol=clean_token_text(first.get("tokenSymbol")),
                name=clean_token_text(first.get("tokenName")),
                decimals=decimals if decimals is not None and decimals <= 255 else None,
                evidence=(index,),
            )
        )


def clean_token_text(value: Any) -> str | None:
    """Token names are attacker-chosen. Drop control and format characters (e.g. right-to-left
    overrides that can disguise text) and cap the length. Output encoding is still the UI's job."""
    if not isinstance(value, str):
        return None
    kept = "".join(ch for ch in value if unicodedata.category(ch)[0] != "C")
    cleaned = kept.strip()[:MAX_TOKEN_TEXT]
    return cleaned or None


def _object(value: Any, what: str) -> dict[str, Any]:
    if not isinstance(value, dict):
        raise MalformedRecordError(f"{what}: expected an object")
    return value
