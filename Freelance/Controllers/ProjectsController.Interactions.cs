using Freelance.Dtos;
using Freelance.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Freelance.Controllers;

public sealed partial class ProjectsController
{
    private const int MaxAttachmentBytes = 5 * 1024 * 1024;
    private const int UploadLimit = MaxAttachmentBytes + 64 * 1024;
    private const int MessagePageSize = 50;

    [HttpPost("{id:int}/submit")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(UploadLimit)]
    [RequestFormLimits(MultipartBodyLengthLimit = UploadLimit, MemoryBufferThreshold = UploadLimit)]
    public async Task<ActionResult<ProjectDto>> SubmitWithFile(
        int id, [FromForm] SubmitProjectFormDto request, CancellationToken cancellationToken)
    {
        var result = request.Result?.Trim() ?? string.Empty;
        if (result.Length == 0 && request.File is null)
            ModelState.AddModelError(nameof(request.Result), "Добавьте описание результата или файл.");

        var file = request.File;
        var fileName = file is null ? null : file.FileName.Split('/', '\\')[^1].Trim();
        if (file is not null)
        {
            if (file.Length is < 1 or > MaxAttachmentBytes)
                ModelState.AddModelError(nameof(request.File), "Выберите файл размером до 5 МБ.");
            if (string.IsNullOrWhiteSpace(fileName) || fileName.Length > 255 || fileName.Any(char.IsControl) ||
                fileName is "." or "..")
                ModelState.AddModelError(nameof(request.File), "Недопустимое имя файла.");
        }
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        SubmissionAttachment? attachment = null;
        if (file is not null)
        {
            var bytes = new byte[file.Length];
            await using var stream = file.OpenReadStream();
            await stream.ReadExactlyAsync(bytes, cancellationToken);
            attachment = new SubmissionAttachment { FileName = fileName!, Data = bytes };
        }
        return await SubmitWorkAsync(id, result, attachment, cancellationToken);
    }

    [HttpGet("{id:int}/submissions/{submissionId:int}/file")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<IActionResult> DownloadSubmission(int id, int submissionId, CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
            return Unauthorized();
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (project is null)
            return NotFound();
        if (!IsOwner(project, user) && !IsAssignedContractor(project, user))
            return StatusCode(StatusCodes.Status403Forbidden);

        var file = await db.SubmissionAttachments.AsNoTracking().SingleOrDefaultAsync(
            item => item.SubmissionId == submissionId && item.Submission.ProjectId == id, cancellationToken);
        if (file is null)
            return NotFound();
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(file.Data, "application/octet-stream", file.FileName);
    }

    [HttpGet("responses/sent")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<ActionResult<List<SentProjectResponseDto>>> GetSentResponses(CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
            return Unauthorized();
        if (user.Role != UserRole.Member)
            return StatusCode(StatusCodes.Status403Forbidden);

        var responses =
            from response in db.ProjectResponses
            join project in db.Projects on response.ProjectId equals project.Id
            where response.ContractorId == user.Id
            orderby response.SubmittedAt descending, response.Id descending
            select new SentProjectResponseDto(response.Id, project.Id, project.Title, project.Status,
                response.Comment, response.ProposedDeadline, response.SubmittedAt,
                project.Status == ProjectStatus.Open || project.CandidateId == user.Id || project.ContractorId == user.Id);
        return await responses.ToListAsync(cancellationToken);
    }

    [HttpPost("{id:int}/rating")]
    public Task<ActionResult<ProjectDto>> RateWork(int id, RateProjectDto request, CancellationToken cancellationToken) =>
        ChangeProjectAsync(id, IsOwner, (project, _, _) =>
        {
            if (project.Status != ProjectStatus.Completed || project.ContractorId is null || project.Rating.HasValue)
                return Task.FromResult<ActionResult?>(WorkflowConflict("Оценку можно поставить один раз после приёмки."));
            project.Rating = request.Rating;
            return Task.FromResult<ActionResult?>(null);
        }, cancellationToken);

    [HttpGet("{id:int}/messages")]
    [ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
    public async Task<ActionResult<ProjectMessagesDto>> GetMessages(
        int id, [FromQuery] long? before, CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
            return Unauthorized();
        var project = await db.Projects.AsNoTracking().SingleOrDefaultAsync(item => item.Id == id, cancellationToken);
        if (project is null)
            return NotFound();
        if (!CanReadConversation(project, user))
            return StatusCode(StatusCodes.Status403Forbidden);
        if (before is <= 0)
            return BadRequest();

        var history =
            from message in db.ProjectMessages
            join sender in db.Users on message.SenderId equals sender.Id
            where message.ProjectId == id && (before == null || message.Id < before)
            orderby message.Id descending
            select new ProjectMessageDto(message.Id, message.SenderId, sender.Name, message.Text, message.SentAt);
        var messages = await history.Take(MessagePageSize + 1).ToListAsync(cancellationToken);
        var hasEarlier = messages.Count > MessagePageSize;
        if (hasEarlier)
            messages.RemoveAt(MessagePageSize);
        messages.Reverse();
        return new ProjectMessagesDto(messages, hasEarlier);
    }

    [HttpPost("{id:int}/messages")]
    public async Task<IActionResult> SendProjectMessage(int id, SendProjectMessageDto request, CancellationToken cancellationToken)
    {
        var user = await GetCurrentUserAsync(cancellationToken);
        if (user is null)
            return Unauthorized();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var project = await db.LockProjectAsync(id, cancellationToken);
        if (project is null)
            return NotFound();
        if (!CanReadConversation(project, user))
            return StatusCode(StatusCodes.Status403Forbidden);
        if (project.Status is not (ProjectStatus.InProgress or ProjectStatus.UnderReview))
            return WorkflowConflict("Переписка по проекту доступна только для чтения.");

        var message = new ProjectMessage
        {
            ProjectId = id,
            SenderId = user.Id,
            Text = request.Text.Trim(),
            SentAt = DateTime.UtcNow
        };
        db.ProjectMessages.Add(message);
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return StatusCode(StatusCodes.Status201Created,
            new ProjectMessageDto(message.Id, user.Id, user.Name, message.Text, message.SentAt));
    }

    private static bool CanReadConversation(Project project, User user) =>
        project.ContractorId.HasValue && (IsOwner(project, user) || IsAssignedContractor(project, user));
}
