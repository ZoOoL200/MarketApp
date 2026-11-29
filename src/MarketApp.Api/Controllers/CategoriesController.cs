using MarketApp.Application.Common.Result;
using MarketApp.Application.DTOs.Categories;
using MarketApp.Application.Interfaces.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;

namespace MarketApp.Api.Controllers;

[ApiController]
[Route("api/categories")]
public class CategoriesController : ControllerBase
{
    private readonly ICategoryService _categoryService;

    public CategoriesController(ICategoryService categoryService)
    {
        _categoryService = categoryService;
    }

    [HttpGet]
    [Authorize(Policy="AuthenticatedUser",Roles="Stakeholder,PurchasingManager")]
    public async Task<ActionResult<IReadOnlyList<CategoryDto>>> GetAll(
        CancellationToken cancellationToken)
    {
        var categories = await _categoryService.GetAllAsync(
            cancellationToken);

        return Ok(categories);
    }

    [HttpGet("{id:guid}")]
    [Authorize(Policy="AuthenticatedUser",Roles="Stakeholder,PurchasingManager")]
    public async Task<ActionResult<CategoryDto>> GetById(
        Guid id,
        CancellationToken cancellationToken)
    {
        var category = await _categoryService.GetByIdAsync(
            id,
            cancellationToken);

        if (category is null)
        {
            return NotFound();
        }

        return Ok(category);
    }

    [HttpPost]
    [Authorize(Policy="AuthenticatedUser",Roles="PurchasingManager")]
    public async Task<ActionResult<CategoryDto>> Create(
        [FromBody] SaveCategoryDto request,
        CancellationToken cancellationToken)
    {
        var category = await _categoryService.CreateAsync(
            request,
            cancellationToken);

        return CreatedAtAction(
            nameof(GetById),
            new { id = category.Id },
            category);
    }

    [Authorize(Policy="AuthenticatedUser",Roles="PurchasingManager")]
    [HttpPut("{id:guid}")]
    public async Task<ActionResult<CategoryDto>> Update(
        Guid id,
        [FromBody] SaveCategoryDto request,
        CancellationToken cancellationToken)
    {
        var category = await _categoryService.UpdateAsync(
            id,
            request,
            cancellationToken);

        if (category is null)
        {
            return NotFound();
        }

        return Ok(category);
    }

    [Authorize(Policy="AuthenticatedUser",Roles="PurchasingManager")]
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(204)]
    public async Task<IActionResult> Delete(
        Guid id,
        CancellationToken cancellationToken)
    {
        var result = await _categoryService.DeleteAsync(
            id,
            cancellationToken);

        return result switch
        {
            CategoryDeleteResult.Deleted => NoContent(),

            CategoryDeleteResult.NotFound => NotFound(),

            CategoryDeleteResult.HasProducts => Problem(
                statusCode: StatusCodes.Status409Conflict,
                title: "Category cannot be deleted.",
                detail: "Move or remove its products first."),

            _ => throw new InvalidOperationException(
                "Unexpected category deletion result.")
        };
    }
}