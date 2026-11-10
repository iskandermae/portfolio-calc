# Story: Import Dedup That Keeps Identical Same-Day Rows

## Description
Importers skip a mapped transaction if any stored one has the same Account(+Security) +
Amount + Date + Currency. That makes re-import idempotent, but also drops genuinely identical
rows (two equal deposits on one day, split fills of the same size and price, two same-day
`TransferIn`s of one security), understating IN/OUT/Buys/Sells and anything built on them
(e.g. story 16). Replace it with count-based (multiset) dedup.

## Acceptance Criteria
- [ ] Per import run, for each dedup key, the number of rows already stored is counted once
      up front (`existing[k]`); the k-th incoming row with that key (counting within the
      run) is skipped only if k <= `existing[k]`, otherwise inserted.
- [ ] Re-importing an unchanged file inserts nothing (IBKR and T212, cash and security
      transactions, dividends/taxes, `TransferIn`).
- [ ] A file containing two identical same-day rows imports both on a fresh database.
- [ ] A file overlapping stored data (file has N rows of a key, DB has M < N) inserts exactly
      N - M.
- [ ] Dividend/tax groups (IBKR aggregates rows per Security+Date before mapping) keep
      working: dedup still applies to the mapped transaction, not raw rows.
- [ ] The "`TransferIn` same-day different quantity" limitation noted in
      `IbkrImportService.ProcessTransferAsync` is resolved by this change; update/remove the
      comment.
- [ ] Unit tests for each of the above, in both importers' test suites.

## Technical Notes
- One shared helper (e.g. `Application/Import/ImportDedup`) replaces the four near-identical
  `AlreadyImportedAsync` methods (cash + security, IBKR + T212). It is built from the existing
  `GetByAccountAsync` / `GetByPositionAsync`; **no new repository methods, no migration.**
- Key stays Account(+Security via Position) + Amount + Date + Currency — only the matching
  changes from "exists" to "count".
- Counts for a position/account are loaded lazily on first use in a run and cached for that
  run only; the tracker must not outlive one `ImportAsync` call.
- Add a `doc/decisions.md` entry: dedup is count-based, and why (identical legitimate rows).

## Known limitations (unchanged, accepted)
- Deleting a transaction and re-importing the file brings it back.
- A broker restating a row with a corrected amount imports as a new row.
- Broker-supplied transaction IDs (IBKR `transactionID`, T212 `ID`) would be exact, but need
  a migration and confirmation that the exports contain them; revisit only if this proves
  insufficient.

## Dependencies / Open Questions
- Builds on [02](02-import-ibkr-transactions.md) and [14](14-import-trading212-transactions.md).
- Should land before or together with [16](16-account-cash-statistics.md), whose totals are
  understated while identical rows are dropped.
- Existing databases may already be missing rows dropped by the old rule; re-importing the
  original files after this story restores them (no migration needed).
