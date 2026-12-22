"""Records a cassette from the live Etherscan API.

Run on a machine that has the key in its environment (never on the command line, where it would
land in shell history):

    ANALYTICS_INTERNAL_TOKEN=x ANALYTICS_ETHERSCAN_API_KEY=... \\
        python -m app.tools.record_cassette address 0x... --to-block 19000000 --out tests/cassettes/name.json
    python -m app.tools.record_cassette transaction 0x... --out tests/cassettes/name.json

Pin --to-block so the recording describes a fixed piece of history: later blocks never change it.
"""

import argparse
import asyncio
from pathlib import Path

import httpx

from app.chain.activity import address_activity, transaction_detail
from app.config import get_settings
from app.etherscan.cassette import RecordingTransport
from app.etherscan.client import EtherscanClient
from app.etherscan.rate_limit import TokenBucket


async def record(kind: str, subject: str, to_block: int, max_records: int, out: Path) -> None:
    settings = get_settings()
    if settings.etherscan_api_key is None:
        raise SystemExit("ANALYTICS_ETHERSCAN_API_KEY is not set")
    recorder = RecordingTransport()
    async with httpx.AsyncClient(transport=recorder, timeout=settings.etherscan_timeout_seconds) as http:
        client = EtherscanClient(
            http,
            api_key=settings.etherscan_api_key.get_secret_value(),
            bucket=TokenBucket(settings.etherscan_calls_per_second),
            base_url=settings.etherscan_base_url,
        )
        if kind == "address":
            await address_activity(
                client,
                address_value=subject.lower(),
                from_block=0,
                to_block=to_block,
                max_records=max_records,
                known_token_contracts=frozenset(),
            )
            description = f"address-activity {subject.lower()} blocks 0..{to_block} maxRecords {max_records}"
        else:
            await transaction_detail(client, hash_value=subject.lower())
            description = f"transaction {subject.lower()}"
    recorder.save(out, description)
    print(f"saved {len(recorder.interactions)} responses to {out}")


def main() -> None:
    parser = argparse.ArgumentParser(
        description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter
    )
    parser.add_argument("kind", choices=["address", "transaction"])
    parser.add_argument("subject", help="address or transaction hash")
    parser.add_argument("--to-block", type=int, default=999_999_999)
    parser.add_argument("--max-records", type=int, default=1000)
    parser.add_argument("--out", type=Path, required=True)
    args = parser.parse_args()
    asyncio.run(record(args.kind, args.subject, args.to_block, args.max_records, args.out))


if __name__ == "__main__":
    main()
