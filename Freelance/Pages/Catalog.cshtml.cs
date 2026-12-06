using Freelance.Controllers;
using Freelance.Dtos;
using Freelance.Models;
using Microsoft.AspNetCore.Mvc;

namespace Freelance.Pages;

public sealed class Catalog : SitePage
{
    public IReadOnlyList<ProjectDto> Projects { get; private set; } = [];
    public Dictionary<int, string> Categories { get; private set; } = [];
    public string? View { get; private set; }
    public string? Search { get; private set; }
    public ProjectStatus? Status { get; private set; }
    public bool Moderation => Request.Path == "/admin.html";

    public async Task<IActionResult> OnGetAsync(string? view, string? search, ProjectStatus? status, int? project)
    {
        if (project is > 0) return LocalRedirect($"/project.html?id={project}");
        await LoadAccount();
        View = IsMember && view is "customer" or "contractor" ? view : null;
        Search = search;
        Status = status;
        var api = Api<ProjectsController>();
        var result = Moderation ? await api.GetProjectsForModeration(Stop)
            : View is not null ? await api.GetMyProjects(View, Stop) : await api.GetProjects(Stop);
        if (!Completed(result.Result)) return Page();
        Categories = (await Api<CategoriesController>().GetCategories(Stop)).Value!
            .ToDictionary(item => item.Id, item => item.Name);
        Projects = (result.Value ?? []).Where(item =>
            (!Moderation || status is null || item.Status == status) &&
            (string.IsNullOrWhiteSpace(search) || item.Title.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                Categories.GetValueOrDefault(item.CategoryId, "").Contains(search, StringComparison.OrdinalIgnoreCase))).ToArray();
        return Page();
    }
}
