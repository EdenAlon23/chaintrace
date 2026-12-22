"""Internal chain-data endpoints called by the .NET trace worker."""

import re
from typing import Annotated

from fastapi import APIRouter, Depends, HTTPException, Request, status
from pydantic import BaseModel, ConfigDict, Field, field_validator, model_validator
from pydantic.alias_generators import to_camel

from app.chain.activity import ActivityResult, address_activity, transaction_detail
from app.chain.models import Asset, Transaction, Transfer
from app.etherscan.client import EtherscanClient
from app.evidence.snapshot import COLLECTOR_VERSION, Snapshot
from app.security import require_internal_token

MAX_BLOCK = 999_999_999
_ADDRESS = re.compile(r"^0x[0-9a-fA-F]{40}$")

router = APIRouter(prefix="/internal/v1/eth", dependencies=[Depends(require_internal_token)])


class _Request(BaseModel):
    # extra="forbid": an unknown field is a client bug, so reject it instead of ignoring it.
    model_config = ConfigDict(alias_generator=to_camel, populate_by_name=True, extra="forbid")


class AddressActivityRequest(_Request):
    address: str = Field(pattern=_ADDRESS.pattern)
    from_block: int = Field(default=0, ge=0, le=MAX_BLOCK)
    to_block: int = Field(default=MAX_BLOCK, ge=0, le=MAX_BLOCK)
    max_records: int = Field(default=1000, ge=1, le=10_000)
    # Tokens whose metadata the caller already stores, so we do not spend calls looking them up.
    known_token_contracts: list[str] = Field(default_factory=list, max_length=1000)

    @field_validator("address")
    @classmethod
    def lowercase_address(cls, value: str) -> str:
        return value.lower()

    @field_validator("known_token_contracts")
    @classmethod
    def valid_contracts(cls, values: list[str]) -> list[str]:
        if any(not _ADDRESS.match(value) for value in values):
            raise ValueError("every known token contract must be an address")
        return [value.lower() for value in values]

    @model_validator(mode="after")
    def ordered_range(self) -> "AddressActivityRequest":
        if self.from_block > self.to_block:
            raise ValueError("fromBlock must not be after toBlock")
        return self


class TransactionRequest(_Request):
    tx_hash: str = Field(pattern=r"^0x[0-9a-fA-F]{64}$")

    @field_validator("tx_hash")
    @classmethod
    def lowercase_hash(cls, value: str) -> str:
        return value.lower()


class ChainDataResponse(BaseModel):
    model_config = ConfigDict(alias_generator=to_camel, populate_by_name=True)

    chain_id: int = 1
    subject: str
    transactions: list[Transaction]
    transfers: list[Transfer]
    assets: list[Asset]
    snapshots: list[Snapshot]
    truncated: bool
    collector_version: str = COLLECTOR_VERSION

    @classmethod
    def of(cls, subject: str, result: ActivityResult) -> "ChainDataResponse":
        return cls(
            subject=subject,
            transactions=result.transactions,
            transfers=result.transfers,
            assets=result.assets,
            snapshots=result.snapshots,
            truncated=result.truncated,
        )


def get_etherscan(request: Request) -> EtherscanClient:
    client: EtherscanClient | None = request.app.state.etherscan
    if client is None:
        raise HTTPException(status.HTTP_503_SERVICE_UNAVAILABLE, "Etherscan API key is not configured")
    return client


Etherscan = Annotated[EtherscanClient, Depends(get_etherscan)]


@router.post("/address-activity", response_model_by_alias=True)
async def post_address_activity(body: AddressActivityRequest, client: Etherscan) -> ChainDataResponse:
    result = await address_activity(
        client,
        address_value=body.address,
        from_block=body.from_block,
        to_block=body.to_block,
        max_records=body.max_records,
        known_token_contracts=frozenset(body.known_token_contracts),
    )
    return ChainDataResponse.of(body.address, result)


@router.post("/transaction", response_model_by_alias=True)
async def post_transaction(body: TransactionRequest, client: Etherscan) -> ChainDataResponse:
    result = await transaction_detail(client, hash_value=body.tx_hash)
    if result is None:
        raise HTTPException(status.HTTP_404_NOT_FOUND, "Transaction not found or not yet mined")
    return ChainDataResponse.of(body.tx_hash, result)
