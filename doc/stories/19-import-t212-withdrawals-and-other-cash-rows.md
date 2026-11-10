# Story: Import Remaining Trading 212 Cash Rows (Withdrawals, ...) [Implement after first withdrawal example]

**Blocked: do not implement until the user provides a T212 CSV containing a withdrawal.**
The T212 action strings and column layout for those rows are unknown; guessing them would
repeat the mistake of story 14's constants being matched against unseen data.

## Description
`T212ImportService.ProcessRowAsync` recognizes only Deposit, Interest on cash, Dividend and
market/limit buy/sell; any other `Action` (withdrawals, currency conversion, card debits, other
fees ...) lands in `Unrecognized` and is never stored. The T212 account's OUT, Fees and cash
balance in story 16 are therefore understated.

## Acceptance Criteria
- [ ] Investigation first, with the sample in hand: list the distinct `Action` values and
      counts that end up Unrecognized (names and counts only — no amounts/dates in the repo
      or chat, see CLAUDE.md) and agree the mapping with the user.
- [ ] Withdrawal action → `CashTransactionType.Withdrawal` (negative amount; check whether T212
      reports the sign negative already — `Validate` requires negative).
- [ ] Other recurring non-trade cash actions found in the sample → mapped to an existing/new
      `CashTransactionType` (reuse `Fee` from story 18 for account-level charges), or left
      Unrecognized with a reason noted here.
- [ ] Currency-conversion actions: decide skip (like IBKR's FX trades) vs. import; if skipped,
      report them as `RecognizedButSkipped`, not Unrecognized.
- [ ] Literals added to `T212Constants`; dedup follows story 17; re-import is a no-op.
- [ ] Story 16 hints for OUT/Fees/Cash balance drop the T212 caveat.
- [ ] Unit tests with synthetic rows (no real data) for each mapped action.

## Dependencies / Open Questions
- Depends on [14](14-import-trading212-transactions.md); should follow
  [17](17-import-dedup-identical-rows.md) and [18](18-import-ibkr-other-cash-rows.md)
  (shares the new `Fee` type).
- Improves [16](16-account-cash-statistics.md) accuracy.
