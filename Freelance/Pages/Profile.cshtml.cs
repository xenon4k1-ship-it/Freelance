using Freelance.Controllers;
using Freelance.Dtos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Freelance.Pages;

[EnableRateLimiting("account")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class ProfilePage : SitePage
{
    public BalanceDto? Balance { get; private set; }

    private async Task Load()
    {
        await LoadAccount();
        if (IsMember)
            Balance = (await Api<AccountController>().GetBalance(Stop)).Value;
    }

    public Task OnGetAsync() => Load();

    private async Task<IActionResult> Save(object data, Func<AccountController, Task<IActionResult?>> operation, string message)
    {
        if (Valid(data) && Completed(await operation(Api<AccountController>())))
        {
            Notice = message;
            return RedirectToPage();
        }
        await Load();
        return Page();
    }

    public async Task<IActionResult> OnPostProfileAsync(string? name, string? bio, string? skills, string? links)
    {
        await LoadAccount();
        var request = new UpdateProfileDto
        {
            Name = name ?? "", Bio = IsMember ? bio ?? "" : null,
            Skills = IsMember ? Split(skills, ',') : null, PortfolioLinks = IsMember ? Split(links, '\n') : null
        };
        return await Save(request, async api => (await api.UpdateProfile(request, Stop)).Result, "Профиль сохранён.");
    }

    private static string[] Split(string? value, char delimiter) =>
        (value ?? "").Split(delimiter, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    public Task<IActionResult> OnPostPasswordAsync(string? currentPassword, string? newPassword, string? confirmation)
    {
        if (newPassword != confirmation) ModelState.AddModelError("", "Пароли не совпадают.");
        var request = new ChangePasswordDto { CurrentPassword = currentPassword ?? "", NewPassword = newPassword ?? "" };
        return Save(request, async api => await api.ChangePassword(request, Stop), "Пароль изменён.");
    }

    public Task<IActionResult> OnPostBalanceAsync(string? amount, Guid requestId, bool withdraw)
    {
        var request = new TestBalanceAmountDto { Amount = FormAmount(amount, nameof(amount)), RequestId = requestId };
        return Save(request, async api => withdraw ? await api.WithdrawTestFunds(request, Stop) :
            await api.AddTestTopUp(request, Stop), withdraw ? "Тестовые средства выведены." : "Тестовый баланс пополнен.");
    }

    public async Task<IActionResult> OnPostPreferencesAsync(string? mode)
    {
        await LoadAccount();
        if (!IsMember) return StatusCode(403);
        if (mode is not ("date" or "days")) return BadRequest();
        Response.Cookies.Append($"Freelance.Deadline.{Account!.Id}", mode, new CookieOptions
        {
            HttpOnly = true, Secure = Request.IsHttps, SameSite = SameSiteMode.Lax, MaxAge = TimeSpan.FromDays(365)
        });
        Notice = "Настройка сохранена.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostLogoutAsync()
    {
        await Api<AccountController>().Logout();
        return LocalRedirect("/");
    }

    public static string Operation(string kind) => kind switch
    {
        "Withdrawal" => "Тестовый вывод", "Reservation" => "Резерв бюджета", "Payout" => "Оплата работы",
        "Refund" => "Возврат бюджета", _ => "Пополнение"
    };
}
