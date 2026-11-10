using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using PortfolioCalc.App.Application.Cash;
using PortfolioCalc.App.Application.Fx;
using PortfolioCalc.Core.Data;
using PortfolioCalc.Core.Data.Repositories;
using PortfolioCalc.Core.Domain;
using PortfolioCalc.Core.Fx;

namespace PortfolioCalc.App.Tests.Application.Cash;

public class AccountCashStatisticsServiceTests
{
    private static readonly DateOnly Date = new(2026, 1, 15);

    private static PortfolioDbContext CreateOpenInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<PortfolioDbContext>().UseSqlite("Data Source=:memory:").Options;
        var context = new PortfolioDbContext(options);
        context.Database.OpenConnection();
        context.Database.EnsureCreated();
        return context;
    }

    /// <summary>EUR converts at 2.0 into the USD base; any other currency has no rate.</summary>
    private sealed class FakeFxRateProvider : IFxRateProvider
    {
        public Task<FxRateResult> GetRateAsync(
            string fromCurrency, string toCurrency, DateOnly date, CancellationToken cancellationToken = default) =>
            Task.FromResult(fromCurrency == "EUR" ? FxRateResult.Ok(2m) : FxRateResult.Unsupported("no rate"));
    }

    private static async Task<AccountCashStatisticsService> CreateServiceAsync(PortfolioDbContext context)
    {
        var settings = new AppSettingsRepository(context);
        await settings.SaveAsync(new AppSettings { BaseCurrency = "USD" });
        var conversion = new BaseCurrencyConversionService(
            settings, new FxRateService(new FxRateRepository(context), new FakeFxRateProvider()));
        return new AccountCashStatisticsService(
            new CashTransactionRepository(context), new SecurityTransactionRepository(context), conversion,
            NullLogger<AccountCashStatisticsService>.Instance);
    }

    private static async Task<Position> AddPositionAsync(PortfolioDbContext context, Account account)
    {
        var security = await new SecurityRepository(context).AddAsync(
            new Security { Symbol = "AAA", Name = "AAA", Currency = "USD" });
        return await new PositionRepository(context).AddAsync(
            new Position { AccountId = account.Id, SecurityId = security.Id });
    }

    [Fact]
    public async Task GetAsync_fills_every_column_converts_fees_and_taxes_and_ignores_transfer_in()
    {
        using var context = CreateOpenInMemoryContext();
        var service = await CreateServiceAsync(context);
        var account = await new AccountRepository(context).AddAsync(new Account { Name = "Broker A" });
        var position = await AddPositionAsync(context, account);
        var cash = new CashTransactionRepository(context);
        var securities = new SecurityTransactionRepository(context);

        await cash.AddAsync(new CashTransaction { AccountId = account.Id, Type = CashTransactionType.Deposit, Date = Date, Amount = 1000m, Currency = "USD" });
        await cash.AddAsync(new CashTransaction { AccountId = account.Id, Type = CashTransactionType.Withdrawal, Date = Date, Amount = -100m, Currency = "EUR" });
        await cash.AddAsync(new CashTransaction { AccountId = account.Id, Type = CashTransactionType.Interest, Date = Date, Amount = 4m, Currency = "USD", FeeAmount = -1m, FeeCurrency = "EUR" });
        await securities.AddAsync(new SecurityTransaction { PositionId = position.Id, Type = SecurityTransactionType.Buy, Date = Date, Quantity = 10m, Amount = -600m, Currency = "USD", FeeAmount = -5m, FeeCurrency = "USD" });
        await securities.AddAsync(new SecurityTransaction { PositionId = position.Id, Type = SecurityTransactionType.Sell, Date = Date, Quantity = 2m, Amount = 150m, Currency = "USD" });
        await securities.AddAsync(new SecurityTransaction { PositionId = position.Id, Type = SecurityTransactionType.Dividend, Date = Date, Amount = 30m, Currency = "USD", TaxAmount = -4m });
        await securities.AddAsync(new SecurityTransaction { PositionId = position.Id, Type = SecurityTransactionType.Tax, Date = Date, Amount = -1m, Currency = "USD" });
        await securities.AddAsync(new SecurityTransaction { PositionId = position.Id, Type = SecurityTransactionType.TransferIn, Date = Date, Quantity = 50m, Amount = 0m, Currency = "USD" });

        var report = await service.GetAsync();

        Assert.Equal("USD", report.BaseCurrency);
        var row = Assert.Single(report.Rows);
        Assert.Equal("Broker A", row.AccountName);
        Assert.Equal(1000m, row.Deposits);
        Assert.Equal(-200m, row.Withdrawals); // EUR at 2.0
        Assert.Equal(-600m, row.Buys);
        Assert.Equal(150m, row.Sells);
        Assert.Equal(30m, row.Dividends);
        Assert.Equal(4m, row.Interest);
        Assert.Equal(-5m + -2m, row.Fees); // security fee + cash fee (EUR at 2.0)
        Assert.Equal(-4m + -1m, row.Taxes); // dividend tax + standalone Tax
        Assert.Equal(1000m - 200m - 600m + 150m + 30m + 4m - 7m - 5m, row.Balance);
        Assert.True(row.IsFullyResolved);
    }

    [Fact]
    public async Task GetAsync_separates_accounts()
    {
        using var context = CreateOpenInMemoryContext();
        var service = await CreateServiceAsync(context);
        var accounts = new AccountRepository(context);
        var a = await accounts.AddAsync(new Account { Name = "Broker A" });
        var b = await accounts.AddAsync(new Account { Name = "Broker B" });
        var positionB = await AddPositionAsync(context, b);
        await new CashTransactionRepository(context).AddAsync(
            new CashTransaction { AccountId = a.Id, Type = CashTransactionType.Deposit, Date = Date, Amount = 100m, Currency = "USD" });
        await new SecurityTransactionRepository(context).AddAsync(
            new SecurityTransaction { PositionId = positionB.Id, Type = SecurityTransactionType.Buy, Date = Date, Quantity = 1m, Amount = -30m, Currency = "USD" });

        var report = await service.GetAsync();

        Assert.Equal(["Broker A", "Broker B"], report.Rows.Select(r => r.AccountName));
        Assert.Equal(100m, report.Rows[0].Balance);
        Assert.Equal(0m, report.Rows[0].Buys);
        Assert.Equal(-30m, report.Rows[1].Balance);
        Assert.Equal(0m, report.Rows[1].Deposits);
    }

    [Fact]
    public async Task GetAsync_leaves_out_an_unresolvable_amount_and_flags_the_row()
    {
        using var context = CreateOpenInMemoryContext();
        var service = await CreateServiceAsync(context);
        var account = await new AccountRepository(context).AddAsync(new Account { Name = "Broker A" });
        var cash = new CashTransactionRepository(context);
        await cash.AddAsync(new CashTransaction { AccountId = account.Id, Type = CashTransactionType.Deposit, Date = Date, Amount = 100m, Currency = "USD" });
        await cash.AddAsync(new CashTransaction { AccountId = account.Id, Type = CashTransactionType.Deposit, Date = Date, Amount = 999m, Currency = "XXX" });

        var report = await service.GetAsync();

        var row = Assert.Single(report.Rows);
        Assert.Equal(100m, row.Deposits);
        Assert.False(row.IsFullyResolved);
    }
}
