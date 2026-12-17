using Freelance.Dtos;
using Freelance.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.EntityFrameworkCore;

namespace Freelance.Controllers;

public sealed partial class ProjectsController
{
    [HttpPost("{id:int}/responses/{responseId:int}/select")]
    public Task<ActionResult<ProjectDto>> SelectResponse(int id, int responseId, CancellationToken cancellationToken) =>
        ChangeProjectAsync(id, IsOwner, async (project, _, ct) =>
        {
            if (project.Status != ProjectStatus.Open)
                return WorkflowConflict("Выбрать исполнителя можно только для открытого проекта.");

            var candidateId = await db.ProjectResponses
                .Where(response => response.Id == responseId && response.ProjectId == id)
                .Select(response => (int?)response.ContractorId).SingleOrDefaultAsync(ct);
            if (candidateId is null)
                return NotFound();
            if (candidateId == project.CustomerId)
                return WorkflowConflict("Нельзя назначить владельца проекта исполнителем.");

            project.CandidateId = candidateId;
            project.Status = ProjectStatus.AwaitingConfirmation;
            AddNotification(project.Id, candidateId.Value, NotificationKind.CandidateSelected);
            return null;
        }, cancellationToken);

    [HttpPost("{id:int}/confirm")]
    public Task<ActionResult<ProjectDto>> Confirm(int id, CancellationToken cancellationToken) =>
        RespondToSelectionAsync(id, confirmed: true, cancellationToken);

    [HttpPost("{id:int}/decline")]
    public Task<ActionResult<ProjectDto>> Decline(int id, CancellationToken cancellationToken) =>
        RespondToSelectionAsync(id, confirmed: false, cancellationToken);

    [HttpPost("{id:int}/submit")]
    [Consumes("application/json")]
    public Task<ActionResult<ProjectDto>> Submit(
        int id, SubmitProjectDto request, CancellationToken cancellationToken) =>
        SubmitWorkAsync(id, request.Result.Trim(), null, cancellationToken);

    private Task<ActionResult<ProjectDto>> SubmitWorkAsync(
        int id, string result, SubmissionAttachment? attachment, CancellationToken cancellationToken) =>
        ChangeProjectAsync(id, IsAssignedContractor, (project, user, _) =>
        {
            if (project.Status != ProjectStatus.InProgress)
            {
                return Task.FromResult<ActionResult?>(
                    WorkflowConflict("Отправить результат можно только для проекта в работе."));
            }

            var submission = new ProjectSubmission
            {
                ProjectId = project.Id,
                ContractorId = user.Id,
                Result = result,
                SubmittedAt = DateTime.UtcNow,
                ReviewStatus = ReviewStatus.Pending
            };
            db.ProjectSubmissions.Add(submission);
            if (attachment is not null)
            {
                attachment.Submission = submission;
                db.SubmissionAttachments.Add(attachment);
            }
            project.Status = ProjectStatus.UnderReview;
            AddNotification(project.Id, project.CustomerId, NotificationKind.WorkSubmitted);
            return Task.FromResult<ActionResult?>(null);
        }, cancellationToken);

    [HttpGet("{id:int}/submissions")]
    public async Task<ActionResult<List<ProjectSubmissionDto>>> GetSubmissions(int id, CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
            return Unauthorized();

        var project = await db.Projects.AsNoTracking()
            .SingleOrDefaultAsync(project => project.Id == id, cancellationToken);
        if (project is null)
            return NotFound();
        if (!IsOwner(project, user) && !IsAssignedContractor(project, user))
            return StatusCode(StatusCodes.Status403Forbidden);

        return await db.ProjectSubmissions.Where(submission => submission.ProjectId == id)
            .OrderBy(submission => submission.Id)
            .Select(submission => new ProjectSubmissionDto(
                submission.Id, submission.ProjectId, submission.ContractorId, submission.Result,
                submission.SubmittedAt, submission.ReviewStatus, submission.ReviewComment, submission.ReviewedAt,
                db.SubmissionAttachments.Where(item => item.SubmissionId == submission.Id)
                    .Select(item => item.FileName).FirstOrDefault()))
            .ToListAsync(cancellationToken);
    }

    [HttpPost("{id:int}/accept")]
    public Task<ActionResult<ProjectDto>> Accept(
        int id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewProjectDto? request,
        CancellationToken cancellationToken) =>
        ReviewSubmissionAsync(id, accepted: true, request?.Comment, cancellationToken);

    [HttpPost("{id:int}/request-revision")]
    public Task<ActionResult<ProjectDto>> RequestRevision(
        int id,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ReviewProjectDto? request,
        CancellationToken cancellationToken) =>
        ReviewSubmissionAsync(id, accepted: false, request?.Comment, cancellationToken);

