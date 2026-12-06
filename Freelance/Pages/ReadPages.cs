using Freelance.Controllers;
using Freelance.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace Freelance.Pages;

public sealed class PublicProfile : SitePage
{
    public ContractorProfileDto? Profile { get; private set; }
    public async Task OnGetAsync(int id)
    {
        await LoadAccount();
        var result = await Api<ContractorsController>().GetProfile(id, Stop);
        if (Completed(result.Result)) Profile = result.Value;
    }

    public static bool SafeLink(string value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var url) && url.Scheme is "http" or "https";
}

public sealed class SentResponses : SitePage
{
    public List<SentProjectResponseDto> Responses { get; private set; } = [];
    public async Task OnGetAsync()
    {
        await LoadAccount();
        var result = await Api<ProjectsController>().GetSentResponses(Stop);
        if (Completed(result.Result)) Responses = result.Value ?? [];
    }
}

public sealed class Inbox : SitePage
{
    public List<ProjectNotificationDto> Items { get; private set; } = [];
    public async Task OnGetAsync()
    {
        await LoadAccount();
        var result = await Api<NotificationsController>().GetNotifications(Stop);
        if (Completed(result.Result)) Items = result.Value?.Items ?? [];
    }

    public async Task<IActionResult> OnPostReadAsync(int? id)
    {
        var api = Api<NotificationsController>();
        var result = id.HasValue ? await api.MarkRead(id.Value, Stop) : await api.MarkAllRead(Stop);
        if (Completed(result)) return RedirectToPage();
        await OnGetAsync();
        return Page();
    }

    public static string Label(string kind) => kind switch
    {
        "ResponseReceived" => "Получен новый отклик", "CandidateSelected" => "Заказчик выбрал вас",
        "ParticipationConfirmed" => "Исполнитель подтвердил участие", "ParticipationDeclined" => "Кандидат отказался от участия",
        "WorkSubmitted" => "Работа отправлена на проверку", "RevisionRequested" => "Работа возвращена на доработку",
        "WorkAccepted" => "Заказчик принял работу", "ProjectClosed" => "Проект закрыт", _ => "Изменение по проекту"
    };
}
