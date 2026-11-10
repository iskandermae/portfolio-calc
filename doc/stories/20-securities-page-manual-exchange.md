# Story: Securities Page — Manually Set a Security's Exchange; T212 EUR Default Exchange

## Description
`Security.Exchange` drives the Yahoo symbol suffix (`ExchangeYahooSuffix` vocabulary) used for
price lookup. Trading 212's CSV has no listing exchange, so T212-created securities get a guess
(GBP → `MY_T212.L`) or nothing — a EUR security such as an Amsterdam-listed one is then looked
up under its bare symbol, Yahoo returns the US listing in USD, and the price comes back
`UnsupportedSecurity` (currency mismatch). Nothing in the app can edit `Security.Exchange`
after creation, and imports never update an existing security (decisions.md).

A `Security` is keyed by `Symbol` + `Currency`, so the same symbol traded in two currencies is
two `Security` rows, each with its own `Exchange` — the page edits each row independently.

## Acceptance Criteria
- [x] `T212Constants.ExchangeEurGuess = "MY_T212.AS"`; `T212ImportService.ResolveSecurityAsync`
      assigns it to newly created EUR securities (GBP keeps `MY_T212.L`; other currencies none).
      Existing securities are never touched. Existing tests extended.
- [x] `ISecurityRepository` gains `GetAllAsync` (page listing) and
      `UpdateExchangeAsync(int id, string? exchange)` (null/empty clears it); repository tests.
- [x] New `Securities` page (nav entry) lists every security: Symbol, Name, Currency, Exchange.
- [x] Exchange cell is editable via a `<input>` with a `<datalist>` filled from the
      `ExchangeYahooSuffix` vocabulary keys (suggestions + free text, simplest to build);
      saving persists via `UpdateExchangeAsync`; clearing the field sets it to null.
- [x] A value with no vocabulary entry is allowed but shown with a hint that prices will use
      the bare symbol until an `ExchangeYahooSuffix` entry exists (link to Vocabularies page).
- [x] After changing the exchange, the next price lookup uses the new suffix (covered by a
      test through `SecurityPriceService` / provider with a fake vocabulary).
- [x] Import and valuation behaviour unchanged otherwise (existing tests stay green).
- [x] `doc/decisions.md` entry: manual edit is the source of truth, imports never overwrite it;
      T212 guesses are `MY_T212.L` (GBP) and `MY_T212.AS` (EUR), mapped by the user in the
      vocabulary.

## Dependencies / Open Questions
- Depends on [14](14-import-trading212-transactions.md) (T212 guess) and story 04/07 (price cache).
- Failed lookups are not cached (only successful prices are stored), so fixing an exchange for a
  security with no prices needs no invalidation. Changing the exchange of a security that
  *already has* cached prices leaves them in place. Decided: leave as is (known
  limitation, noted on the page and in decisions.md); deleting that security's cached prices
  would need a new `ISecurityPriceRepository` method.
- The `MY_T212.AS` → `.AS` vocabulary entry is user data, not seeded — the user adds it (not
  seeded — decided against a migration).
