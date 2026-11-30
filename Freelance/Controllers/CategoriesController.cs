using Freelance.Data;
using Freelance.Dtos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Freelance.Controllers;

[ApiController]
[Route("api/categories")]
public sealed class CategoriesController(FreelanceDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<List<CategoryDto>>> GetCategories(CancellationToken cancellationToken) =>
        await db.Categories.OrderBy(category => category.Id)
            .Select(category => new CategoryDto(category.Id, category.Name))
            .ToListAsync(cancellationToken);
}
