"""Normalization rules. SYNTHETIC TEST DATA: field names follow the Etherscan docs, values invented."""

from datetime import UTC, datetime
from typing import Any

import pytest

from app.chain.models import TransactionStatus, TransferKind
from app.chain.normalize import (
    ERC20_TRANSFER_TOPIC,
    MalformedRecordError,
    erc20_transfer,
    hex_int,
    internal_transfer,
    merge_transfers,
    native_transfer,
    transaction_from_txlist,
)
from tests.fakes.etherscan import amount_word, hex_topic

ALICE = "0x" + "a" * 40
BOB = "0x" + "b" * 40
TOKEN = "0x" + "c" * 40
TX = "0x" + "1" * 64


def txlist_row(**overrides: str) -> dict[str, Any]:
    row = {
        "blockNumber": "100",
        "timeStamp": "1700000000",
        "hash": TX.upper().replace("0X", "0x"),
        "from": ALICE.upper().replace("0X", "0x"),
        "to": BOB,
        "value": "5000000000000000000",
        "gas": "21000",
        "gasPrice": "20000000000",
        "gasUsed": "21000",
        "isError": "0",
        "txreceipt_status": "1",
        "contractAddress": "",
    }
    return {**row, **overrides}


def log_row(**overrides: Any) -> dict[str, Any]:
    row = {
        "address": TOKEN,
        "topics": [ERC20_TRANSFER_TOPIC, hex_topic(ALICE), hex_topic(BOB)],
        "data": amount_word(1_000_000),
        "blockNumber": "0x64",
        "timeStamp": "0x6553f100",
        "logIndex": "0x",
        "transactionHash": TX,
        "transactionIndex": "0x",
    }
    return {**row, **overrides}


def test_transaction_is_lowercased_and_fee_is_gas_used_times_price() -> None:
    tx = transaction_from_txlist(txlist_row(), snapshot_index=4)
    assert tx.hash == TX and tx.from_address == ALICE
    assert tx.fee_wei == str(21000 * 20_000_000_000)
    assert tx.block_time == datetime(2023, 11, 14, 22, 13, 20, tzinfo=UTC)
    assert tx.status is TransactionStatus.SUCCESS
    assert tx.evidence == (4,)


def test_successful_value_transaction_gives_a_native_transfer() -> None:
    transfer = native_transfer(transaction_from_txlist(txlist_row(), 0))
    assert transfer is not None
    assert (transfer.kind, transfer.from_address, transfer.to_address, transfer.amount_raw) == (
        TransferKind.NATIVE,
        ALICE,
        BOB,
        "5000000000000000000",
    )


@pytest.mark.parametrize("overrides", [{"isError": "1"}, {"txreceipt_status": "0"}, {"value": "0"}])
def test_failed_or_zero_value_transactions_move_nothing(overrides: dict[str, str]) -> None:
    assert native_transfer(transaction_from_txlist(txlist_row(**overrides), 0)) is None


def test_contract_creation_sends_value_to_the_new_contract() -> None:
    tx = transaction_from_txlist(txlist_row(to="", contractAddress=TOKEN), 0)
    transfer = native_transfer(tx)
    assert tx.to_address is None and transfer is not None and transfer.to_address == TOKEN


def test_internal_transfer_keeps_its_trace_id() -> None:
    row = {
        "blockNumber": "100",
        "timeStamp": "1700000000",
        "hash": TX,
        "from": ALICE,
        "to": BOB,
        "value": "7",
        "contractAddress": "",
        "type": "call",
        "traceId": "0_1_2",
        "isError": "0",
    }
    transfer = internal_transfer(row, 2)
    assert transfer is not None and transfer.trace_id == "0_1_2" and transfer.kind is TransferKind.INTERNAL


def test_reverted_internal_call_moves_nothing() -> None:
    row = {
        "blockNumber": "100",
        "timeStamp": "1",
        "hash": TX,
        "from": ALICE,
        "to": BOB,
        "value": "7",
        "traceId": "0",
        "isError": "1",
    }
    assert internal_transfer(row, 0) is None


def test_erc20_log_is_decoded_from_topics_and_data() -> None:
    transfer = erc20_transfer(log_row(), 1)
    assert transfer is not None
    assert (transfer.from_address, transfer.to_address, transfer.token_contract) == (ALICE, BOB, TOKEN)
    assert transfer.amount_raw == "1000000"
    assert transfer.log_index == 0  # Etherscan writes zero as a bare "0x"
    assert transfer.block_number == 100


def test_erc721_transfer_with_four_topics_is_not_treated_as_erc20() -> None:
    nft = log_row(topics=[ERC20_TRANSFER_TOPIC, hex_topic(ALICE), hex_topic(BOB), amount_word(42)], data="0x")
    assert erc20_transfer(nft, 0) is None


def test_other_events_are_ignored() -> None:
    assert erc20_transfer(log_row(topics=["0x" + "f" * 64, hex_topic(ALICE), hex_topic(BOB)]), 0) is None


def test_the_largest_uint256_survives_as_an_exact_string() -> None:
    transfer = erc20_transfer(log_row(data="0x" + "f" * 64), 0)
    assert transfer is not None and transfer.amount_raw == str(2**256 - 1)


@pytest.mark.parametrize(
    "row",
    [
        txlist_row(value="-1"),
        txlist_row(value="1e18"),
        txlist_row(**{"from": "0x123"}),
        txlist_row(hash="0xnothex"),
        txlist_row(value=str(2**256)),
    ],
)
def test_malformed_records_are_rejected_not_guessed(row: dict[str, Any]) -> None:
    with pytest.raises(MalformedRecordError):
        transaction_from_txlist(row, 0)


def test_hex_quantities() -> None:
    assert hex_int("0x", "f") == 0 and hex_int("0x1a", "f") == 26
    with pytest.raises(MalformedRecordError):
        hex_int("1a", "f")


def test_the_same_transfer_seen_twice_is_kept_once_with_both_sources() -> None:
    as_sender = erc20_transfer(log_row(), 3)
    as_receiver = erc20_transfer(log_row(), 7)
    assert as_sender is not None and as_receiver is not None
    merged = merge_transfers([as_receiver, as_sender])
    assert len(merged) == 1 and merged[0].evidence == (3, 7)


def test_conflicting_copies_of_one_transfer_are_an_error() -> None:
    a = erc20_transfer(log_row(), 0)
    b = erc20_transfer(log_row(data=amount_word(2)), 1)
    assert a is not None and b is not None
    with pytest.raises(MalformedRecordError, match="conflicting"):
        merge_transfers([a, b])


def test_merge_orders_by_block_then_hash_then_kind_then_position() -> None:
    late = erc20_transfer(log_row(blockNumber="0x65"), 0)
    second = erc20_transfer(log_row(logIndex="0x2"), 0)
    first = erc20_transfer(log_row(logIndex="0x1"), 0)
    native = native_transfer(transaction_from_txlist(txlist_row(), 0))
    ordered = merge_transfers([t for t in (late, second, native, first) if t is not None])
    assert [(t.block_number, t.kind.value, t.log_index) for t in ordered] == [
        (100, "Erc20", 1),
        (100, "Erc20", 2),
        (100, "Native", None),
        (101, "Erc20", 0),
    ]
