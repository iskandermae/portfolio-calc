# Story: Account Cash Statistics

**Status: DONE — open questions resolved (see Decisions).**

## Description
Show, per account, where the cash went: total in, total out, buys, sells, dividends,
interest, fees, taxes, and the resulting cash balance. No inflation adjustment, ever (no
toggle). The figures sit on the same page as the portfolio cash-flow analytics (story 11, the
Current Portfolio Value page) in a separate tab, so the user can compare the two side by side.

## Acceptance Criteria
- [x] Current Portfolio Value page gets a tab strip (same `nav-tabs` look as
      `Vocabularies.razor`): **Positions** (today's grid, unchanged) and **Cash by account**.
- [x] Cash by account: one row per account (+ a "All accounts" total row), columns in base
      currency, using the existing sign convention (in/profit positive, out/cost negative):
      - Deposits (IN) — `CashTransaction` Deposit
      - Withdrawals (OUT) — `CashTransaction` Withdrawal
      - Buys — `SecurityTransaction` Buy `Amount`
      - Sells — `SecurityTransaction` Sell `Amount`
      - Dividends — `SecurityTransaction` Dividend `Amount` (gross)
      - Interest — `CashTransaction` Interest
      - Fees — security-transaction `FeeAmount` + cash-transaction `FeeAmount`
      - Taxes — dividend `TaxAmount` + standalone `Tax` transactions
      - **Cash balance** — sum of all columns above (so the row visibly adds up)
- [x] `TransferIn` contributes nothing (no cash moved).
- [x] Each amount is converted to base currency at its own transaction date
      (`BaseCurrencyConversionService`) — same basis as story 11, so figures are comparable.
- [x] A transaction whose FX can't be resolved is left out of that row's figures, the row is
      highlighted as incomplete and a warning is logged (same behaviour as story 11's
      `IsFullyResolved`).
- [x] The account filter bar applies to this tab too; the currency filter does not (the tab
      is in base currency) — see Q4.
- [x] Every column header has a hover hint saying what it sums and from which transaction
      types (as on Portfolio Value). Hints of the columns the current imports make
      imperfect state it explicitly: **Withdrawals (OUT)** and **Cash balance** (T212
      withdrawals/currency conversions/card and other actions are not imported; IBKR
      FX-conversion trades are skipped), **Fees** (IBKR non-commission fees and T212 non-trade
      fees are not imported), **Interest/Dividends/Taxes** only as far as the brokers' rows are
      recognised. The balance hint also says it is a base-currency book balance at
      transaction-date FX, not the broker's statement figure.
- [x] Unit tests: per-column sums, sign handling, TransferIn ignored, balance = sum of
      columns, multi-account separation, unresolved FX flags the row.

## Technical Notes
- New `Application/Cash/AccountCashStatisticsService` (logic ⇒ Application layer). Uses
  `ICashTransactionRepository.GetAllAsync` and `ISecurityTransactionRepository.GetAllAsync`
  (both already exist and load Account) — **no new repository methods**.
- Pure aggregation (grouping + summing already-converted amounts) should be a testable
  non-UI class, separate from the FX-resolving loop.
- Tab strip lives in `PortfolioValueReport.razor`; extract the cash tab body into its own
  component so the page doesn't grow further. The existing grid/analytics code is untouched.
- Fee/tax FX: fee converts via its own `FeeCurrency`, tax via the transaction `Currency`
  (same as `PositionPerformanceService.ResolveFeeAndTaxAsync` — reuse/extract rather than
  copy it).

## Known discrepancies vs. the Position analytics (affects the user's comparison)
These make the two views differ even when both are correct. To be stated in the page footer
or hints, not "fixed" here:
1. Portfolio Value lists only **currently held** positions (`GetCurrentPositionsAsync` drops
   qty 0), so Net outflow / Dividends / Fees+taxes there omit fully-sold positions; the cash
   tab covers **all** history. Totals will not match unless the user has no closed positions.
2. Position "Net outflow" values `TransferIn` as a synthetic cost; cash tab ignores it.
3. Position "Fees+taxes" has only security-transaction fees; the cash tab also includes
   cash-transaction fees.
4. Position view does not include deposits/withdrawals/interest at all (they're not tied to
   a position).

## Data-completeness caveats (affect the *balance*, not the code)
- T212 importer skips `Withdrawal`, currency-conversion, card and other actions as
  "unrecognized"; IBKR skips any cash type other than deposits/withdrawals/interest/dividends/
  tax (e.g. fees, other cash items) and ignores FX-conversion trades. A computed balance is
  only as good as what was imported — it will not equal the broker's statement while those rows
  are dropped. Needs a decision (Q2).
- Importer dedup (Account+Amount+Date+Currency) silently drops two identical same-day
  cash movements — would understate IN/OUT. Existing smell, not in scope; raise as a task.

## Dependencies / Decisions
- Depends on [08](08-transactions-report.md), [09](09-portfolio-value-report.md),
  [11](11-position-performance-report.md).
- Balance basis: base currency, FX at transaction date (not per-currency, not today's FX).
- Import gaps (un-imported withdrawals/fees/other cash rows): accepted, not fixed here —
  disclosed in column hints instead. Candidate follow-up story: import those rows.
- Placement: tab on the Portfolio Value page.
- Dividends and Interest are their own columns.
- Currency filter does not apply to the cash tab (base-currency figures); account filter does.
- Out of scope: inflation adjustment, date-range filter, per-currency cash ledger, editing
  or manually entering balances, reconciliation against broker statements.

## Implementation Notes
- `Application/Cash/`: `AccountCashStatisticsService` (FX loop; emits one `CashContribution` per
  amount/fee/tax, null = FX unresolved) → `AccountCashStatisticsAggregator` (pure grouping, `Total`).
- The fee/tax "zero or missing is 0" conversion was extracted into
  `BaseCurrencyConversionService.ConvertOptionalToBaseCurrencyAsync`, now used by both this service and
  `PositionPerformanceService.ResolveFeeAndTaxAsync`.
- UI: `Gui/Components/CashByAccountTab.razor`; `AccountCurrencyFilterBar` got `ShowCurrency` (hidden on
  the cash tab). The shared account filter's options on the cash tab come from the cash data (accounts
  with no currently held position appear there); the total row follows the filter.
- The cash tab is created on selection, so switching tabs reloads it (provider calls are memoized per page).
