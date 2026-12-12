using System.Data;
using System.Security.Claims;
using MarketApp.Application.Common.Security;
using MarketApp.Application.DTOs.Sales;
using MarketApp.Domain.Entity.Sales;
using MarketApp.Domain.Enums;
using MarketApp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Api.Controllers;

[ApiController, Route("api/branch-requests"), Authorize(Policy = "AuthenticatedUser")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class BranchRequestsController(AppDbContext db) : ControllerBase
{
    private Guid Actor => Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
    private bool Finance => User.IsInRole(AppRoles.FinanceManager);
    private Task<bool> Assigned(Guid id, CancellationToken ct) =>
        db.UserBranchAssignments.AnyAsync(x => x.UserId == Actor && x.BranchId == id && x.Branch.IsActive, ct);

    [HttpGet("policy"), Authorize(Roles = "FinanceManager,BranchManager,Seller")]
    public async Task<IActionResult> Policy(CancellationToken ct) =>
        Ok(new RegisterPolicyDto((await db.RegisterPolicies.AsNoTracking().SingleOrDefaultAsync(x => x.Id == 1, ct))?.Hours ?? 24));

    [HttpPost("policy"), Authorize(Roles = AppRoles.FinanceManager)]
    public async Task<IActionResult> Policy(RegisterPolicyDto input, CancellationToken ct)
    {
        if (input.Hours is < 1 or > 24) return BadRequest();
        var policy = await db.RegisterPolicies.SingleOrDefaultAsync(x => x.Id == 1, ct);
        if (policy == null) policy = db.RegisterPolicies.Add(new RegisterPolicy { Id = 1 }).Entity;
        policy.Hours = input.Hours;
        await db.SaveChangesAsync(ct);
        return Ok(input);
    }

    [HttpGet, Authorize(Roles = "FinanceManager,BranchManager,WarehouseOperator")]
    public async Task<IActionResult> List([FromQuery] Guid? branchId, [FromQuery] bool history, CancellationToken ct)
    {
        var query = db.BranchRequests.AsNoTracking();
        if (!Finance)
        {
            if (branchId.HasValue)
            {
                if (!User.IsInRole(AppRoles.BranchManager) || !await Assigned(branchId.Value, ct)) return Forbid();
            }
            else if (!User.IsInRole(AppRoles.WarehouseOperator)) return Forbid();
            query = query.Where(x => x.BranchId == branchId);
        }
        else if (branchId != null) query = query.Where(x => x.BranchId == branchId);
        if (!history) query = query.Where(x => x.Status == "Pending");
        var finance = Finance;
        var items = await query.OrderByDescending(x => x.CreatedAtUtc).ThenBy(x => x.Id)
            .Select(x => new BranchRequestRow(x.Id, x.Kind,
                (db.Branches.Where(b => b.Id == x.BranchId).Select(b => b.Name).FirstOrDefault() ?? "المركزي") + " " +
                (db.InventoryLocations.Where(l => l.Id == x.InventoryLocationId).Select(l => l.Name).FirstOrDefault() ?? ""),
                db.Products.Where(p => p.Id == x.ProductId).Select(p => p.Name).FirstOrDefault() ?? "",
                x.Quantity, finance || x.Kind == "Expense" ? x.Amount : null, x.Reason, x.Status, x.CreatedAtUtc, x.ExpectedStock))
            .ToListAsync(ct);
        return Ok(items);
    }

    // Branch damage and count shortage are charged at the baseline (BR-DMG-03/05). The owner keeps B − C on the lost
    // pieces (BR-PRF-05), so the unit baseline and cost in USD and today's rate are kept with the request.
    private async Task<decimal?> BranchLossValueAsync(BranchRequest row, Guid branchId, Guid productId, decimal? costUsd, CancellationToken ct)
    {
        var price = await db.BranchProductPrices.AsNoTracking().Where(p => p.BranchId == branchId && p.ProductId == productId)
            .Select(p => new { p.BaselineUnitPrice, p.BaselineUsd, p.SdgPerUsd }).SingleOrDefaultAsync(ct);
        if (price is null) return null;
        row.UnitBaselineUsd = price.BaselineUsd;
        row.UnitCostUsd = costUsd;
        row.SdgPerUsd = price.SdgPerUsd;
        return price.BaselineUnitPrice;
    }

    [HttpPost, Authorize(Roles = "BranchManager,WarehouseOperator")]
    public async Task<IActionResult> Submit(SubmitBranchRequest input, CancellationToken ct)
    {
        if (input.Id == Guid.Empty || input.Kind is not ("Damage" or "Count" or "Expense") ||
            string.IsNullOrWhiteSpace(input.Reason) || input.Reason.Trim().Length is < 3 or > 450 ||
            input.Value < 0 || input.Value > 1000000000m || input.Value == 0 && input.Kind != "Count" ||
            decimal.Round(input.Value, input.Kind == "Expense" ? 2 : 3) != input.Value)
            return Problem(statusCode:400, detail:"راجع الكمية أو المبلغ واكتب السبب.");
        if (input.BranchId is Guid branch)
        {
            if (!User.IsInRole(AppRoles.BranchManager) || !await Assigned(branch, ct)) return Forbid();
        }
        else if (!User.IsInRole(AppRoles.WarehouseOperator) || input.Kind != "Damage") return Forbid();
        var old = await db.BranchRequests.AsNoTracking().SingleOrDefaultAsync(x => x.Id == input.Id, ct);
        if (old != null)
        {
            if (old.CreatedByUserId != Actor || old.BranchId != input.BranchId || old.Kind != input.Kind ||
                old.ProductId != input.ProductId || old.InventoryLocationId != input.LocationId ||
                old.Reason != input.Reason.Trim() || (old.Kind == "Expense" ? old.Amount : old.Quantity) != input.Value)
                return Conflict();
            return Ok(new { old.Id });
        }
        var row = new BranchRequest { Id = input.Id, Kind = input.Kind, BranchId = input.BranchId,
            CreatedByUserId = Actor, CreatedAtUtc = DateTime.UtcNow, Reason = input.Reason.Trim() };
        if (input.Kind == "Expense")
        {
            if (input.ProductId != null || input.LocationId != null) return BadRequest();
            row.Amount = input.Value;
        }
        else
        {
            if (!await db.InventoryLocations.AnyAsync(l => l.Id == input.LocationId && l.IsActive && l.BranchId == input.BranchId, ct))
                return NotFound();
            var product = await db.Products.AsNoTracking().SingleOrDefaultAsync(p => p.Id == input.ProductId && p.IsActive, ct);
            if (product == null) return NotFound();
            var stock = await db.StockBalances.AsNoTracking().SingleOrDefaultAsync(b => b.InventoryLocationId == input.LocationId &&
                b.ProductId == input.ProductId, ct);
            row.ExpectedStock = stock?.Quantity ?? 0;
            row.Quantity = input.Value;
            row.ProductId = product.Id;
            row.InventoryLocationId = input.LocationId;
            if (input.Kind == "Count" && (input.ExpectedStock != row.ExpectedStock || input.Value == row.ExpectedStock))
                return Problem(statusCode:409, detail:"تغيّر الرصيد أو لا يوجد فرق جرد. حدّث المخزون.");
            if (input.Kind == "Damage")
            {
                if (row.Quantity > row.ExpectedStock) return Problem(statusCode:409, detail:"التالف يتجاوز الرصيد.");
                decimal? cost;
                if (input.BranchId == null)
                {
                    // Central stock is valued at its USD average cost (BR-FIN-01), shown in SDG at today's approved rate.
                    var currentRateId = await db.ExchangeRateStates.Where(x => x.Id == 1).Select(x => x.CurrentRateId).SingleOrDefaultAsync(ct);
                    var rate = await db.ExchangeRates.Where(r => r.Id == currentRateId).Select(r => (decimal?)r.SdgPerUsd).SingleOrDefaultAsync(ct);
                    if (rate is null or <= 0) return Problem(statusCode:409, detail:"لا يوجد سعر صرف معتمد لتقييم التالف.");
                    if (stock?.AverageUnitCostUsd is not decimal usd || usd <= 0) return Problem(statusCode:409, detail:"اطلب من المالية استكمال تكلفة الصنف أولاً.");
                    row.AmountUsd = decimal.Round(usd * input.Value, 6, MidpointRounding.AwayFromZero);
                    row.SdgPerUsd = rate;
                    cost = usd * rate;
                }
                else
                {
                    var price = await BranchLossValueAsync(row, input.BranchId.Value, input.ProductId!.Value, stock?.AverageUnitCostUsd, ct);
                    cost = price;
                }
                if (cost is null or <= 0) return Problem(statusCode:409, detail:"اطلب من المالية استكمال تكلفة الصنف أولاً.");
                row.Amount = decimal.Round(cost.Value * input.Value, 4, MidpointRounding.AwayFromZero);
                if (row.Amount <= 0 || row.Amount >= 100000000000000m) return BadRequest();
            }
            else if (input.BranchId is Guid countBranch && row.Quantity < row.ExpectedStock)
            {
                // BR-DMG-05: a count shortage is treated like branch damage, at the baseline, from the branch net.
                var price = await BranchLossValueAsync(row, countBranch, input.ProductId!.Value, stock?.AverageUnitCostUsd, ct);
                if (price is null or <= 0) return Problem(statusCode:409, detail:"اطلب من المالية استكمال سعر الأساس للصنف أولاً.");
                row.Amount = decimal.Round(price.Value * (row.ExpectedStock - row.Quantity), 4, MidpointRounding.AwayFromZero);
                if (row.Amount <= 0 || row.Amount >= 100000000000000m) return BadRequest();
            }
        }
        db.BranchRequests.Add(row);
        await db.SaveChangesAsync(ct);
        return Ok(new { row.Id });
    }

    [HttpPost("{id:guid}/review"), Authorize(Roles = AppRoles.FinanceManager)]
    public async Task<IActionResult> Review(Guid id, ReviewRequest input, CancellationToken ct)
    {
        await using var tx = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, ct);
        var row = await db.BranchRequests.SingleOrDefaultAsync(r => r.Id == id, ct);
        if (row == null) return NotFound();
        var decision = input.Approve ? "Approved" : "Rejected";
        if (row.Status == decision) return Ok(new { row.Id });
        if (row.Status != "Pending" || row.CreatedByUserId == Actor) return Conflict();
        var now = DateTime.UtcNow;
        if (input.Approve && row.BranchId.HasValue && !await db.Branches.AnyAsync(b => b.Id == row.BranchId && b.IsActive, ct))
            return Conflict();
        if (input.Approve && row.Kind != "Expense")
        {
            var location = row.InventoryLocationId!.Value;
            var product = row.ProductId!.Value;
            if (!await db.InventoryLocations.AnyAsync(l => l.Id == location && l.BranchId == row.BranchId && l.IsActive, ct))
                return Conflict();
            var stock = await db.StockBalances.SingleOrDefaultAsync(b => b.InventoryLocationId == location && b.ProductId == product, ct);
            if (stock == null) stock = db.StockBalances.Add(new() { InventoryLocationId = location, ProductId = product }).Entity;
            if (row.Kind == "Count" && stock.Quantity != row.ExpectedStock)
                return Problem(statusCode:409, detail:"تغيّر المخزون منذ الجرد. ارفض الطلب واطلب إعادة العد.");
            decimal delta = row.Kind == "Damage" ? -row.Quantity : row.Quantity - stock.Quantity;
            if (stock.Quantity + delta < 0 || delta == 0) return Conflict();
            var adjustment = new StockAdjustment { ClientAdjustmentId = id, CreatedByUserId = Actor,
                InventoryLocationId = location, ProductId = product, QuantityChange = delta,
                Reason = (row.Kind == "Damage" ? "تالف · " : "جرد · ") + row.Reason, RequestHash = id.ToString("N") };
            db.StockAdjustments.Add(adjustment);
            db.StockMovements.Add(new() { StockAdjustmentId = adjustment.Id, InventoryLocationId = location,
                ProductId = product, MovementType = StockMovementType.Adjustment, QuantityBefore = stock.Quantity,
                QuantityChange = delta, QuantityAfter = stock.Quantity + delta, OccurredAtUtc = now });
            stock.Quantity += delta;
        }
        if (input.Approve && row.BranchId is Guid branch && row.Amount > 0)
            db.BranchExpenses.Add(new() { BranchId = branch, ClientExpenseId = id, Amount = row.Amount, CreatedAtUtc = now,
                Number = await MarketApp.Infrastructure.Persistence.DocumentSequences.NextAsync(db, MarketApp.Application.Services.DocumentNumber.Expense,
                    await db.Branches.Where(b => b.Id == branch).Select(b => b.Code).SingleAsync(ct), now, ct),
                Description = (row.Kind switch { "Damage" => "تالف · ", "Count" => "عجز جرد · ", _ => "" }) + row.Reason, OccurredAtUtc = now,
                CreatedByUserId = Actor, RequestHash = id.ToString("N") });
        row.Status = decision;
        row.ReviewerId = Actor;
        row.ReviewedAtUtc = now;
        await db.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return Ok(new { row.Id });
    }
}
