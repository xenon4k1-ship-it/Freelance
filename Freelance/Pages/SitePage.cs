using System.Globalization;
using Freelance.Controllers;
using Freelance.Data;
using Freelance.Dtos;
using Freelance.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace Freelance.Pages;

public abstract class SitePage : PageModel
{
    private static readonly CultureInfo Russian = CultureInfo.GetCultureInfo("ru-RU");
    protected CancellationToken Stop => HttpContext.RequestAborted;
    public ProfileDto? Account { get; private set; }
    public bool IsAdmin => Account?.Role == UserRole.Administrator;
    public bool IsMember => Account?.Role == UserRole.Member;
    public int UnreadNotifications { get; private set; }
    public bool ShowDays => Account is not null && Request.Cookies[$"Freelance.Deadline.{Account.Id}"] == "days";
    [TempData] public string? Notice { get; set; }
    public string? Failure { get; private set; }
    protected T Api<T>() where T : ControllerBase
    {
        var controller = ActivatorUtilities.CreateInstance<T>(HttpContext.RequestServices);
        controller.ControllerContext = new ControllerContext(
            new ActionContext(HttpContext, RouteData, new ControllerActionDescriptor(), ModelState));
        return controller;
    }

    protected async Task LoadAccount()
    {
        Account = (await Api<AccountController>().GetProfile(Stop)).Value;
        if (Account is not null)
        {
            var userId = Account.Id;
            var db = HttpContext.RequestServices.GetRequiredService<FreelanceDbContext>();
            UnreadNotifications = await db.ProjectNotifications.CountAsync(
                item => item.RecipientId == userId && item.ReadAt == null, Stop);
        }
    }

    protected bool Completed(IActionResult? result)
    {
        if (result is not IStatusCodeActionResult status || status.StatusCode is null or < 400)
            return true;
        Response.StatusCode = status.StatusCode.Value;
        Failure = (result as ObjectResult)?.Value is ProblemDetails problem ? problem.Detail : null;
        Failure ??= status.StatusCode switch
        {
            401 => "Войдите в аккаунт.",
            403 => "У вас нет доступа к этому действию.",
            404 => "Запись не найдена или недоступна.",
            _ => "Не удалось выполнить действие."
        };
        return false;
    }

    protected bool Valid(object data)
    {
        TryValidateModel(data);
        if (ModelState.IsValid)
            return true;
        Response.StatusCode = 400;
        return false;
    }

    protected decimal FormAmount(string? value, string field)
    {
        if (decimal.TryParse(value?.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out var amount))
            return amount;
        ModelState.AddModelError(field, "Введите сумму в рублях.");
        return 0;
    }

    public static string Money(decimal amount) => amount.ToString("C", Russian);
    public static string Time(DateTime value) => value.ToString("g", Russian);
    public string Deadline(DateOnly value, DateTime start)
    {
        if (!ShowDays) return value.ToString("d MMM yyyy", Russian);
        return DayCount(value.DayNumber - DateOnly.FromDateTime(start).DayNumber);
    }

    protected static string DayCount(int days)
    {
        var last = Math.Abs(days % 10);
        var teens = Math.Abs(days % 100) is >= 11 and <= 14;
        return $"{days} {(teens ? "дней" : last == 1 ? "день" : last is >= 2 and <= 4 ? "дня" : "дней")}";
    }
    public static string Label(ProjectStatus status) => status switch
    {
        ProjectStatus.Open => "Открыт",
        ProjectStatus.AwaitingConfirmation => "Ожидает подтверждения",
        ProjectStatus.InProgress => "В работе",
        ProjectStatus.UnderReview => "На проверке",
        ProjectStatus.Completed => "Завершён",
        _ => "Закрыт"
    };
}

