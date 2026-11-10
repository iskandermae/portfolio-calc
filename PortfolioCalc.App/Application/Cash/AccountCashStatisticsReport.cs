namespace PortfolioCalc.App.Application.Cash;

public sealed record AccountCashStatisticsReport(string BaseCurrency, IReadOnlyList<AccountCashRow> Rows);
