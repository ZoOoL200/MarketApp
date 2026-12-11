using System.Security.Claims;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Finance;
using MarketApp.Infrastructure.Persistence;
using MarketApp.Infrastructure.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
namespace MarketApp.Api.Controllers;

// Reports catalog (approved 2026-12-11). Finance sees every branch and the owner's figures; a branch manager
// sees only assigned branches, never cost, owner margin or rent lines. Sellers get only their own shift summary.
[ApiController, Route("api/reports")]
[Authorize(Policy = "AuthenticatedUser")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class BusinessReportsController(BusinessReportService reports, AppDbContext db) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private bool Financial => User.IsInRole(AppRoles.FinanceManager);
    private const string FinanceOrManager = AppRoles.FinanceManager + "," + AppRoles.BranchManager;

    [HttpGet("owner-net"), Authorize(Roles = AppRoles.FinanceManager)]
    public Task<OwnerNetDto> OwnerNet([FromQuery] DateTime fromUtc, [FromQuery] DateTime toUtc, CancellationToken ct) => reports.OwnerNetAsync(fromUtc, toUtc, ct);

    [HttpGet("branches"), Authorize(Roles = FinanceOrManager)]
    public Task<BranchPerformanceDto> Branches([FromQuery] DateTime fromUtc, [FromQuery] DateTime toUtc, [FromQuery] bool compare, CancellationToken ct) =>
        reports.BranchPerformanceAsync(Actor, Financial, fromUtc, toUtc, compare, ct);

    [HttpGet("stock-value"), Authorize(Roles = AppRoles.FinanceManager)]
    public Task<StockValueDto> StockValue(CancellationToken ct) => reports.StockValueAsync(ct);

    [HttpGet("stock-cover"), Authorize(Roles = FinanceOrManager)]
    public Task<StockCoverDto> StockCover([FromQuery] Guid? branchId, [FromQuery] int windowDays = 30, [FromQuery] int targetDays = 14, [FromQuery] bool all = false,
        [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 50, CancellationToken ct = default) =>
        reports.StockCoverAsync(Actor, Financial, branchId, windowDays, targetDays, all, pageNumber, pageSize, ct);

    [HttpGet("closings"), Authorize(Roles = FinanceOrManager)]
    public Task<ClosingReportDto> Closings([FromQuery] Guid? branchId, [FromQuery] DateTime fromUtc, [FromQuery] DateTime toUtc, CancellationToken ct) =>
        reports.ClosingsAsync(Actor, Financial, branchId, fromUtc, toUtc, ct);

    [HttpGet("today"), Authorize(Roles = FinanceOrManager)]
    public Task<TodayCompareDto> Today(CancellationToken ct) => reports.TodayAsync(Actor, Financial, ct);

    // Batch 2.
    private const string StockRoles = AppRoles.FinanceManager + "," + AppRoles.WarehouseOperator + "," + AppRoles.BranchManager;
    private bool AllLocations => User.IsInRole(AppRoles.FinanceManager) || User.IsInRole(AppRoles.WarehouseOperator);

    [HttpGet("product-profit"), Authorize(Roles = FinanceOrManager)]
    public Task<ProductProfitDto> ProductProfit([FromQuery] DateTime fromUtc, [FromQuery] DateTime toUtc, [FromQuery] Guid? branchId, [FromQuery] Guid? categoryId,
        [FromQuery] int top = 20, CancellationToken ct = default) => reports.ProductProfitAsync(Actor, Financial, branchId, categoryId, fromUtc, toUtc, top, ct);

    [HttpGet("dead-stock"), Authorize(Roles = FinanceOrManager)]
    public Task<DeadStockDto> DeadStock([FromQuery] Guid? branchId, [FromQuery] int days = 60, [FromQuery] int pageNumber = 1, [FromQuery] int pageSize = 50,
        CancellationToken ct = default) => reports.DeadStockAsync(Actor, Financial, branchId, days, pageNumber, pageSize, ct);

    [HttpGet("item-card/choices"), Authorize(Roles = StockRoles)]
    public Task<ItemCardChoicesDto> ItemCardChoices(CancellationToken ct) => reports.ItemCardChoicesAsync(Actor, AllLocations, ct);

    [HttpGet("item-card"), Authorize(Roles = StockRoles)]
    public Task<ItemCardDto> ItemCard([FromQuery] Guid productId, [FromQuery] Guid locationId, [FromQuery] DateTime fromUtc, [FromQuery] DateTime toUtc, CancellationToken ct) =>
        reports.ItemCardAsync(Actor, AllLocations, productId, locationId, fromUtc, toUtc, ct);

    [HttpGet("transfers"), Authorize(Roles = StockRoles)]
    public Task<TransferReportDto> Transfers([FromQuery] DateTime fromUtc, [FromQuery] DateTime toUtc, [FromQuery] Guid? branchId, [FromQuery] string? status, CancellationToken ct) =>
        reports.TransfersAsync(Actor, Financial, AllLocations, branchId, status, fromUtc, toUtc, ct);

    [HttpGet("purchases"), Authorize(Roles = AppRoles.FinanceManager)]
    public Task<PurchaseReportDto> Purchases([FromQuery] DateTime fromUtc, [FromQuery] DateTime toUtc, [FromQuery] Guid? supplierId, CancellationToken ct) =>
        reports.PurchasesAsync(supplierId, fromUtc, toUtc, ct);

    [HttpGet("supplier-statement/{supplierId:guid}"), Authorize(Roles = AppRoles.FinanceManager)]
    public Task<SupplierStatementDto> SupplierStatement(Guid supplierId, [FromQuery] string currency, [FromQuery] DateTime fromUtc, [FromQuery] DateTime toUtc, CancellationToken ct) =>
        reports.SupplierStatementAsync(supplierId, (currency ?? "").Trim().ToUpperInvariant(), fromUtc, toUtc, ct);

    [HttpGet("expenses"), Authorize(Roles = FinanceOrManager)]
    public Task<ExpenseReportDto> Expenses([FromQuery] DateTime fromUtc, [FromQuery] DateTime toUtc, [FromQuery] Guid? branchId, CancellationToken ct) =>
        reports.ExpensesAsync(Actor, Financial, branchId, fromUtc, toUtc, ct);

    [HttpGet("losses"), Authorize(Roles = FinanceOrManager)]
    public Task<LossReportDto> Losses([FromQuery] DateTime fromUtc, [FromQuery] DateTime toUtc, [FromQuery] Guid? branchId, CancellationToken ct) =>
        reports.LossesAsync(Actor, Financial, branchId, fromUtc, toUtc, ct);

    [HttpGet("my-day/{branchId:guid}"), Authorize(Roles = AppRoles.Seller + "," + AppRoles.BranchManager)]
    public async Task<IActionResult> MyDay(Guid branchId, CancellationToken ct)
    {
        if (!await db.UserBranchAssignments.AnyAsync(a => a.UserId == Actor && a.BranchId == branchId, ct)) return Forbid();
        return Ok(await reports.SellerDayAsync(Actor, branchId, ct));
    }
}
