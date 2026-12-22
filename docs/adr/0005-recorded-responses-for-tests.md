# 0005. Test against recorded real Etherscan responses (cassettes)

Date: 2026-12-22. Status: accepted.

## Context
Tests that call Etherscan are slow, flaky, spend the daily quota and need the API key in CI.
Hand-written fakes only prove the code matches what we *think* Etherscan sends.

## Decision
Record real responses once with `python -m app.tools.record_cassette` and replay them byte for byte
in tests. The recorder strips `apikey` from every request and refuses to save a file that still
contains one. Hand-written fakes remain for edge cases (errors, rate limits) and are marked
SYNTHETIC.

## Consequences
- The first cassette (Ronin bridge exploiter, March 2022) checks the publicly reported 173,600 ETH
  and 25.5M USDC withdrawals, exact to the wei.
- Replayed snapshots hash exactly like the originals, so evidence code is tested on real bytes.
- Recording it exposed a real bug: the recorder passed a gzip header on with a body it had already
  decompressed. Fixed with a test.
- Cost: cassettes are large (≈2 MB) and go stale if Etherscan changes its format; re-record then.
