"""Fetch snapshots: the evidence record for every response received from a data source."""

import base64
from datetime import datetime
from typing import Any

from pydantic import BaseModel, ConfigDict, Field
from pydantic.alias_generators import to_camel

from app.evidence.canonical import canonical_bytes, canonical_bytes_of_json, sha256_hex

COLLECTOR_VERSION = "chaintrace-analytics/0.2.0"


class Snapshot(BaseModel):
    """One response, byte for byte, plus what is needed to prove and reproduce it.

    The .NET API stores this as a fetch_snapshots row; every transfer it derives links back here.
    """

    model_config = ConfigDict(alias_generator=to_camel, populate_by_name=True, frozen=True)

    source: str
    endpoint: str
    # Canonical JSON of the request parameters with the API key removed: secrets never enter evidence.
    request_canonical: str
    response_raw_b64: str
    raw_sha256: str = Field(pattern=r"^[0-9a-f]{64}$")
    canonical_sha256: str = Field(pattern=r"^[0-9a-f]{64}$")
    http_status: int
    fetched_at: datetime
    collector_version: str = COLLECTOR_VERSION


def build_snapshot(
    *,
    source: str,
    endpoint: str,
    request_params: dict[str, Any],
    response_raw: bytes,
    http_status: int,
    fetched_at: datetime,
) -> Snapshot:
    """Hashes the raw bytes and their canonical form. Raises CanonicalizationError for non-JSON bodies."""
    return Snapshot(
        source=source,
        endpoint=endpoint,
        request_canonical=canonical_bytes(request_params).decode("utf-8"),
        response_raw_b64=base64.b64encode(response_raw).decode("ascii"),
        raw_sha256=sha256_hex(response_raw),
        canonical_sha256=sha256_hex(canonical_bytes_of_json(response_raw)),
        http_status=http_status,
        fetched_at=fetched_at,
    )
