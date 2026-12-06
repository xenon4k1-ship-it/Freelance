using Freelance.Data;
using Freelance.Dtos;
using Freelance.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Freelance.Controllers;

[ApiController]
[Route("api/contractors")]
public sealed class ContractorsController(FreelanceDbContext db) : ControllerBase
{
    [HttpGet("{id:int}")]
    public async Task<ActionResult<ContractorProfileDto>> GetProfile(int id, CancellationToken cancellationToken)
    {
        var profile = await db.Users.Where(user => user.Id == id && user.Role == UserRole.Member)
            .Select(user => new ContractorProfileDto(user.Id, user.Name, user.Bio, user.Skills, user.PortfolioLinks,
                db.Projects.Where(project => project.ContractorId == user.Id && project.Rating.HasValue)
                    .Average(project => (decimal?)project.Rating),
                db.Projects.Count(project => project.ContractorId == user.Id && project.Rating.HasValue)))
            .SingleOrDefaultAsync(cancellationToken);
        return profile is null ? NotFound() : profile;
    }
}
