using PortfolioCalc.App.Application.Cash;

namespace PortfolioCalc.App.Tests.Application.Cash;

public class AccountCashStatisticsAggregatorTests
{
    private static CashContribution C(string account, CashColumn column, decimal? amount) => new(account, column, amount);

    [Fact]
    public void Aggregate_sums_each_column_and_balance_is_the_sum_of_columns()
    {
        var rows = AccountCashStatisticsAggregator.Aggregate(
        [
            C("A", CashColumn.Deposits, 1000m), C("A", CashColumn.Deposits, 500m),
            C("A", CashColumn.Withdrawals, -200m), C("A", CashColumn.Buys, -700m),
            C("A", CashColumn.Sells, 300m), C("A", CashColumn.Dividends, 20m),
            C("A", CashColumn.Interest, 5m), C("A", CashColumn.Fees, -3m), C("A", CashColumn.Taxes, -2m),
        ]);

        var row = Assert.Single(rows);
        Assert.Equal(1500m, row.Deposits);
        Assert.Equal(-200m, row.Withdrawals);
        Assert.Equal(-700m, row.Buys);
        Assert.Equal(300m, row.Sells);
        Assert.Equal(20m, row.Dividends);
        Assert.Equal(5m, row.Interest);
        Assert.Equal(-3m, row.Fees);
        Assert.Equal(-2m, row.Taxes);
        Assert.Equal(1500m - 200m - 700m + 300m + 20m + 5m - 3m - 2m, row.Balance);
        Assert.True(row.IsFullyResolved);
    }

    [Fact]
    public void Aggregate_keeps_accounts_separate_and_sorted_by_name()
    {
        var rows = AccountCashStatisticsAggregator.Aggregate(
            [C("B", CashColumn.Deposits, 10m), C("A", CashColumn.Deposits, 20m), C("B", CashColumn.Buys, -4m)]);

        Assert.Equal(["A", "B"], rows.Select(r => r.AccountName));
        Assert.Equal(20m, rows[0].Balance);
        Assert.Equal(6m, rows[1].Balance);
    }

    [Fact]
    public void Aggregate_leaves_an_unresolved_amount_out_and_flags_only_that_row()
    {
        var rows = AccountCashStatisticsAggregator.Aggregate(
            [C("A", CashColumn.Deposits, 100m), C("A", CashColumn.Fees, null), C("B", CashColumn.Deposits, 50m)]);

        Assert.False(rows[0].IsFullyResolved);
        Assert.Equal(100m, rows[0].Balance);
        Assert.True(rows[1].IsFullyResolved);
    }

    [Fact]
    public void Total_sums_rows_and_is_incomplete_when_any_row_is()
    {
        var rows = AccountCashStatisticsAggregator.Aggregate(
            [C("A", CashColumn.Deposits, 100m), C("A", CashColumn.Fees, -1m), C("B", CashColumn.Deposits, 50m), C("B", CashColumn.Buys, null)]);

        var total = AccountCashStatisticsAggregator.Total(rows);

        Assert.Equal(AccountCashStatisticsAggregator.AllAccountsLabel, total.AccountName);
        Assert.Equal(150m, total.Deposits);
        Assert.Equal(-1m, total.Fees);
        Assert.Equal(149m, total.Balance);
        Assert.False(total.IsFullyResolved);
    }
}
