using MarketApp.Application.Common.Security;
using MarketApp.Infrastructure.OpeningImport;
using MarketApp.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MarketApp.Api.Controllers;

// Phase 9 (Ahmed 2026-12-14): opening data comes from one Excel workbook. This controller only hands out the template
// and runs a read-only dry run; it never writes. (Writing the data is a separate, later step.)
[ApiController, Route("api/opening-import")]
[Authorize(Policy = "AuthenticatedUser", Roles = AppRoles.Stakeholder + "," + AppRoles.SystemAdmin)]
public sealed class OpeningImportController(AppDbContext db, OpeningValidator validator) : ControllerBase
{
    private const long MaxBytes = 5 * 1024 * 1024;

    [HttpGet("template")]
    public async Task<IActionResult> Template(CancellationToken ct)
    {
        var branches = (await db.Branches.AsNoTracking().Where(b => b.IsActive).OrderBy(b => b.Code)
            .Select(b => new { b.Code, b.Name }).ToListAsync(ct)).Select(b => (b.Code, b.Name)).ToList();
        var locations = (await db.InventoryLocations.AsNoTracking().Where(l => l.IsActive).OrderBy(l => l.Code)
            .Select(l => new { l.Code, l.Name }).ToListAsync(ct)).Select(l => (l.Code, l.Name)).ToList();
        return File(OpeningWorkbook.BuildTemplate(branches, locations),
            "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", "opening-balances-template.xlsx");
    }

    [HttpPost("validate")]
    [RequestSizeLimit(MaxBytes)]
    [ProducesResponseType(typeof(OpeningReport), 200)]
    public async Task<IActionResult> Validate(IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length == 0) return BadRequest(new { error = "لم يُرفع ملف." });
        if (file.Length > MaxBytes) return BadRequest(new { error = "الملف أكبر من 5 ميغابايت." });
        await using var stream = file.OpenReadStream();
        return Ok(await validator.ValidateAsync(stream, ct));
    }
}
