# Story: Import Remaining IBKR Cash Rows (Fees, Interest Paid, ...)

## Description
`IbkrImportService.ProcessCashTransactionAsync` imports only Deposits/Withdrawals, Broker
Interest Received and the dividend/withholding-tax group; every other `CashTransaction`
`type` lands in `Unrecognized` and never reaches the database. Cash that really left (or
entered) the account is therefore missing from the account cash statistics (story 16: Fees,
Interest, Cash balance). Import those rows. FX-conversion trades stay skipped (out of scope).

## Acceptance Criteria
- [ ] Step 1 (investigation, before coding): list the distinct cash `type` values and counts
      in the user's real export that currently end up as Unrecognized, and agree the mapping
      below with the user. Do **not** copy amounts/dates/IDs into the repo or chat (see
      CLAUDE.md); only type names and counts.
- [ ] New `CashTransactionType.Fee` for account-level broker charges not tied to a trade
      (e.g. IBKR "Other Fees", market-data/account fees). Amount negative. Appended to the enum
      (values of existing types unchanged; no migration needed if stored as int).
- [ ] Broker interest *paid* (e.g. "Broker Interest Paid", negative amount) is imported.
      Decide while implementing: allow negative `Interest` amounts (relax
      `CashTransaction.Validate`, which currently requires > 0 for everything but Withdrawal)
      versus a separate type. Prefer relaxing `Interest` to a signed total, same reasoning as
      the existing signed `Tax` transaction; record the choice in `doc/decisions.md`.
- [ ] Each remaining type found in step 1 is either mapped to an existing/new
      `CashTransactionType`, or deliberately left in Unrecognized with a reason recorded in
      the story notes. No type is silently dropped.
- [ ] `TransactionCategoryClassifier` classifies every new type (Fee = Secondary).
- [ ] `IbkrConstants` holds every new IBKR literal; no string literals in the service.
- [ ] Sign is preserved as IBKR reports it (sign convention in `doc/decisions.md`).
- [ ] Dedup follows story 17 (count-based). Re-import adds nothing.
- [ ] Transactions page shows the new type(s) correctly (type filter/Details formatter).
- [ ] Story 16's **Fees** column also sums cash transactions of type `Fee`, and the column
      hints for Fees/Interest/Cash balance drop the IBKR caveat; update story 16 and
      `AccountCashStatisticsService` if already built.
- [ ] Unit tests: each new type maps with correct type/sign/currency, validation accepts
      them, re-import is a no-op, classifier covers them.

## Technical Notes
- Keep one flat mapping from IBKR cash `type` → `CashTransactionType`, not a switch per
  type duplicating the insert code (the existing Deposit/Interest branches are near-copies —
  fold them into the mapping while here, since this story touches the pattern).
- `CashTransaction.FeeAmount` (a fee attached to a cash movement) stays as is; `Fee` is a
  standalone charge. Document the distinction in the enum comment.
- Out of scope: IBKR sections currently listed as unhandled (TransactionTaxes, TradeTransfers,
  CorporateActions) and FX-conversion trades — separate stories if they turn out to matter.

## Dependencies / Open Questions
- Depends on [02](02-import-ibkr-transactions.md); should follow [17](17-import-dedup-identical-rows.md).
- Improves [16](16-account-cash-statistics.md) accuracy.
- Open: whether the real export contains any such rows at all (step 1 decides the final scope).
