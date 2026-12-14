using System.Security.Claims;
using MarketApp.Application.Common;
using MarketApp.Application.Common.Exceptions;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Branches;
using MarketApp.Application.DTOs.InventoryLocations;
using MarketApp.Application.DTOs.Stock;
using MarketApp.Application.DTOs.Users;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Application.Interfaces.Services;
using MarketApp.Domain.Entity.Main;
using MarketApp.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Infrastructure.Services;
public sealed class PortalQueries(AppDbContext db):IPortalQueries
{
    private static bool Global(ClaimsPrincipal u)=>u.Identity?.IsAuthenticated==true && u.IsInRole(AppRoles.Stakeholder);
    private IQueryable<Guid> Assigned(ClaimsPrincipal u)
    {
        Guid.TryParse(u.FindFirstValue(ClaimTypes.NameIdentifier),out var id);
        var valid=u.Identity?.IsAuthenticated==true && (u.IsInRole(AppRoles.BranchManager)||u.IsInRole(AppRoles.Seller));
        return db.UserBranchAssignments.Where(a=>valid && id!=Guid.Empty && a.UserId==id && a.User.IsActive && a.Branch.IsActive).Select(a=>a.BranchId);
    }
    private IQueryable<Branch> Branches(ClaimsPrincipal u){var q=db.Branches.AsNoTracking();var ids=Assigned(u);return Global(u)||u.IsInRole(AppRoles.SystemAdmin)||u.IsInRole(AppRoles.FinanceManager)?q:q.Where(b=>ids.Contains(b.Id));}
    private IQueryable<InventoryLocation> Locations(ClaimsPrincipal u, bool stockOnly = false){var q=db.InventoryLocations.AsNoTracking();var ids=Assigned(u);return Global(u)?q:q.Where(l=>(l.BranchId.HasValue&&ids.Contains(l.BranchId.Value)) || (l.BranchId==null && ((!stockOnly && u.IsInRole(AppRoles.PurchasingManager))||u.IsInRole(AppRoles.WarehouseOperator))));}
    private static async Task<PagedResult<T>> Page<T>(IQueryable<T> q,int number,int size,CancellationToken ct)
    {
        var skip=((long)number-1)*size;
        if(number<1||size<1||size>200||skip>int.MaxValue)throw new RequestException(400,"Invalid page.");
        return new(await q.Skip((int)skip).Take(size).ToListAsync(ct),await q.CountAsync(ct),number,size);
    }
    public Task<PagedResult<BranchDto>> BranchesAsync(ClaimsPrincipal u,BranchQueryDto p,CancellationToken ct)
    {
        var q=Branches(u);var term=p.Search?.Trim();
        if(p.IsActive.HasValue)q=q.Where(b=>b.IsActive==p.IsActive);
        if(!string.IsNullOrEmpty(term))q=q.Where(b=>b.Name.Contains(term)||b.Code.Contains(term));
        return Page(q.OrderBy(b=>b.Name).ThenBy(b=>b.Id).Select(b=>new BranchDto(b.Id,b.Name,b.Code,b.Address,b.Phone,b.IsActive){CashFloatSdg=b.CashFloatSdg,HeldCashSdg=b.HeldCashSdg}),p.PageNumber,p.PageSize,ct);
    }
    public Task<BranchDto?> BranchAsync(ClaimsPrincipal u,Guid id,CancellationToken ct)=>Branches(u).Where(b=>b.Id==id).Select(b=>new BranchDto(b.Id,b.Name,b.Code,b.Address,b.Phone,b.IsActive){CashFloatSdg=b.CashFloatSdg,HeldCashSdg=b.HeldCashSdg}).SingleOrDefaultAsync(ct);
    public Task<PagedResult<InventoryLocationDto>> LocationsAsync(ClaimsPrincipal u,InventoryLocationQueryDto p,CancellationToken ct)
    {
        var q=Locations(u);var term=p.Search?.Trim();
        if(p.IsActive.HasValue)q=q.Where(l=>l.IsActive==p.IsActive);
        if(p.BranchId.HasValue)q=q.Where(l=>l.BranchId==p.BranchId);
        if(p.CentralOnly)q=q.Where(l=>l.BranchId==null);
        if(!string.IsNullOrEmpty(term))q=q.Where(l=>l.Name.Contains(term)||l.Code.Contains(term));
        return Page(q.OrderBy(l=>l.Name).ThenBy(l=>l.Id).Select(l=>new InventoryLocationDto(l.Id,l.Name,l.Code,l.BranchId,l.Branch==null?null:l.Branch.Name,l.IsActive)),p.PageNumber,p.PageSize,ct);
    }
    public Task<InventoryLocationDto?> LocationAsync(ClaimsPrincipal u,Guid id,CancellationToken ct)=>Locations(u).Where(l=>l.Id==id).Select(l=>new InventoryLocationDto(l.Id,l.Name,l.Code,l.BranchId,l.Branch==null?null:l.Branch.Name,l.IsActive)).SingleOrDefaultAsync(ct);
    public async Task<IReadOnlyList<PurchaseStockRow>?> PurchaseStockAsync(ClaimsPrincipal user, Guid invoiceId, CancellationToken ct)
    {
        var invoice = await db.PurchaseInvoices.AsNoTracking()
            .Where(i => i.Id == invoiceId && (Global(user) || i.InventoryLocation.BranchId == null))
            .Select(i => new { i.InventoryLocationId }).SingleOrDefaultAsync(ct);
        if (invoice is null) return null;
        var products = db.PurchaseInvoiceLines.Where(l => l.PurchaseInvoiceId == invoiceId)
            .Select(l => l.ProductId).Distinct();
        return await db.Products.AsNoTracking().Where(p => products.Contains(p.Id))
            .OrderBy(p => p.Name).ThenBy(p => p.Id)
            .Select(p => new PurchaseStockRow(p.Id, p.Name,
                db.StockBalances.Where(b => b.InventoryLocationId == invoice.InventoryLocationId && b.ProductId == p.Id)
                    .Select(b => (decimal?)b.Quantity).FirstOrDefault() ?? 0m))
            .ToListAsync(ct);
    }
    public Task<PagedResult<StockBalanceDto>> StockAsync(ClaimsPrincipal u,StockQueryDto p,CancellationToken ct)
    {
        var ids=Locations(u, stockOnly: true).Select(l=>l.Id);var q=db.StockBalances.AsNoTracking().Where(b=>ids.Contains(b.InventoryLocationId));
        if(p.ProductId.HasValue)q=q.Where(b=>b.ProductId==p.ProductId);
        if(p.InventoryLocationId.HasValue)q=q.Where(b=>b.InventoryLocationId==p.InventoryLocationId);
        return Page(q.OrderBy(b=>b.Product.Name).ThenBy(b=>b.Id).Select(b=>new StockBalanceDto(b.Id,b.ProductId,b.Product.Name,b.Product.Sku,b.InventoryLocationId,b.InventoryLocation.Name,b.InventoryLocation.Code,b.Quantity)),p.PageNumber,p.PageSize,ct);
    }
    public async Task<StockMatrixDto> StockMatrixAsync(ClaimsPrincipal u,StockMatrixQuery p,CancellationToken ct)
    {
        var locations=await Locations(u, stockOnly: true).Where(l=>l.IsActive && (l.Branch==null || l.Branch.IsActive))
            .OrderBy(l=>l.BranchId!=null).ThenBy(l=>l.Branch!.Name).ThenBy(l=>l.Name)
            .Select(l=>new StockMatrixLocation(l.Id,l.Name,l.BranchId,l.Branch==null?null:l.Branch.Name)).ToListAsync(ct);
        var ids=locations.Select(l=>l.Id).ToArray();
        var products=db.Products.AsNoTracking().Where(x=>x.IsActive);
        var term=p.Search?.Trim();
        if(!string.IsNullOrEmpty(term))products=products.Where(x=>x.Name.Contains(term)||x.Sku.Contains(term));
        var list=await products.OrderBy(x=>x.Name).ThenBy(x=>x.Id).Select(x=>new{x.Id,x.Name,x.Sku}).ToListAsync(ct);
        var productIds=list.Select(x=>x.Id).ToArray();
        var balances=(await db.StockBalances.AsNoTracking().Where(b=>ids.Contains(b.InventoryLocationId)&&productIds.Contains(b.ProductId))
            .Select(b=>new{b.ProductId,b.InventoryLocationId,b.Quantity}).ToListAsync(ct))
            .GroupBy(b=>b.ProductId).ToDictionary(g=>g.Key,g=>g.ToDictionary(b=>b.InventoryLocationId,b=>b.Quantity));
        var branchLocations=locations.Where(l=>l.BranchId!=null).Select(l=>l.Id).ToArray();
        var rows=list.Select(x=>{var q=balances.GetValueOrDefault(x.Id)??[];return new StockMatrixRow(x.Id,x.Name,x.Sku,q,q.Values.Sum());}).ToList();
        bool Out(StockMatrixRow r)=>branchLocations.Any(id=>r.Quantities.GetValueOrDefault(id)<=0);
        bool Low(StockMatrixRow r)=>branchLocations.Any(id=>r.Quantities.GetValueOrDefault(id) is > 0 and <= StockMatrixDto.LowStock);
        var low=rows.Count(Low);var none=rows.Count(Out);
        IEnumerable<StockMatrixRow> chosen=p.Filter switch{"low"=>rows.Where(Low),"out"=>rows.Where(Out),_=>rows};var filtered=chosen.ToList();
        var page=filtered.Skip((p.PageNumber-1)*p.PageSize).Take(p.PageSize).ToList();
        return new(locations,new PagedResult<StockMatrixRow>(page,filtered.Count,p.PageNumber,p.PageSize),low,none);
    }
    public Task<PagedResult<StockMovementDto>> MovementsAsync(ClaimsPrincipal u,StockQueryDto p,CancellationToken ct)
    {
        var ids=Locations(u, stockOnly: true).Select(l=>l.Id);var q=db.StockMovements.AsNoTracking().Where(b=>ids.Contains(b.InventoryLocationId));
        if(p.ProductId.HasValue)q=q.Where(b=>b.ProductId==p.ProductId);
        if(p.InventoryLocationId.HasValue)q=q.Where(b=>b.InventoryLocationId==p.InventoryLocationId);
        return Page(q.OrderByDescending(b=>b.OccurredAtUtc).ThenBy(b=>b.Id).Select(b=>new StockMovementDto(b.Id,b.ProductId,b.Product.Name,b.Product.Sku,b.InventoryLocationId,b.InventoryLocation.Name,b.MovementType.ToString(),b.QuantityChange,b.OccurredAtUtc,b.PurchaseInvoiceLine==null?null:(Guid?)b.PurchaseInvoiceLine.PurchaseInvoiceId,b.PurchaseInvoiceLineId,b.StockTransferLine==null?null:(Guid?)b.StockTransferLine.StockTransferId,b.StockTransferLineId){SalesInvoiceLineId=b.SalesInvoiceLineId,SalesReturnLineId=b.SalesReturnLineId,StockAdjustmentId=b.StockAdjustmentId,QuantityBefore=b.QuantityBefore,QuantityAfter=b.QuantityAfter}),p.PageNumber,p.PageSize,ct);
    }
    public async Task<IReadOnlyList<StaffLookupDto>> StaffAsync(Guid branchId,CancellationToken ct)=>await db.UserBranchAssignments.AsNoTracking().Where(a=>a.BranchId==branchId&&a.User.IsActive&&a.Branch.IsActive && !db.UserRoles.Any(m=>m.UserId==a.UserId && db.Roles.Any(role=>role.Id==m.RoleId && role.Name==AppRoles.BranchManager)) && db.UserRoles.Any(m=>m.UserId==a.UserId && db.Roles.Any(role=>role.Id==m.RoleId && role.Name==AppRoles.Seller))).OrderBy(a=>a.User.FullName).Select(a=>new StaffLookupDto(a.UserId,a.User.FullName,a.User.UserName!)).ToListAsync(ct);
    public async Task<IReadOnlyList<BranchManagerDto>> BranchManagersAsync(CancellationToken ct)=>await db.UserBranchAssignments.AsNoTracking().Where(a=>a.User.IsActive&&a.Branch.IsActive && db.UserRoles.Any(m=>m.UserId==a.UserId && db.Roles.Any(role=>role.Id==m.RoleId && role.Name==AppRoles.BranchManager))).OrderBy(a=>a.User.FullName).Select(a=>new BranchManagerDto(a.BranchId,a.UserId,a.User.FullName)).ToListAsync(ct);
    public async Task<PagedResult<UserDetailsDto>> UsersAsync(PageQuery page,bool stakeholdersOnly,CancellationToken ct)
    {
        if(page.PageNumber<1||page.PageNumber>1000000||page.PageSize<1||page.PageSize>100)throw new RequestException(400,"Invalid page.");
        var q=db.Users.AsNoTracking();
        if(stakeholdersOnly){var ids=from membership in db.UserRoles join role in db.Roles on membership.RoleId equals role.Id where role.Name==AppRoles.Stakeholder select membership.UserId;q=q.Where(u=>ids.Contains(u.Id));}
        var term=page.Search?.Trim();if(!string.IsNullOrEmpty(term))q=q.Where(u=>u.FullName.Contains(term)||u.UserName!.Contains(term));
        var count=await q.CountAsync(ct);var users=await q.OrderBy(u=>u.UserName).ThenBy(u=>u.Id).Skip((page.PageNumber-1)*page.PageSize).Take(page.PageSize).ToListAsync(ct);
        var userIds=users.Select(u=>u.Id).ToArray();var roles=await(from m in db.UserRoles join role in db.Roles on m.RoleId equals role.Id where userIds.Contains(m.UserId) select new{m.UserId,role.Name}).ToListAsync(ct);
        var branches=await db.UserBranchAssignments.Where(a=>userIds.Contains(a.UserId)).Select(a=>new{a.UserId,a.BranchId}).ToListAsync(ct);
        // Served by IX_AuditEvents_ActorId_OccurredAtUtc; one page of users at a time.
        var logins=await db.AuditEvents.AsNoTracking().Where(a=>a.ActorId!=null&&userIds.Contains(a.ActorId.Value)&&a.EntityType=="Access"&&a.Action=="LoginSucceeded")
            .GroupBy(a=>a.ActorId!.Value).Select(g=>new{UserId=g.Key,At=g.Max(a=>a.OccurredAtUtc)}).ToDictionaryAsync(x=>x.UserId,x=>x.At,ct);
        return new(users.Select(u=>new UserDetailsDto(u.Id,u.UserName!,u.FullName,u.Email ?? string.Empty,u.IsActive,u.EmailConfirmed,u.CreatedAtUtc,roles.Where(x=>x.UserId==u.Id).Select(x=>x.Name!).Order().ToArray(),branches.Where(x=>x.UserId==u.Id).Select(x=>x.BranchId).ToArray()){LastLoginAtUtc=logins.TryGetValue(u.Id,out var at)?at:null}).ToList(),count,page.PageNumber,page.PageSize);
    }
}
