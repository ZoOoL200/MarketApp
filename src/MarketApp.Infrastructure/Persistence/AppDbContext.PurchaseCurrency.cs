using MarketApp.Domain.Entity.Purchasing;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Infrastructure.Persistence;
public partial class AppDbContext
{
    public DbSet<PurchaseCurrencySnapshot> PurchaseCurrencySnapshots => Set<PurchaseCurrencySnapshot>();
    public DbSet<PurchaseCurrencyLine> PurchaseCurrencyLines => Set<PurchaseCurrencyLine>();
}
