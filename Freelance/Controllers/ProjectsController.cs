using System.Linq.Expressions;
using System.Security.Claims;
using Freelance.Data;
using Freelance.Dtos;
using Freelance.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Freelance.Controllers;

[ApiController]
[Route("api/projects")]
public sealed partial class ProjectsController(FreelanceDbContext db) : ControllerBase
{
    internal static readonly Expression<Func<Project, ProjectDto>> ToProjectDto = project =>
        new ProjectDto(project.Id, project.Title, project.Description, project.Budget, project.PublishedAt,
            project.Deadline, project.CategoryId, project.CustomerId, project.Status,
            project.CandidateId, project.ContractorId, project.PaymentStatus, project.Rating, project.PlatformCommission);

    private static readonly Func<Project, ProjectDto> MapProject = ToProjectDto.Compile();

    [HttpGet]
    public async Task<ActionResult<List<ProjectDto>>> GetProjects(CancellationToken cancellationToken) =>
        await ListProjectsAsync(OpenProjects(db.Projects), cancellationToken);

    internal static IQueryable<Project> OpenProjects(IQueryable<Project> projects) =>
        projects.Where(project => project.Status == ProjectStatus.Open);

    internal static IQueryable<Project> ParticipantProjects(IQueryable<Project> projects, int userId, string? side) =>
        projects.Where(project =>
            (side != "contractor" && project.CustomerId == userId) ||
            (side != "customer" && (project.CandidateId == userId || project.ContractorId == userId)));

    [HttpGet("mine")]
    public async Task<ActionResult<List<ProjectDto>>> GetMyProjects(
        [FromQuery] string? side, CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
            return Unauthorized();

        if (user.Role != UserRole.Member)
            return StatusCode(StatusCodes.Status403Forbidden);
        if (side is not (null or "customer" or "contractor"))
        {
            ModelState.AddModelError(nameof(side), "Укажите customer или contractor.");
            return ValidationProblem(ModelState);
        }

        return await ListProjectsAsync(ParticipantProjects(db.Projects, user.Id, side), cancellationToken);
    }

    [HttpGet("moderation")]
    public async Task<ActionResult<List<ProjectDto>>> GetProjectsForModeration(CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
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

        var user = await GetCurrentUserAsync(cancellationToken);
        var canView = user is not null && (user.Role == UserRole.Administrator ||
            (user.Role == UserRole.Member &&
                (user.Id == project.CustomerId || user.Id == project.CandidateId || user.Id == project.ContractorId)));
        return canView ? project : NotFound();
    }

