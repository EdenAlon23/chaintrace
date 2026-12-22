# 0006. Deterministic PDF reports with QuestPDF, verified by hash

Date: 2026-12-22. Status: accepted, with a licence caveat for public-sector use.

## Context
An investigator hands a court a report. The court, the defence or a colleague later must be able
to answer two questions: is this the file we issued, and does it still match the case records?

## Decision
- A report is two things stored together, append-only: canonical report data (schema
  `chaintrace.report/1`: case, notes, evidence with content hashes, cited source responses) and
  the PDF rendered from it. Both SHA-256s are stored and checked by the database.
- Rendering is deterministic: QuestPDF with embedded fonts (Liberation Sans and Mono, SIL OFL 1.1,
  which cover Hebrew), system fonts off, PDF creation and modification dates set to the issue time.
  Same data and template version give the same bytes, which a unit test checks in English and
  Hebrew.
- Verify re-checks both hashes, re-renders, and rebuilds the data from today's records, listing
  any note, evidence item or source that changed. A received PDF is checked by hashing it in the
  browser; only the hash is sent.
- Rejected: HTML-to-PDF with a headless browser (large image, output changes with browser
  versions), and PDF/A (more metadata that varies per run, and not required yet).

## Consequences
- "Same case data gives the same data hash" and "one altered transfer row is detected and named"
  are both covered by tests, the second with a real `DISABLE TRIGGER` attack.
- The template version is stored with each report; a future template keeps old reports
  verifiable by hash, and re-rendering is checked only with the template that drew them.
- **Licence.** QuestPDF is free under its Community licence for individuals and small companies,
  which covers this portfolio project. Its licence 3.0 (effective 6 July 2026) excludes
  public-sector entities and government agencies from the Community tier. A police deployment
  would need a paid QuestPDF licence, or a switch to another renderer behind the same
  `IReportRenderer` interface.
- Cost: stored PDFs (a few hundred kB each) are never deleted.