    [HttpPost("{id:int}/close")]
    public Task<ActionResult<ProjectDto>> Close(int id, CancellationToken cancellationToken) =>
        ChangeProjectAsync(id, (project, user) => IsOwner(project, user) || user.Role == UserRole.Administrator,
            async (project, user, ct) =>
            {
                if (project.Status is ProjectStatus.Completed or ProjectStatus.Closed)
                    return WorkflowConflict("Проект уже завершён или закрыт.");
                if (user.Role == UserRole.Member && project.Status != ProjectStatus.Open)
                    return WorkflowConflict("Заказчик может закрыть только открытый проект.");
                if (project.Status == ProjectStatus.UnderReview &&
                    await FindPendingSubmissionAsync(id, ct) is { } submission)
                    submission.ReviewStatus = ReviewStatus.Cancelled;

                if (user.Id != project.CustomerId)
                    AddNotification(project.Id, project.CustomerId, NotificationKind.ProjectClosed);
                if ((project.CandidateId ?? project.ContractorId) is int contractorId)
                    AddNotification(project.Id, contractorId, NotificationKind.ProjectClosed);

                if (project.PaymentStatus == ProjectPaymentStatus.Reserved)
                {
                    AddProjectMovement(project, project.CustomerId, BalanceMovementKind.Refund, project.Budget);
                    project.PaymentStatus = ProjectPaymentStatus.Refunded;
                }
                project.CandidateId = null;
                project.Status = ProjectStatus.Closed;
                return null;
            }, cancellationToken);

    private Task<ActionResult<ProjectDto>> RespondToSelectionAsync(
        int id, bool confirmed, CancellationToken cancellationToken) =>
        ChangeProjectAsync(id, (_, user) => user.Role == UserRole.Member, (project, user, _) =>
        {
            if (project.Status != ProjectStatus.AwaitingConfirmation)
                return Task.FromResult<ActionResult?>(WorkflowConflict("Проект не ожидает подтверждения."));
            if (project.CandidateId != user.Id || project.CustomerId == user.Id)
                return Task.FromResult<ActionResult?>(StatusCode(StatusCodes.Status403Forbidden));

            project.CandidateId = null;
            project.ContractorId = confirmed ? user.Id : null;
            project.Status = confirmed ? ProjectStatus.InProgress : ProjectStatus.Open;
            AddNotification(project.Id, project.CustomerId,
                confirmed ? NotificationKind.ParticipationConfirmed : NotificationKind.ParticipationDeclined);
            return Task.FromResult<ActionResult?>(null);
        }, cancellationToken);

    private Task<ActionResult<ProjectDto>> ReviewSubmissionAsync(
        int id, bool accepted, string? comment, CancellationToken cancellationToken) =>
        ChangeProjectAsync(id, IsOwner, async (project, _, ct) =>
        {
            if (project.Status != ProjectStatus.UnderReview)
                return WorkflowConflict("Результат можно проверить только для проекта на проверке.");

            if (!accepted && string.IsNullOrWhiteSpace(comment))
            {
                ModelState.AddModelError(nameof(ReviewProjectDto.Comment), "Укажите замечания к работе.");
                return ValidationProblem(ModelState);
            }

            var submission = await FindPendingSubmissionAsync(id, ct);
            if (submission is null)
                return WorkflowConflict("У проекта нет результата, ожидающего проверки.");

            submission.ReviewStatus = accepted ? ReviewStatus.Accepted : ReviewStatus.RevisionRequested;
            submission.ReviewComment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
            submission.ReviewedAt = DateTime.UtcNow;
            project.Status = accepted ? ProjectStatus.Completed : ProjectStatus.InProgress;
            if (accepted && project.PaymentStatus == ProjectPaymentStatus.Reserved)
            {
                AddProjectMovement(project, submission.ContractorId, BalanceMovementKind.Payout,
                    project.Budget - project.PlatformCommission);
                project.PaymentStatus = ProjectPaymentStatus.Paid;
            }
            AddNotification(project.Id, submission.ContractorId,
                accepted ? NotificationKind.WorkAccepted : NotificationKind.RevisionRequested);
            return null;
        }, cancellationToken);

    private Task<ProjectSubmission?> FindPendingSubmissionAsync(int id, CancellationToken cancellationToken) =>
        db.ProjectSubmissions.SingleOrDefaultAsync(
            submission => submission.ProjectId == id && submission.ReviewStatus == ReviewStatus.Pending,
            cancellationToken);

    private void AddNotification(int projectId, int recipientId, NotificationKind kind) =>
        db.ProjectNotifications.Add(new ProjectNotification
        {
            ProjectId = projectId,
            RecipientId = recipientId,
            Kind = kind,
            CreatedAt = DateTime.UtcNow
        });

    private void AddProjectMovement(Project project, int userId, BalanceMovementKind kind, decimal amount) =>
        db.BalanceMovements.Add(new BalanceMovement
        {
            Project = project,
            UserId = userId,
            Kind = kind,
            Amount = amount,
            CreatedAt = DateTime.UtcNow
        });

    private async Task<ActionResult<ProjectDto>> ChangeProjectAsync(
        int id,
        Func<Project, User, bool> canChange,
        Func<Project, User, CancellationToken, Task<ActionResult?>> change,
        CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
            return Unauthorized();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var project = await db.LockProjectAsync(id, cancellationToken);
        if (project is null)
            return NotFound();
        if (!canChange(project, user))
            return StatusCode(StatusCodes.Status403Forbidden);

        var error = await change(project, user, cancellationToken);
        if (error is not null)
            return error;

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return MapProject(project);
    }

    private static bool IsOwner(Project project, User user) =>
        user.Role == UserRole.Member && project.CustomerId == user.Id;

    private static bool IsAssignedContractor(Project project, User user) =>
        user.Role == UserRole.Member && project.ContractorId == user.Id;

    private ObjectResult WorkflowConflict(string detail) =>
        Problem(statusCode: StatusCodes.Status409Conflict, detail: detail);
}
