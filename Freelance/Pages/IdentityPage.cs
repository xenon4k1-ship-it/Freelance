using Freelance.Authentication;
using Freelance.Controllers;
using Freelance.Dtos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace Freelance.Pages;

[EnableRateLimiting("account")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed class IdentityPage : SitePage
{
    public string Screen => Request.Path.Value?.ToLowerInvariant() ?? "";
    public string Title => Screen switch
    {
        "/register.html" => "Регистрация", "/forgot-password.html" => "Восстановление пароля",
        "/reset-password.html" => "Новый пароль", _ => "Вход"
    };

    public async Task<IActionResult> OnGetAsync()
    {
        await LoadAccount();
        return Account is not null && Screen is "/login.html" or "/register.html" ? LocalRedirect("/") : Page();
    }

    public async Task<IActionResult> OnPostAsync(string? name, string? email, string? password,
        string? confirmation, string? token, [FromServices] PasswordResetMail mail,
        [FromServices] ILogger<AccountController> logger)
    {
        await LoadAccount();
        var api = Api<AccountController>();
        switch (Screen)
        {
            case "/register.html":
                if (Account is not null) return LocalRedirect("/");
                var registration = new RegisterDto { Name = name ?? "", Email = email ?? "", Password = password ?? "" };
                if (Valid(registration) && Completed((await api.Register(registration, Stop)).Result))
                    return LocalRedirect("/");
                break;
            case "/login.html":
                if (Account is not null) return LocalRedirect("/");
                var login = new LoginDto { Email = email ?? "", Password = password ?? "" };
                if (Valid(login) && Completed((await api.Login(login, Stop)).Result))
                    return LocalRedirect("/");
                break;
            case "/forgot-password.html":
                var request = new ForgotPasswordDto { Email = email ?? "" };
                if (Valid(request) && Completed(await api.ForgotPassword(request, mail, logger, Stop)))
                {
                    Notice = "Если аккаунт существует, мы отправим ссылку для восстановления пароля.";
                    return LocalRedirect("/forgot-password.html");
                }
                break;
            case "/reset-password.html":
                if (password != confirmation) ModelState.AddModelError("", "Пароли не совпадают.");
                var reset = new ResetPasswordDto { Token = token ?? "", NewPassword = password ?? "" };
                if (Valid(reset) && Completed(await api.ResetPassword(reset, Stop)))
                {
                    await api.Logout();
                    Notice = "Пароль изменён. Войдите с новым паролем.";
                    return LocalRedirect("/login.html");
                }
                break;
        }
        return Page();
    }
}
