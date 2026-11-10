namespace PortfolioCalc.App.Application.Cash;

public enum CashColumn { Deposits, Withdrawals, Buys, Sells, Dividends, Interest, Fees, Taxes }

/// <summary>One transaction's contribution to one column, already in base currency using the
/// domain sign convention. A null amount means its FX could not be resolved.</summary>
public sealed record CashContribution(string AccountName, CashColumn Column, decimal? AmountInBaseCurrency);

/// <summary>One account's (or the all-accounts total) cash statistics, all in base currency.
/// <see cref="Balance"/> is by construction the sum of every column. <see cref="IsFullyResolved"/>
/// is false when a transaction was left out for lack of an FX rate.</summary>
public sealed record AccountCashRow(
    string AccountName, decimal Deposits, decimal Withdrawals, decimal Buys, decimal Sells,
    decimal Dividends, decimal Interest, decimal Fees, decimal Taxes, bool IsFullyResolved)
{
    public decimal Balance => Deposits + Withdrawals + Buys + Sells + Dividends + Interest + Fees + Taxes;
}

/// <summary>Pure grouping/summing of already-converted amounts (no FX, no I/O), kept apart from
/// <see cref="AccountCashStatisticsService"/>'s FX-resolving loop for direct unit testing.</summary>
public static class AccountCashStatisticsAggregator
{
    public const string AllAccountsLabel = "All accounts";

    public static IReadOnlyList<AccountCashRow> Aggregate(IEnumerable<CashContribution> contributions) =>
        contributions
            .GroupBy(c => c.AccountName)
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                decimal Sum(CashColumn column) =>
                    g.Where(c => c.Column == column).Sum(c => c.AmountInBaseCurrency ?? 0m);

                return new AccountCashRow(
                    g.Key, Sum(CashColumn.Deposits), Sum(CashColumn.Withdrawals), Sum(CashColumn.Buys),
                    Sum(CashColumn.Sells), Sum(CashColumn.Dividends), Sum(CashColumn.Interest),
                    Sum(CashColumn.Fees), Sum(CashColumn.Taxes), g.All(c => c.AmountInBaseCurrency is not null));
            })
            .ToList();

    public static AccountCashRow Total(IReadOnlyCollection<AccountCashRow> rows) =>
        new(AllAccountsLabel, rows.Sum(r => r.Deposits), rows.Sum(r => r.Withdrawals), rows.Sum(r => r.Buys),
            rows.Sum(r => r.Sells), rows.Sum(r => r.Dividends), rows.Sum(r => r.Interest),
            rows.Sum(r => r.Fees), rows.Sum(r => r.Taxes), rows.All(r => r.IsFullyResolved));
}