    [HttpPost]
    public async Task<ActionResult<ProjectDto>> CreateProject(
        CreateProjectDto request, CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
            return Unauthorized();
        if (user.Role != UserRole.Member)
            return StatusCode(StatusCodes.Status403Forbidden);

        if (request.Deadline.HasValue == request.DeadlineDays.HasValue)
            ModelState.AddModelError(nameof(request.Deadline), "Укажите дату или количество дней.");
        if (request.RequestId == Guid.Empty)
            ModelState.AddModelError(nameof(request.RequestId), "Укажите непустой идентификатор публикации.");
        if (decimal.Round(request.Budget, 2) != request.Budget)
            ModelState.AddModelError(nameof(request.Budget), "Допускается до двух знаков после запятой.");
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await db.LockWalletAsync(user.Id, cancellationToken);
        if (request.RequestId is Guid requestId)
        {
            var existing = await db.Projects.AsNoTracking().SingleOrDefaultAsync(
                project => project.CustomerId == user.Id && project.PublicationRequestId == requestId, cancellationToken);
            if (existing is not null)
            {
                var existingDeadline = request.Deadline ??
                    DateOnly.FromDateTime(existing.PublishedAt).AddDays(request.DeadlineDays!.Value);
                if (existing.Title != request.Title.Trim() || existing.Description != request.Description.Trim() ||
                    existing.Budget != request.Budget || existing.CategoryId != request.CategoryId ||
                    existing.Deadline != existingDeadline)
                    return WorkflowConflict("Этот запрос публикации уже обработан с другими данными.");

                return CreatedAtAction(nameof(GetProject), new { id = existing.Id }, MapProject(existing));
            }
        }

        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now);
        if (request.Deadline < today)
            ModelState.AddModelError(nameof(request.Deadline), "Срок проекта не может быть в прошлом.");
        if (!await db.Categories.AnyAsync(category => category.Id == request.CategoryId, cancellationToken))
            ModelState.AddModelError(nameof(request.CategoryId), "Категория не найдена.");
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);
        if (await db.GetAvailableBalanceAsync(user.Id, cancellationToken) < request.Budget)
            return WorkflowConflict("Недостаточно средств. Пополните баланс, чтобы зарезервировать бюджет проекта.");

        var project = new Project
        {
            Title = request.Title.Trim(),
            Description = request.Description.Trim(),
            Budget = request.Budget,
            PlatformCommission = Project.CalculateCommission(request.Budget),
            PublishedAt = now,
            Deadline = request.Deadline ?? today.AddDays(request.DeadlineDays!.Value),
            CategoryId = request.CategoryId,
            CustomerId = user.Id,
            Status = ProjectStatus.Open,
            PaymentStatus = ProjectPaymentStatus.Reserved,
            PublicationRequestId = request.RequestId
        };
        db.Projects.Add(project);
        AddProjectMovement(project, user.Id, BalanceMovementKind.Reservation, -project.Budget);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return CreatedAtAction(nameof(GetProject), new { id = project.Id }, MapProject(project));
    }

    [HttpPost("{id:int}/responses")]
    public async Task<ActionResult<ProjectResponseDto>> CreateResponse(
        int id, CreateProjectResponseDto request, CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
            return Unauthorized();
        if (user.Role != UserRole.Member)
            return StatusCode(StatusCodes.Status403Forbidden);

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var project = await db.LockProjectAsync(id, cancellationToken);
        if (project is null)
            return NotFound();
        if (project.CustomerId == user.Id)
            return Problem(statusCode: StatusCodes.Status403Forbidden, detail: "Нельзя откликнуться на свой проект.");
        if (project.Status != ProjectStatus.Open)
            return Problem(statusCode: StatusCodes.Status409Conflict, detail: "Проект закрыт для откликов.");

        var now = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(now);
        if (request.ProposedDeadline.HasValue == request.ProposedDeadlineDays.HasValue)
            ModelState.AddModelError(nameof(request.ProposedDeadline), "Укажите дату или количество дней.");
        if (request.ProposedDeadline < today)
            ModelState.AddModelError(nameof(request.ProposedDeadline), "Предлагаемый срок не может быть в прошлом.");
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var response = new ProjectResponse
        {
            ProjectId = id,
            ContractorId = user.Id,
            Comment = request.Comment.Trim(),
            ProposedDeadline = request.ProposedDeadline ?? today.AddDays(request.ProposedDeadlineDays!.Value),
            SubmittedAt = now
        };
        db.ProjectResponses.Add(response);
        AddNotification(project.Id, project.CustomerId, NotificationKind.ResponseReceived);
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
            response.Id, response.ProjectId, response.ContractorId, user.Name, response.Comment,
            response.ProposedDeadline, response.SubmittedAt));
    }

    [HttpGet("{id:int}/responses")]
    public async Task<ActionResult<List<ProjectResponseDto>>> GetResponses(int id, CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
            return Unauthorized();

        var customerId = await db.Projects.Where(project => project.Id == id)
            .Select(project => (int?)project.CustomerId).SingleOrDefaultAsync(cancellationToken);
        if (customerId is null)
            return NotFound();
        if (user.Role != UserRole.Member || customerId != user.Id)
            return StatusCode(StatusCodes.Status403Forbidden);

        var responses =
            from response in db.ProjectResponses
            join contractor in db.Users on response.ContractorId equals contractor.Id
            where response.ProjectId == id
            orderby response.SubmittedAt, response.Id
            select new ProjectResponseDto(response.Id, response.ProjectId, response.ContractorId, contractor.Name,
                response.Comment, response.ProposedDeadline, response.SubmittedAt);
        return await responses.ToListAsync(cancellationToken);
    }

    private static Task<List<ProjectDto>> ListProjectsAsync(
        IQueryable<Project> projects, CancellationToken cancellationToken) =>
        projects.OrderByDescending(project => project.PublishedAt).ThenByDescending(project => project.Id)
            .Select(ToProjectDto).ToListAsync(cancellationToken);

    private Task<User?> GetCurrentUserAsync(CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var accountId))
            return Task.FromResult<User?>(null);

        return db.Users.AsNoTracking().SingleOrDefaultAsync(
            user => user.Id == accountId && user.PasswordHash != null, cancellationToken);
    }
}
