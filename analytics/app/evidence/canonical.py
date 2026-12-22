"""RFC 8785 JSON Canonicalization Scheme (JCS) and SHA-256 helpers.

Why canonical JSON: the same data can be written as many different byte sequences (key order,
whitespace, escapes, number formats). Hashing raw bytes proves what was *received*; hashing the
canonical form proves what was *analysed*, and two parties who hold the same data always compute
the same hash. RFC 8785 is the IETF standard for that canonical form, so anyone can re-check a
ChainTrace hash with any conforming implementation, not just ours.

We use the Trail of Bits `rfc8785` implementation instead of writing our own: canonicalization has
subtle corner cases (UTF-16 key ordering, ECMAScript number formatting), and the known-answer tests
in tests/test_canonical.py pin its behaviour against the examples published in the RFC.
"""

import hashlib
import json
from typing import Any

import rfc8785


class CanonicalizationError(ValueError):
    """The input cannot be represented in RFC 8785 form (e.g. NaN, or an integer beyond 2^53)."""


def canonical_bytes(value: Any) -> bytes:
    """Serialises a JSON-compatible Python value to its RFC 8785 canonical UTF-8 bytes."""
    try:
        return rfc8785.dumps(value)
    except (rfc8785.CanonicalizationError, TypeError) as error:
        raise CanonicalizationError(str(error)) from error


def canonical_bytes_of_json(raw: bytes) -> bytes:
    """Parses raw JSON bytes and returns their canonical form.

    Duplicate keys are rejected: RFC 8785 requires unique names, and silently keeping the last
    duplicate would let two different raw bodies claim the same canonical hash.
    """

    def reject_duplicates(pairs: list[tuple[str, Any]]) -> dict[str, Any]:
        result: dict[str, Any] = {}
        for key, item in pairs:
            if key in result:
                raise CanonicalizationError(f"duplicate JSON key: {key!r}")
            result[key] = item
        return result

    try:
        parsed = json.loads(raw, object_pairs_hook=reject_duplicates)
    except json.JSONDecodeError as error:
        raise CanonicalizationError(f"not valid JSON: {error.msg}") from error
    return canonical_bytes(parsed)


def sha256_hex(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()
