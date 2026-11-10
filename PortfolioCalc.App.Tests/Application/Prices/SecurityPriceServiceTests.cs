using Microsoft.EntityFrameworkCore;
using PortfolioCalc.App.Application.Prices;
using PortfolioCalc.Core.Data;
using PortfolioCalc.Core.Data.Repositories;
using PortfolioCalc.Core.Domain;
using PortfolioCalc.Core.Prices;
using PortfolioCalc.Core.Validation;

namespace PortfolioCalc.App.Tests.Application.Prices;

public class SecurityPriceServiceTests
{
    private static PortfolioDbContext CreateOpenInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<PortfolioDbContext>()
            .UseSqlite("Data Source=:memory:")
            .Options;
        var context = new PortfolioDbContext(options);
        context.Database.OpenConnection();
        context.Database.EnsureCreated();
        return context;
    }

    private sealed class FakeSecurityPriceProvider(PriceResult result) : ISecurityPriceProvider
    {
        public int CallCount { get; private set; }

        public Task<PriceResult> GetPriceAsync(
            string symbol, string currency, DateOnly date, string? exchange = null,
            CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.FromResult(result);
        }
    }

    [Fact]
    public async Task GetPriceAsync_fetches_once_then_reuses_the_stored_price()
    {
        using var context = CreateOpenInMemoryContext();
        var security = await new SecurityRepository(context).AddAsync(
            new Security { Symbol = "AAPL", Name = "AAPL", Currency = "USD" });
        var provider = new FakeSecurityPriceProvider(PriceResult.Ok(190.25m));
        var service = new SecurityPriceService(new SecurityPriceRepository(context), provider);
        var date = new DateOnly(2026, 1, 15);

        var first = await service.GetPriceAsync(security, date);
        var second = await service.GetPriceAsync(security, date);

        Assert.Equal(PriceStatus.Success, first.Status);
        Assert.Equal(first.Price, second.Price);
        Assert.Equal(1, provider.CallCount);
        Assert.Single(context.SecurityPrices);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Urls.Add(request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.NotFound)
            {
                Content = new StringContent(
                    """{"chart":{"result":null,"error":{"code":"Not Found","description":"x"}}}"""),
            });
        }
    }

    [Fact]
    public async Task GetPriceAsync_uses_the_new_yahoo_suffix_after_the_exchange_is_changed()
    {
        using var context = CreateOpenInMemoryContext();
        var securities = new SecurityRepository(context);
        var security = await securities.AddAsync(
            new Security { Symbol = "TSTX", Name = "TSTX", Currency = "EUR", Exchange = "MY_T212.AS" });
        await new VocabularyRepository(context).AddAsync(new VocabularyEntry
        {
            VocabularyType = VocabularyTypes.ExchangeYahooSuffix, Key = "MY_T212.AS", Value = ".AS",
        });
        var handler = new RecordingHandler();
        var provider = new PortfolioCalc.Core.Data.Prices.YahooFinanceSecurityPriceProvider(
            new HttpClient(handler), new VocabularyRepository(context));
        var service = new SecurityPriceService(new SecurityPriceRepository(context), provider);

        await service.GetPriceAsync(security, new DateOnly(2026, 1, 15));
        await securities.UpdateExchangeAsync(security.Id, null);
        await service.GetPriceAsync(security, new DateOnly(2026, 1, 15));

        Assert.EndsWith("/TSTX.AS", handler.Urls[0]);
        Assert.EndsWith("/TSTX", handler.Urls[1]);
    }

    [Fact]
    public async Task GetPriceAsync_does_not_cache_an_unsupported_result()
    {
        using var context = CreateOpenInMemoryContext();
        var security = await new SecurityRepository(context).AddAsync(
            new Security { Symbol = "AAPL", Name = "AAPL", Currency = "USD" });
        var provider = new FakeSecurityPriceProvider(PriceResult.Unsupported("nope"));
        var service = new SecurityPriceService(new SecurityPriceRepository(context), provider);

        var result = await service.GetPriceAsync(security, new DateOnly(2026, 1, 15));

        Assert.Equal(PriceStatus.UnsupportedSecurity, result.Status);
        Assert.Empty(context.SecurityPrices);
    }

    [Fact]
    public async Task GetHistoryAsync_delegates_to_the_repository_range_query()
    {
        using var context = CreateOpenInMemoryContext();
        var security = await new SecurityRepository(context).AddAsync(
            new Security { Symbol = "AAPL", Name = "AAPL", Currency = "USD" });
        var repository = new SecurityPriceRepository(context);
        var date = new DateOnly(2026, 1, 15);
        await repository.AddAsync(new SecurityPrice { SecurityId = security.Id, Date = date, Price = 190m });
        var service = new SecurityPriceService(repository, new FakeSecurityPriceProvider(PriceResult.Ok(1m)));

        var history = await service.GetHistoryAsync(security.Id, date, date);

        Assert.Single(history);
    }

    [Fact]
    public async Task GetPriceAsync_flags_a_new_price_far_outside_recent_history_as_PendingValidation()
    {
        using var context = CreateOpenInMemoryContext();
        var security = await new SecurityRepository(context).AddAsync(
            new Security { Symbol = "AAPL", Name = "AAPL", Currency = "USD" });
        var repository = new SecurityPriceRepository(context);
        for (var day = 1; day <= 6; day++)
        {
            await repository.AddAsync(new SecurityPrice
            {
                SecurityId = security.Id, Date = new DateOnly(2026, 1, day), Price = 190m + day,
            });
        }
        var provider = new FakeSecurityPriceProvider(PriceResult.Ok(9000m));
        var service = new SecurityPriceService(repository, provider);

        var result = await service.GetPriceAsync(security, new DateOnly(2026, 1, 20));

        Assert.Equal(PriceStatus.Success, result.Status);
        Assert.Equal(9000m, result.Price);
        var stored = await context.SecurityPrices.SingleAsync(p => p.Date == new DateOnly(2026, 1, 20));
        Assert.Equal(ValidationStatus.PendingValidation, stored.Status);
    }

    [Fact]
    public async Task GetPriceAsync_does_not_flag_a_new_price_when_history_is_insufficient()
    {
        using var context = CreateOpenInMemoryContext();
        var security = await new SecurityRepository(context).AddAsync(
            new Security { Symbol = "AAPL", Name = "AAPL", Currency = "USD" });
        var repository = new SecurityPriceRepository(context);
        var provider = new FakeSecurityPriceProvider(PriceResult.Ok(9000m));
        var service = new SecurityPriceService(repository, provider);

        await service.GetPriceAsync(security, new DateOnly(2026, 1, 15));

        var stored = await context.SecurityPrices.SingleAsync();
        Assert.Equal(ValidationStatus.Valid, stored.Status);
    }

    [Fact]
    public async Task GetPriceAsync_uses_a_stored_pending_price_without_fetching()
    {
        using var context = CreateOpenInMemoryContext();
        var security = await new SecurityRepository(context).AddAsync(
            new Security { Symbol = "AAPL", Name = "AAPL", Currency = "USD" });
        var repository = new SecurityPriceRepository(context);
        var date = new DateOnly(2026, 1, 15);
        await repository.AddAsync(new SecurityPrice
        {
            SecurityId = security.Id, Date = date, Price = 9000m, Status = ValidationStatus.PendingValidation,
        });
        var provider = new FakeSecurityPriceProvider(PriceResult.Ok(190.25m));
        var service = new SecurityPriceService(repository, provider);

        var result = await service.GetPriceAsync(security, date);

        Assert.Equal(PriceStatus.Success, result.Status);
        Assert.Equal(9000m, result.Price);
        Assert.Equal(0, provider.CallCount);
        Assert.Single(context.SecurityPrices);
    }

    [Fact]
    public async Task GetHistoryAsync_excludes_prices_pending_validation()
    {
        using var context = CreateOpenInMemoryContext();
        var security = await new SecurityRepository(context).AddAsync(
            new Security { Symbol = "AAPL", Name = "AAPL", Currency = "USD" });
        var repository = new SecurityPriceRepository(context);
        await repository.AddAsync(new SecurityPrice
        {
            SecurityId = security.Id, Date = new DateOnly(2026, 1, 1), Price = 190m, Status = ValidationStatus.Valid,
        });
        await repository.AddAsync(new SecurityPrice
        {
            SecurityId = security.Id, Date = new DateOnly(2026, 1, 2), Price = 9000m,
            Status = ValidationStatus.PendingValidation,
        });
        var service = new SecurityPriceService(repository, new FakeSecurityPriceProvider(PriceResult.Ok(1m)));

        var history = await service.GetHistoryAsync(security.Id, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 2));

        Assert.Single(history);
        Assert.Equal(190m, history[0].Price);
    }
}
