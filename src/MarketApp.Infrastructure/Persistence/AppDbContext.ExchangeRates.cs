using MarketApp.Domain.Entity.Pricing;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Infrastructure.Persistence;
public partial class AppDbContext
{
    public DbSet<ExchangeRate> ExchangeRates => Set<ExchangeRate>();
    public DbSet<ExchangeRateState> ExchangeRateStates => Set<ExchangeRateState>();
}
