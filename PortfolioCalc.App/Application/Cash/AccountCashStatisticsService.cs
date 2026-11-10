using Microsoft.Extensions.Logging;
using PortfolioCalc.App.Application.Fx;
using PortfolioCalc.Core.Domain;
using PortfolioCalc.Core.Fx;
using PortfolioCalc.Core.Repositories;

namespace PortfolioCalc.App.Application.Cash;

/// <summary>Per-account cash statistics (deposits, buys, fees, balance, ...) over all history, in
/// base currency at each transaction's own date — see doc/stories/16-account-cash-statistics.md.
/// This is the FX-resolving loop; grouping/summing is <see cref="AccountCashStatisticsAggregator"/>.</summary>
public class AccountCashStatisticsService(
    ICashTransactionRepository cashTransactionRepository,
    ISecurityTransactionRepository securityTransactionRepository,
    BaseCurrencyConversionService baseCurrencyConversionService,
    ILogger<AccountCashStatisticsService> logger)
{
    public async Task<AccountCashStatisticsReport> GetAsync(CancellationToken cancellationToken = default)
    {
        var baseCurrency = await baseCurrencyConversionService.GetBaseCurrencyAsync();
        var contributions = new List<CashContribution>();

        foreach (var t in await cashTransactionRepository.GetAllAsync())
        {
            var account = t.Account!.Name;
            var column = t.Type switch
            {
                CashTransactionType.Deposit => CashColumn.Deposits,
                CashTransactionType.Withdrawal => CashColumn.Withdrawals,
                CashTransactionType.Interest => CashColumn.Interest,
                _ => throw new InvalidOperationException($"Unhandled cash transaction type {t.Type}."),
            };
            contributions.Add(await ConvertAsync(
                account, column, t.Amount, t.Currency, t.Date, $"cash {t.Type}", t.Id, baseCurrency, cancellationToken));
            contributions.Add(await ConvertAsync(
                account, CashColumn.Fees, t.FeeAmount, t.FeeCurrency, t.Date, $"cash {t.Type} fee", t.Id, baseCurrency, cancellationToken));
        }

        foreach (var t in await securityTransactionRepository.GetAllAsync())
        {
            // An in-kind transfer moves no cash.
            if (t.Type == SecurityTransactionType.TransferIn)
                continue;

            var account = t.Position!.Account!.Name;
            var column = t.Type switch
            {
                SecurityTransactionType.Buy => CashColumn.Buys,
                SecurityTransactionType.Sell => CashColumn.Sells,
                SecurityTransactionType.Dividend => CashColumn.Dividends,
                SecurityTransactionType.Tax => CashColumn.Taxes,
                _ => throw new InvalidOperationException($"Unhandled security transaction type {t.Type}."),
            };
            contributions.Add(await ConvertAsync(
                account, column, t.Amount, t.Currency, t.Date, $"security {t.Type}", t.Id, baseCurrency, cancellationToken));
            // Fee converts via its own currency, dividend tax via the transaction's (as in PositionPerformanceService).
            contributions.Add(await ConvertAsync(
                account, CashColumn.Fees, t.FeeAmount, t.FeeCurrency, t.Date, $"security {t.Type} fee", t.Id, baseCurrency, cancellationToken));
            contributions.Add(await ConvertAsync(
                account, CashColumn.Taxes, t.TaxAmount, t.Currency, t.Date, $"security {t.Type} tax", t.Id, baseCurrency, cancellationToken));
        }

        return new AccountCashStatisticsReport(baseCurrency, AccountCashStatisticsAggregator.Aggregate(contributions));
    }

    private async Task<CashContribution> ConvertAsync(
        string account, CashColumn column, decimal? amount, string? currency, DateOnly date, string what, int id,
        string baseCurrency, CancellationToken cancellationToken)
    {
        var result = await baseCurrencyConversionService.ConvertOptionalToBaseCurrencyAsync(
            amount, currency, date, cancellationToken);
        if (result.Status == FxRateStatus.Success)
            return new CashContribution(account, column, result.Rate);

        logger.LogWarning(
            "Could not convert {What} transaction {Id}'s amount to {BaseCurrency} on {Date} — leaving it out of " +
            "the account's cash statistics. Reason: {Reason}",
            what, id, baseCurrency, date, result.ErrorMessage);
        return new CashContribution(account, column, null);
    }
}
