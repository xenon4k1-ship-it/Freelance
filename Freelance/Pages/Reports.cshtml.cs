using Freelance.Controllers;
using Freelance.Data;
using Freelance.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Freelance.Pages;

[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ReportsPage(FreelanceDbContext db) : SitePage
{
    [BindProperty(SupportsGet = true)] public int? ProjectId { get; set; }
    public bool History { get; private set; }
    public string? ProjectTitle { get; private set; }
    public List<ReportRow> Items { get; private set; } = [];

    public sealed record ReportRow(int Id, int ProjectId, string ProjectTitle, ProjectStatus Status, string Reporter,
        string Reason, DateTime CreatedAt, ReportDecision? Decision, string? Reviewer, string? Note, DateTime? ReviewedAt);

    public async Task<IActionResult> OnGetAsync(bool history = false)
    {
        await LoadAccount();
        if (Account is null) return StatusCode(401);
        if (ProjectId.HasValue)
        {
            if (!IsMember) return StatusCode(403);
            var project = await Api<ProjectsController>().GetProject(ProjectId.Value, Stop);
            if (Completed(project.Result)) ProjectTitle = project.Value?.Title;
            return Page();
        }

        History = history;
        var query = db.ProjectReports.AsNoTracking();
        query = IsAdmin ? query.Where(report => (report.Decision != null) == history)
            : query.Where(report => report.ReporterId == Account.Id);
        Items = await query.OrderByDescending(report => IsAdmin && history ? report.ReviewedAt : report.CreatedAt)
            .ThenByDescending(report => report.Id)
            .Select(report => new ReportRow(report.Id, report.ProjectId, report.Project.Title, report.Project.Status,
                report.Reporter.Name, report.Reason, report.CreatedAt, report.Decision,
                report.Reviewer == null ? null : report.Reviewer.Name, report.ReviewNote, report.ReviewedAt))
            .ToListAsync(Stop);
        return Page();
    }

    public async Task<IActionResult> OnPostSubmitAsync(string? reason)
    {
        await LoadAccount();
        if (Account is null) return StatusCode(401);
        if (!IsMember) return StatusCode(403);
        if (ProjectId is not int id) return BadRequest();
        var project = await Api<ProjectsController>().GetProject(id, Stop);
        if (!Completed(project.Result) || project.Value is null) return Page();
        ProjectTitle = project.Value.Title;

        reason = reason?.Trim();
        if (string.IsNullOrEmpty(reason) || reason.Length > 2000)
        {
            ModelState.AddModelError(nameof(reason), "Укажите причину жалобы длиной от 1 до 2000 символов.");
            Response.StatusCode = 400;
            return Page();
        }

        db.ProjectReports.Add(new ProjectReport
        {
            ProjectId = id, ReporterId = Account.Id, Reason = reason, CreatedAt = DateTime.UtcNow
        });
        try
        {
            await db.SaveChangesAsync(Stop);
        }
        catch (DbUpdateException error) when (error.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: FreelanceDbContext.PendingProjectReportIndex
        })
        {
            ModelState.AddModelError("", "По этому проекту ваша жалоба уже ожидает рассмотрения.");
            Response.StatusCode = 409;
            return Page();
        }
        Notice = "Жалоба отправлена администратору.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostReviewAsync(int id, ReportDecision? decision, string? note)
    {
        await LoadAccount();
        if (Account is null) return StatusCode(401);
        if (!IsAdmin) return StatusCode(403);
        note = note?.Trim();
        if (!ModelState.IsValid || decision is not (ReportDecision.Dismissed or ReportDecision.Upheld) ||
            string.IsNullOrEmpty(note) || note.Length > 2000)
        {
            ModelState.AddModelError("", "Выберите решение и укажите пояснение длиной от 1 до 2000 символов.");
            Response.StatusCode = 400;
            return await OnGetAsync();
        }

        var reviewerId = Account.Id;
        var now = DateTime.UtcNow;
        var updated = await db.ProjectReports.Where(report => report.Id == id && report.Decision == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(report => report.Decision, decision)
                .SetProperty(report => report.ReviewerId, reviewerId)
                .SetProperty(report => report.ReviewedAt, now)
                .SetProperty(report => report.ReviewNote, note), Stop);
        if (updated != 1)
        {
            ModelState.AddModelError("", "Жалоба уже рассмотрена или не найдена.");
            Response.StatusCode = 409;
            return await OnGetAsync();
        }
        Notice = "Решение сохранено в истории модерации.";
        return RedirectToPage(new { history = true });
    }

    public static string DecisionLabel(ReportDecision? decision) => decision switch
    {
        ReportDecision.Upheld => "Жалоба подтверждена",
        ReportDecision.Dismissed => "Жалоба отклонена",
        _ => "Ожидает рассмотрения"
    };
}
