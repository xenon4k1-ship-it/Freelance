using Freelance.Controllers;
using Freelance.Data;
using Freelance.Dtos;
using Freelance.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Freelance.Pages;

public sealed class Catalog(FreelanceDbContext db) : SitePage
{
    private const int PageSize = 10;

    public IReadOnlyList<ProjectDto> Projects { get; private set; } = [];
    public Dictionary<int, string> Categories { get; private set; } = [];
    public string? View { get; private set; }
    public string? Search { get; private set; }
    public ProjectStatus? Status { get; private set; }
    public int? CategoryId { get; private set; }
    public string? Sort { get; private set; }
    public int CurrentPage { get; private set; }
    public int PageCount { get; private set; }
    public decimal EarnedCommission { get; private set; }
    public bool Moderation => Request.Path == "/admin.html";
    public bool HasFilters => Search is not null || CategoryId is not null || Sort is not null || Status is not null;

    public async Task<IActionResult> OnGetAsync(string? view, string? search, ProjectStatus? status, int? project,
        int? categoryId, string? sort, int? p)
    {
        if (project is > 0) return LocalRedirect($"/project.html?id={project}");
        await LoadAccount();
        View = IsMember && view is "customer" or "contractor" ? view : null;
        if (Moderation && !IsAdmin)
        {
            Completed(Account is null ? Unauthorized() : StatusCode(StatusCodes.Status403Forbidden));
            return Page();
        }

        Search = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        Status = Moderation && status.HasValue && Enum.IsDefined(status.Value) ? status : null;
        CategoryId = categoryId is > 0 ? categoryId : null;
        Sort = sort is "budget-desc" or "budget-asc" or "deadline" ? sort : null;
        Categories = (await Api<CategoriesController>().GetCategories(Stop)).Value!
            .ToDictionary(item => item.Id, item => item.Name);

        IQueryable<Project> query = db.Projects.AsNoTracking();
        if (Moderation)
            EarnedCommission = await query.Where(item => item.PaymentStatus == ProjectPaymentStatus.Paid)
                .SumAsync(item => item.PlatformCommission, Stop);
        else
            query = View is null ? ProjectsController.OpenProjects(query)
                : ProjectsController.ParticipantProjects(query, Account!.Id, View);
        if (Status is { } selectedStatus) query = query.Where(item => item.Status == selectedStatus);
        if (CategoryId is { } selectedCategory) query = query.Where(item => item.CategoryId == selectedCategory);
        if (Search is not null)
        {
            var pattern = "%" + Search.Replace("!", "!!").Replace("%", "!%").Replace("_", "!_") + "%";
            var matchingCategories = db.Categories.Where(item => EF.Functions.ILike(item.Name, pattern, "!"));
            query = query.Where(item => EF.Functions.ILike(item.Title, pattern, "!") ||
                matchingCategories.Any(category => category.Id == item.CategoryId));
        }

        var total = await query.CountAsync(Stop);
        PageCount = (int)Math.Ceiling((double)total / PageSize);
        CurrentPage = Math.Clamp(p ?? 1, 1, Math.Max(PageCount, 1));
        var ordered = Sort switch
        {
            "budget-desc" => query.OrderByDescending(item => item.Budget).ThenByDescending(item => item.PublishedAt),
            "budget-asc" => query.OrderBy(item => item.Budget).ThenByDescending(item => item.PublishedAt),
            "deadline" => query.OrderBy(item => item.Deadline).ThenByDescending(item => item.PublishedAt),
            _ => query.OrderByDescending(item => item.PublishedAt)
        };
        Projects = await ordered.ThenByDescending(item => item.Id).Skip((CurrentPage - 1) * PageSize)
            .Take(PageSize).Select(ProjectsController.ToProjectDto).ToListAsync(Stop);
        return Page();
    }

    public string PageUrl(int number) => Url.Page(Moderation ? "/Admin" : "/Catalog", values: new
    {
        view = View, search = Search, status = Status, categoryId = CategoryId, sort = Sort,
        p = number == 1 ? (int?)null : number
    })!;
}
