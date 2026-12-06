using System.Security.Claims;
using Freelance.Authentication;
using Freelance.Data;
using Freelance.Dtos;
using Freelance.Models;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Freelance.Controllers;

[ApiController]
[Route("api/account")]
[ResponseCache(Location = ResponseCacheLocation.None, NoStore = true)]
public sealed partial class AccountController(
    FreelanceDbContext db, IPasswordHasher<User> passwordHasher, IAntiforgery antiforgery,
    IWebHostEnvironment environment) : ControllerBase
{
    [HttpGet("session")]
    public async Task<AccountSessionDto> GetSession(CancellationToken cancellationToken)
    {
        var user = await FindAccountAsync(cancellationToken);
        return new AccountSessionDto(user is null ? null : ToProfile(user),
            antiforgery.GetAndStoreTokens(HttpContext).RequestToken!);
    }

    [HttpPost("register")]
    [EnableRateLimiting("account")]
    public async Task<ActionResult<ProfileDto>> Register(RegisterDto request, CancellationToken cancellationToken)
    {
        var user = new User
        {
            Name = request.Name.Trim(),
            Email = NormalizeEmail(request.Email),
            Role = UserRole.Member
        };
        user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
        db.Users.Add(user);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: FreelanceDbContext.UniqueUserEmailIndex
        })
        {
            return Problem(statusCode: StatusCodes.Status409Conflict, detail: "Пользователь с таким email уже существует.");
        }

        await AccountSession.SignInAsync(HttpContext, user);
        return CreatedAtAction(nameof(GetProfile), ToProfile(user));
    }

    [HttpPost("login")]
    [EnableRateLimiting("account")]
    public async Task<ActionResult<ProfileDto>> Login(LoginDto request, CancellationToken cancellationToken)
    {
        var email = NormalizeEmail(request.Email);
        var user = await db.Users.SingleOrDefaultAsync(item => item.Email == email, cancellationToken);
        if (user?.PasswordHash is null)
            return InvalidLogin();

        var verification = passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.Password);
        if (verification == PasswordVerificationResult.Failed)
            return InvalidLogin();
        if (verification == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = passwordHasher.HashPassword(user, request.Password);
            try
            {
                await db.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateConcurrencyException)
            {
                return InvalidLogin();
            }
        }

        await AccountSession.SignInAsync(HttpContext, user);
        return ToProfile(user);
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        return NoContent();
    }

    [HttpGet("profile")]
    public async Task<ActionResult<ProfileDto>> GetProfile(CancellationToken cancellationToken)
    {
        var user = await FindAccountAsync(cancellationToken);
        return user is null ? Unauthorized() : ToProfile(user);
    }

    [HttpPut("profile")]
    public async Task<ActionResult<ProfileDto>> UpdateProfile(UpdateProfileDto request, CancellationToken cancellationToken)
    {
        var user = await FindAccountAsync(cancellationToken);
        if (user is null)
            return Unauthorized();

        if (user.Role != UserRole.Member &&
            (request.Bio is not null || request.Skills is not null || request.PortfolioLinks is not null))
            return StatusCode(StatusCodes.Status403Forbidden);

        if (request.Skills?.Any(skill => string.IsNullOrWhiteSpace(skill) || skill.Trim().Length > 50) == true)
            ModelState.AddModelError(nameof(request.Skills), "Каждый навык должен содержать от 1 до 50 символов.");
        if (request.PortfolioLinks?.Any(link => !IsPortfolioLink(link)) == true)
            ModelState.AddModelError(nameof(request.PortfolioLinks), "Укажите ссылки HTTP или HTTPS длиной до 500 символов.");
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        user.Name = request.Name.Trim();
        if (request.Bio is not null)
            user.Bio = string.IsNullOrWhiteSpace(request.Bio) ? null : request.Bio.Trim();
        if (request.Skills is not null)
            user.Skills = request.Skills.Select(skill => skill.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (request.PortfolioLinks is not null)
            user.PortfolioLinks = request.PortfolioLinks.Select(link => link.Trim()).Distinct().ToArray();
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ChangedSession();
        }
        return ToProfile(user);
    }

    [HttpPut("password")]
    [EnableRateLimiting("account")]
    public async Task<IActionResult> ChangePassword(ChangePasswordDto request, CancellationToken cancellationToken)
    {
        var user = await FindAccountAsync(cancellationToken);
        if (user?.PasswordHash is null)
            return Unauthorized();
        if (passwordHasher.VerifyHashedPassword(user, user.PasswordHash, request.CurrentPassword) ==
            PasswordVerificationResult.Failed)
            ModelState.AddModelError(nameof(request.CurrentPassword), "Неверный текущий пароль.");
        if (request.NewPassword == request.CurrentPassword)
            ModelState.AddModelError(nameof(request.NewPassword), "Новый пароль должен отличаться от текущего.");
        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        user.PasswordHash = passwordHasher.HashPassword(user, request.NewPassword);
        user.SessionVersion++;
        user.ResetTokenHash = null;
        user.ResetTokenExpiresAt = null;
        db.Entry(user).Property(item => item.ResetTokenHash).IsModified = true;
        db.Entry(user).Property(item => item.ResetTokenExpiresAt).IsModified = true;
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            return ChangedSession();
        }

        await AccountSession.SignInAsync(HttpContext, user);
        return NoContent();
    }

    private Task<User?> FindAccountAsync(CancellationToken cancellationToken)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id))
            return Task.FromResult<User?>(null);

        return db.Users.SingleOrDefaultAsync(user => user.Id == id && user.PasswordHash != null, cancellationToken);
    }

    private ObjectResult InvalidLogin() =>
        Problem(statusCode: StatusCodes.Status401Unauthorized, detail: "Неверный email или пароль.");

    private ObjectResult ChangedSession() =>
        Problem(statusCode: StatusCodes.Status409Conflict, detail: "Сессия изменилась. Войдите в аккаунт снова.");

    private static string NormalizeEmail(string email) => email.Trim().ToLowerInvariant();

    private static bool IsPortfolioLink(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Trim().Length <= 500 &&
        Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri) &&
        uri.Scheme is "http" or "https" && uri.Host.Length > 0 && uri.UserInfo.Length == 0;

    private static ProfileDto ToProfile(User user) =>
        new(user.Id, user.Name, user.Email, user.Role, user.Bio, user.Skills, user.PortfolioLinks);
}
