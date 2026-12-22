import json

import pytest

from app.evidence.canonical import CanonicalizationError, canonical_bytes, canonical_bytes_of_json, sha256_hex
from app.evidence.snapshot import build_snapshot


def test_rfc8785_section_3_2_2_example() -> None:
    """Known-answer test: the input and output printed in RFC 8785, section 3.2.2."""
    raw = (
        b'{"numbers": [333333333.33333329, 1E30, 4.50, 2e-3, 0.000000000000000000000000001],'
        b' "string": "\\u20ac$\\u000F\\u000aA\'\\u0042\\u0022\\u005c\\\\\\"\\/",'
        b' "literals": [null, true, false]}'
    )
    expected = (
        '{"literals":[null,true,false],"numbers":[333333333.3333333,1e+30,4.5,0.002,1e-27],'
        '"string":"\u20ac$\\u000f\\nA\'B\\"\\\\\\\\\\"/"}'
    ).encode()
    assert canonical_bytes_of_json(raw) == expected


def test_rfc8785_section_3_2_3_sorts_keys_by_utf16_code_units() -> None:
    """Known-answer test: the property-sorting example of RFC 8785, section 3.2.3."""
    value = {
        "\u20ac": "Euro Sign",
        "\r": "Carriage Return",
        "\ufb33": "Hebrew Letter Dalet With Dagesh",
        "1": "One",
        "\U0001f600": "Emoji: Grinning Face",
        "\u0080": "Control",
        "\u00f6": "Latin Small Letter O With Diaeresis",
    }
    keys_in_output = list(json.loads(canonical_bytes(value)).keys())
    assert keys_in_output == ["\r", "1", "\u0080", "\u00f6", "\u20ac", "\U0001f600", "\ufb33"]


def test_same_data_in_different_bytes_has_one_canonical_hash() -> None:
    a = b'{"status":"1","result":[{"hash":"0xab","value":"10"}],"message":"OK"}'
    b = b'{\n  "message": "OK",\n  "status": "1",\n  "result": [ {"value": "10", "hash": "0xab"} ]\n}'
    assert sha256_hex(a) != sha256_hex(b)
    assert sha256_hex(canonical_bytes_of_json(a)) == sha256_hex(canonical_bytes_of_json(b))


def test_changing_one_value_changes_the_hash() -> None:
    a = b'{"result":[{"value":"10"}]}'
    b = b'{"result":[{"value":"11"}]}'
    assert sha256_hex(canonical_bytes_of_json(a)) != sha256_hex(canonical_bytes_of_json(b))


def test_duplicate_keys_are_rejected() -> None:
    # {"value":"1","value":"999"} could be read either way by different parsers.
    with pytest.raises(CanonicalizationError):
        canonical_bytes_of_json(b'{"value":"1","value":"999"}')


@pytest.mark.parametrize("raw", [b"<html>502 Bad Gateway</html>", b'{"n": NaN}', b'{"n": 9007199254740993}'])
def test_input_without_a_canonical_form_is_rejected(raw: bytes) -> None:
    with pytest.raises(CanonicalizationError):
        canonical_bytes_of_json(raw)


def test_known_sha256() -> None:
    # SHA-256("abc") from FIPS 180-2, appendix B.1.
    assert sha256_hex(b"abc") == "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad"


def test_snapshot_hashes_raw_and_canonical_forms() -> None:
    from datetime import UTC, datetime

    raw = b'{"status":"1", "message":"OK", "result":[]}'
    snapshot = build_snapshot(
        source="etherscan",
        endpoint="v2/account/txlist",
        request_params={"module": "account", "action": "txlist", "chainid": "1"},
        response_raw=raw,
        http_status=200,
        fetched_at=datetime(2026, 12, 22, tzinfo=UTC),
    )
    assert snapshot.raw_sha256 == sha256_hex(raw)
    assert snapshot.canonical_sha256 == sha256_hex(b'{"message":"OK","result":[],"status":"1"}')
    assert snapshot.request_canonical == '{"action":"txlist","chainid":"1","module":"account"}'
