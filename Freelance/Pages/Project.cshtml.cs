using Freelance.Controllers;
using Freelance.Dtos;
using Freelance.Models;
using Microsoft.AspNetCore.Mvc;

namespace Freelance.Pages;

[RequestSizeLimit(5 * 1024 * 1024 + 65536)]
[RequestFormLimits(MultipartBodyLengthLimit = 5 * 1024 * 1024 + 65536, MemoryBufferThreshold = 5 * 1024 * 1024 + 65536)]
public sealed class ProjectPage : SitePage
{
    [BindProperty(SupportsGet = true)] public int Id { get; set; }
    [BindProperty(SupportsGet = true)] public string? View { get; set; }
    public ProjectDto? Project { get; private set; }
    public string Category { get; private set; } = "";
    public List<ProjectResponseDto> Responses { get; private set; } = [];
    public List<ProjectSubmissionDto> Submissions { get; private set; } = [];
    public ProjectMessagesDto? Chat { get; private set; }
    public bool Owns => IsMember && Project is not null && Project.CustomerId == Account!.Id;
    public bool Assigned => IsMember && Project?.ContractorId == Account!.Id;
    public bool Candidate => IsMember && Project?.CandidateId == Account!.Id;

    public int? DaysRemaining => Project is { Status: ProjectStatus.Open or ProjectStatus.AwaitingConfirmation or ProjectStatus.InProgress } project
        ? project.Deadline.DayNumber - DateOnly.FromDateTime(DateTime.UtcNow).DayNumber
        : null;

    public static string DeadlineNotice(int days) => days switch
    {
        < 0 => "Срок истёк",
        0 => "Срок сегодня",
        _ => $"Осталось {DayCount(days)}"
    };

    public string? NextStep => Project?.Status switch
    {
        ProjectStatus.Open when Owns && Responses.Count > 0 => "Выберите исполнителя из откликов.",
        ProjectStatus.Open when Owns => "Дождитесь откликов на проект.",
        ProjectStatus.Open => "Проект принимает отклики.",
        ProjectStatus.AwaitingConfirmation when Candidate => "Подтвердите участие или откажитесь от приглашения.",
        ProjectStatus.AwaitingConfirmation => "Выбранный исполнитель должен подтвердить участие.",
        ProjectStatus.InProgress when Assigned => "Отправьте результат работы на проверку.",
        ProjectStatus.InProgress => "Исполнитель должен отправить результат на проверку.",
        ProjectStatus.UnderReview when Owns => "Проверьте результат и примите работу или верните её на доработку.",
        ProjectStatus.UnderReview => "Заказчик проверяет результат работы.",
        ProjectStatus.Completed when Owns && Project.Rating is null && Project.ContractorId.HasValue =>
            "Вы можете оценить работу исполнителя.",
        _ => null
    };

    private async Task Load(long? before = null)
    {
        await LoadAccount();
        var api = Api<ProjectsController>();
        var result = await api.GetProject(Id, Stop);
        if (!Completed(result.Result)) return;
        Project = result.Value;
        if (Project is null) return;
        Category = (await Api<CategoriesController>().GetCategories(Stop)).Value!
            .FirstOrDefault(item => item.Id == Project.CategoryId)?.Name ?? "";
        if (Owns) Responses = (await api.GetResponses(Id, Stop)).Value ?? [];
        if (Project.ContractorId.HasValue && (Owns || Assigned))
        {
            Submissions = (await api.GetSubmissions(Id, Stop)).Value ?? [];
            Chat = (await api.GetMessages(Id, before, Stop)).Value;
        }
    }

    public Task OnGetAsync(long? before) => Load(before);

    private async Task<IActionResult> Run<T>(T data, Func<ProjectsController, Task<IActionResult?>> action, string notice)
    {
        if (Valid(data!) && Completed(await action(Api<ProjectsController>())))
        {
            Notice = notice;
            return RedirectToPage("/Project", new { id = Id, view = View });
        }
        await Load();
        return Page();
    }

    public Task<IActionResult> OnPostRespondAsync(string? comment, string? mode, DateOnly? date, int? days)
    {
        var data = new CreateProjectResponseDto
        {
            Comment = comment ?? "", ProposedDeadline = mode == "date" ? date : null,
            ProposedDeadlineDays = mode == "days" ? days : null
        };
        return Run(data, async api => (await api.CreateResponse(Id, data, Stop)).Result, "Отклик отправлен.");
    }

    public Task<IActionResult> OnPostSelectAsync(int responseId) =>
        Run(new object(), async api => (await api.SelectResponse(Id, responseId, Stop)).Result, "Кандидат выбран.");
    public Task<IActionResult> OnPostConfirmAsync() =>
        Run(new object(), async api => (await api.Confirm(Id, Stop)).Result, "Участие подтверждено.");
    public Task<IActionResult> OnPostDeclineAsync() =>
        Run(new object(), async api => (await api.Decline(Id, Stop)).Result, "Приглашение отклонено.");
    public Task<IActionResult> OnPostCloseAsync() =>
        Run(new object(), async api => (await api.Close(Id, Stop)).Result, "Проект закрыт.");
    public Task<IActionResult> OnPostSubmitAsync(string? result, IFormFile? file)
    {
        var data = new SubmitProjectFormDto { Result = result, File = file };
        return Run(data, async api => (await api.SubmitWithFile(Id, data, Stop)).Result, "Работа отправлена.");
    }

    public Task<IActionResult> OnPostReviewAsync(string? comment, string? decision)
    {
        var data = new ReviewProjectDto { Comment = comment };
        return decision switch
        {
            "accept" => Run(data, async api => (await api.Accept(Id, data, Stop)).Result, "Работа принята. Проект завершён."),
            "revision" => Run(data, async api => (await api.RequestRevision(Id, data, Stop)).Result, "Работа возвращена на доработку."),
            _ => Task.FromResult<IActionResult>(BadRequest())
        };
    }

    public Task<IActionResult> OnPostRateAsync(int rating)
    {
        var data = new RateProjectDto { Rating = rating };
        return Run(data, async api => (await api.RateWork(Id, data, Stop)).Result, "Оценка сохранена.");
    }

    public Task<IActionResult> OnPostMessageAsync(string? text)
    {
        var data = new SendProjectMessageDto { Text = text ?? "" };
        return Run(data, async api => await api.SendProjectMessage(Id, data, Stop),
            "Сообщение отправлено.");
    }
}

