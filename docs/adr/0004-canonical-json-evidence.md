# 0004. Freeze evidence as RFC 8785 canonical JSON with SHA-256, append-only

Date: 2026-12-22. Status: accepted.

## Context
Evidence must mean the same thing in a year as on the day it was pinned, and anyone must be able
to check that. Hashing ordinary JSON fails: two serialisers can write the same data with different
key order, spacing or number format, giving different hashes for equal content.

## Decision
- Evidence is serialised as RFC 8785 (JSON Canonicalization Scheme) bytes and stored as is, with
  its SHA-256. A database check constraint enforces `content_sha256 = sha256(content)`.
- Notes, evidence and reports are append-only: triggers refuse UPDATE, DELETE and TRUNCATE. A
  correction is a new note that points at the old one.
- Amounts are kept as exact integers (`numeric(78,0)`, strings in JSON), never floats.

## Consequences
- Anyone can download the bytes and run `sha256sum`. Both the Python and the C# serialisers follow
  RFC 8785, each with its own tests against the RFC's examples.
- Mistakes are corrected in the open, which is what a court expects of a case file.
- Cost: storage grows and never shrinks; deleting data for legal reasons will need a documented,
  audited procedure (phase 3).
