using MarketApp.Domain.Entity.Finance;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Infrastructure.Persistence;
public partial class AppDbContext
{
    public DbSet<BranchFinanceAccount> BranchFinanceAccounts => Set<BranchFinanceAccount>();
    public DbSet<WithdrawalRequest> WithdrawalRequests => Set<WithdrawalRequest>();
    public DbSet<ManagerLedgerEntry> ManagerLedgerEntries => Set<ManagerLedgerEntry>();
}
