"""Normalized chain data, the shape the .NET API stores. Amounts are decimal strings: uint256 does
not fit in a JSON number without losing precision."""

from datetime import datetime
from enum import StrEnum

from pydantic import BaseModel, ConfigDict, Field
from pydantic.alias_generators import to_camel

ADDRESS_PATTERN = r"^0x[0-9a-f]{40}$"
TX_HASH_PATTERN = r"^0x[0-9a-f]{64}$"
UINT256_PATTERN = r"^(0|[1-9][0-9]{0,77})$"


class _Model(BaseModel):
    model_config = ConfigDict(alias_generator=to_camel, populate_by_name=True, frozen=True)


class TransferKind(StrEnum):
    NATIVE = "Native"
    INTERNAL = "Internal"
    ERC20 = "Erc20"


class TransactionStatus(StrEnum):
    SUCCESS = "Success"
    FAILED = "Failed"


class Transaction(_Model):
    hash: str = Field(pattern=TX_HASH_PATTERN)
    block_number: int = Field(ge=0)
    block_time: datetime
    from_address: str = Field(pattern=ADDRESS_PATTERN)
    # None when the transaction created a contract; the new contract is in created_contract.
    to_address: str | None = Field(default=None, pattern=ADDRESS_PATTERN)
    created_contract: str | None = Field(default=None, pattern=ADDRESS_PATTERN)
    value_wei: str = Field(pattern=UINT256_PATTERN)
    fee_wei: str = Field(pattern=UINT256_PATTERN)
    status: TransactionStatus
    # Indexes into the response's snapshots list: the responses this record was read from.
    evidence: tuple[int, ...]


class Transfer(_Model):
    tx_hash: str = Field(pattern=TX_HASH_PATTERN)
    kind: TransferKind
    # Position inside the transaction: log index for ERC-20, Etherscan trace id for internal
    # calls (e.g. "0_1"), absent for the native value. Together with tx_hash and kind it is the
    # transfer's identity, so the same transfer seen from two addresses is stored once.
    log_index: int | None = Field(default=None, ge=0)
    trace_id: str | None = Field(default=None, pattern=r"^[0-9]+(_[0-9]+)*$")
    block_number: int = Field(ge=0)
    block_time: datetime
    from_address: str = Field(pattern=ADDRESS_PATTERN)
    to_address: str = Field(pattern=ADDRESS_PATTERN)
    # None for ETH; the token contract for ERC-20.
    token_contract: str | None = Field(default=None, pattern=ADDRESS_PATTERN)
    amount_raw: str = Field(pattern=UINT256_PATTERN)
    evidence: tuple[int, ...]


class Asset(_Model):
    """Token metadata as the token contract reports it. Symbols are chosen by whoever deployed the
    contract, so a token calling itself "USDT" proves nothing: identify tokens by contract address."""

    contract: str = Field(pattern=ADDRESS_PATTERN)
    symbol: str | None = None
    name: str | None = None
    decimals: int | None = Field(default=None, ge=0, le=255)
    evidence: tuple[int, ...]
