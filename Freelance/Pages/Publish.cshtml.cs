using Freelance.Controllers;
using Freelance.Dtos;
using Microsoft.AspNetCore.Mvc;

namespace Freelance.Pages;

public sealed class PublishPage : SitePage
{
    public List<CategoryDto> Categories { get; private set; } = [];
    public BalanceDto? Balance { get; private set; }
    public Guid RequestId { get; private set; } = Guid.NewGuid();

    public async Task OnGetAsync()
    {
        await LoadAccount();
        if (!IsMember) return;
        Balance = (await Api<AccountController>().GetBalance(Stop)).Value;
        Categories = (await Api<CategoriesController>().GetCategories(Stop)).Value ?? [];
    }

    public async Task<IActionResult> OnPostAsync(string? title, string? description, string? budget,
        int categoryId, string? mode, DateOnly? date, int? days, Guid? requestId)
    {
        RequestId = requestId ?? RequestId;
        var request = new CreateProjectDto
        {
            Title = title ?? "", Description = description ?? "", Budget = FormAmount(budget, nameof(budget)), CategoryId = categoryId,
            Deadline = mode == "date" ? date : null, DeadlineDays = mode == "days" ? days : null, RequestId = RequestId
        };
        if (Valid(request))
        {
            var result = await Api<ProjectsController>().CreateProject(request, Stop);
            if (Completed(result.Result) && (result.Value ?? (result.Result as ObjectResult)?.Value as ProjectDto) is { } project)
            {
                Notice = "Проект опубликован.";
                return LocalRedirect($"/project.html?id={project.Id}&view=customer");
            }
        }
        await OnGetAsync();
        return Page();
    }
}
