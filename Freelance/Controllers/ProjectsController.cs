using System.Linq.Expressions;
using Freelance.Data;
using Freelance.Dtos;
using Freelance.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Freelance.Controllers;

[ApiController]
[Route("api/projects")]
public sealed partial class ProjectsController(FreelanceDbContext db, IWebHostEnvironment environment) : ControllerBase
{
    private static readonly Expression<Func<Project, ProjectDto>> ToProjectDto = project =>
        new ProjectDto(project.Id, project.Title, project.Description, project.Budget, project.PublishedAt,
            project.Deadline, project.CategoryId, project.CustomerId, project.Status,
            project.CandidateId, project.ContractorId);

    private static readonly Func<Project, ProjectDto> MapProject = ToProjectDto.Compile();

    [HttpGet]
    public async Task<ActionResult<List<ProjectDto>>> GetProjects(CancellationToken cancellationToken) =>
        await ListProjectsAsync(db.Projects.Where(project => project.Status == ProjectStatus.Open), cancellationToken);

    [HttpGet("mine")]
    public async Task<ActionResult<List<ProjectDto>>> GetMyProjects(CancellationToken cancellationToken)
    {
        var user = await GetDemoUserAsync(cancellationToken);
        if (user is null)
            return Unauthorized();

        if (user.Role == UserRole.Customer)
            return await ListProjectsAsync(db.Projects.Where(project => project.CustomerId == user.Id), cancellationToken);
        if (user.Role == UserRole.Contractor)
        {
            return await ListProjectsAsync(
                db.Projects.Where(project => project.CandidateId == user.Id || project.ContractorId == user.Id),
                cancellationToken);
        }
        return StatusCode(StatusCodes.Status403Forbidden);
    }

    [HttpGet("moderation")]
    public async Task<ActionResult<List<ProjectDto>>> GetProjectsForModeration(CancellationToken cancellationToken)
    {
        var user = await GetDemoUserAsync(cancellationToken);
        if (user is null)
            return Unauthorized();
        if (user.Role != UserRole.Administrator)
            return StatusCode(StatusCodes.Status403Forbidden);

        return await ListProjectsAsync(db.Projects, cancellationToken);
    }

    [HttpGet("{id:int}")]
    public async Task<ActionResult<ProjectDto>> GetProject(int id, CancellationToken cancellationToken)
    {
        var project = await db.Projects.Where(project => project.Id == id)
            .Select(ToProjectDto).SingleOrDefaultAsync(cancellationToken);
        if (project is null)
            return NotFound();
        if (project.Status == ProjectStatus.Open)
            return project;

        var user = await GetDemoUserAsync(cancellationToken);
        var canView = user is not null && (user.Role == UserRole.Administrator ||
            (user.Role == UserRole.Customer && user.Id == project.CustomerId) ||
            (user.Role == UserRole.Contractor && (user.Id == project.CandidateId || user.Id == project.ContractorId)));
        return canView ? project : NotFound();
    }

    [HttpPost]
    public async Task<ActionResult<ProjectDto>> CreateProject(
        CreateProjectDto request, CancellationToken cancellationToken)
    {
        var user = await GetDemoUserAsync(cancellationToken);
        if (user is null)
            return Unauthorized();
        if (user.Role != UserRole.Customer)
            return StatusCode(StatusCodes.Status403Forbidden);

        var now = DateTime.UtcNow;
        if (request.Deadline < DateOnly.FromDateTime(now))
            ModelState.AddModelError(nameof(request.Deadline), "Срок проекта не может быть в прошлом.");
        if (decimal.Round(request.Budget, 2) != request.Budget)
            ModelState.AddModelError(nameof(request.Budget), "Допускается до двух знаков после запятой.");
        if (!await db.Categories.AnyAsync(category => category.Id == request.CategoryId, cancellationToken))
            ModelState.AddModelError(nameof(request.CategoryId), "Категория не найдена.");
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var project = new Project
        {
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            Budget = request.Budget,
            PublishedAt = now,
            Deadline = request.Deadline!.Value,
            CategoryId = request.CategoryId,
            CustomerId = user.Id,
            Status = ProjectStatus.Open
        };
        db.Projects.Add(project);
        await db.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(nameof(GetProject), new { id = project.Id }, MapProject(project));
    }

    [HttpPost("{id:int}/responses")]
    public async Task<ActionResult<ProjectResponseDto>> CreateResponse(
        int id, CreateProjectResponseDto request, CancellationToken cancellationToken)
    {
        var user = await GetDemoUserAsync(cancellationToken);
        if (user is null)
            return Unauthorized();
        if (user.Role != UserRole.Contractor)
            return StatusCode(StatusCodes.Status403Forbidden);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var project = await db.LockProjectAsync(id, cancellationToken);
        if (project is null)
            return NotFound();
        if (project.Status != ProjectStatus.Open)
            return Problem(statusCode: StatusCodes.Status409Conflict, detail: "Проект закрыт для откликов.");

        var now = DateTime.UtcNow;
        if (request.ProposedDeadline < DateOnly.FromDateTime(now))
        {
            ModelState.AddModelError(nameof(request.ProposedDeadline), "Предлагаемый срок не может быть в прошлом.");
            return ValidationProblem(ModelState);
        }

        var response = new ProjectResponse
        {
            ProjectId = id,
            ContractorId = user.Id,
            Comment = request.Comment.Trim(),
            ProposedDeadline = request.ProposedDeadline!.Value,
            SubmittedAt = now
        };
        db.ProjectResponses.Add(response);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: FreelanceDbContext.UniqueProjectResponseIndex
        })
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, detail: "Вы уже откликнулись на этот проект.");
        }

        return StatusCode(StatusCodes.Status201Created, new ProjectResponseDto(
            response.Id, response.ProjectId, response.ContractorId, response.Comment,
            response.ProposedDeadline, response.SubmittedAt));
    }

    [HttpGet("{id:int}/responses")]
    public async Task<ActionResult<List<ProjectResponseDto>>> GetResponses(int id, CancellationToken cancellationToken)
    {
        var user = await GetDemoUserAsync(cancellationToken);
        if (user is null)
            return Unauthorized();

        var customerId = await db.Projects.Where(project => project.Id == id)
            .Select(project => (int?)project.CustomerId).SingleOrDefaultAsync(cancellationToken);
        if (customerId is null)
            return NotFound();
        if (user.Role != UserRole.Customer || customerId != user.Id)
            return StatusCode(StatusCodes.Status403Forbidden);

        return await db.ProjectResponses.Where(response => response.ProjectId == id)
            .OrderBy(response => response.SubmittedAt).ThenBy(response => response.Id)
            .Select(response => new ProjectResponseDto(response.Id, response.ProjectId, response.ContractorId,
                response.Comment, response.ProposedDeadline, response.SubmittedAt))
            .ToListAsync(cancellationToken);
    }

    private static Task<List<ProjectDto>> ListProjectsAsync(
        IQueryable<Project> projects, CancellationToken cancellationToken) =>
        projects.OrderByDescending(project => project.PublishedAt).ThenByDescending(project => project.Id)
            .Select(ToProjectDto).ToListAsync(cancellationToken);

    private async Task<User?> GetDemoUserAsync(CancellationToken cancellationToken)
    {
        if (!environment.IsDevelopment() ||
            !Request.Headers.TryGetValue("X-Demo-User-Id", out var header) ||
            header.Count != 1 || !int.TryParse(header[0], out var userId) || userId <= 0)
        {
            return null;
        }

        return await db.Users.AsNoTracking().SingleOrDefaultAsync(user => user.Id == userId, cancellationToken);
    }
}
