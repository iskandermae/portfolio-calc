using Microsoft.EntityFrameworkCore;
using PortfolioCalc.Core.Data;
using PortfolioCalc.Core.Data.Repositories;
using PortfolioCalc.Core.Domain;

namespace PortfolioCalc.Core.Tests.Data.Repositories;

public class SecurityRepositoryTests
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

    [Fact]
    public async Task AddAsync_persists_the_exchange_column()
    {
        using var context = CreateOpenInMemoryContext();
        var repository = new SecurityRepository(context);

        var added = await repository.AddAsync(new Security
        {
            Symbol = "AVSG", Name = "AVSG", Currency = "GBP", Exchange = "LSEETF",
        });

        var reloaded = await repository.GetByIdAsync(added.Id);
        Assert.NotNull(reloaded);
        Assert.Equal("LSEETF", reloaded!.Exchange);
    }

    [Fact]
    public async Task GetAllAsync_returns_every_security_ordered_by_symbol_then_currency()
    {
        using var context = CreateOpenInMemoryContext();
        var repository = new SecurityRepository(context);
        await repository.AddAsync(new Security { Symbol = "BBB", Name = "BBB", Currency = "USD" });
        await repository.AddAsync(new Security { Symbol = "AAA", Name = "AAA", Currency = "USD" });
        await repository.AddAsync(new Security { Symbol = "AAA", Name = "AAA", Currency = "EUR" });

        var all = await repository.GetAllAsync();

        Assert.Equal(["AAA EUR", "AAA USD", "BBB USD"], all.Select(s => $"{s.Symbol} {s.Currency}"));
    }

    [Fact]
    public async Task UpdateExchangeAsync_changes_only_the_given_security()
    {
        using var context = CreateOpenInMemoryContext();
        var repository = new SecurityRepository(context);
        var eur = await repository.AddAsync(new Security { Symbol = "AAA", Name = "AAA", Currency = "EUR" });
        var usd = await repository.AddAsync(new Security { Symbol = "AAA", Name = "AAA", Currency = "USD" });

        await repository.UpdateExchangeAsync(eur.Id, " MY_T212.AS ");

        Assert.Equal("MY_T212.AS", (await repository.GetByIdAsync(eur.Id))!.Exchange);
        Assert.Null((await repository.GetByIdAsync(usd.Id))!.Exchange);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task UpdateExchangeAsync_clears_the_exchange_for_null_or_blank(string? value)
    {
        using var context = CreateOpenInMemoryContext();
        var repository = new SecurityRepository(context);
        var added = await repository.AddAsync(
            new Security { Symbol = "AAA", Name = "AAA", Currency = "EUR", Exchange = "LSEETF" });

        await repository.UpdateExchangeAsync(added.Id, value);

        Assert.Null((await repository.GetByIdAsync(added.Id))!.Exchange);
    }

    [Fact]
    public async Task AddAsync_allows_a_null_exchange()
    {
        using var context = CreateOpenInMemoryContext();
        var repository = new SecurityRepository(context);

        var added = await repository.AddAsync(new Security { Symbol = "AAPL", Name = "AAPL", Currency = "USD" });

        var reloaded = await repository.GetByIdAsync(added.Id);
        Assert.NotNull(reloaded);
        Assert.Null(reloaded!.Exchange);
    }
}
