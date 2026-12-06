using MarketApp.Domain.Entity.Pricing;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Infrastructure.Persistence;
public partial class AppDbContext
{
    public DbSet<BulkPriceChange> BulkPriceChanges => Set<BulkPriceChange>();
}
