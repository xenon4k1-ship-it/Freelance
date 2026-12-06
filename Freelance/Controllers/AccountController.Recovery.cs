using System.Net.Mail;
using System.Security.Cryptography;
using System.Text;
using Freelance.Authentication;
using Freelance.Dtos;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Freelance.Controllers;

public sealed partial class AccountController
{
    [HttpPost("forgot-password")]
    [EnableRateLimiting("account")]
    public async Task<IActionResult> ForgotPassword(
        ForgotPasswordDto request,
        [FromServices] PasswordResetMail mail,
        [FromServices] ILogger<AccountController> logger,
        CancellationToken cancellationToken)
    {
        var token = WebEncoders.Base64UrlEncode(RandomNumberGenerator.GetBytes(32));
        var link = mail.BuildLink(token);
        if (link is null)
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, detail: "Восстановление пароля временно недоступно.");

        var email = NormalizeEmail(request.Email);
        var account = await db.Users.AsNoTracking().Where(user => user.Email == email && user.PasswordHash != null)
            .Select(user => new { user.Id, user.SessionVersion }).SingleOrDefaultAsync(cancellationToken);
        if (account is null)
            return Accepted();

        var tokenHash = HashToken(token);
        var expiresAt = DateTime.UtcNow.AddMinutes(15);
        var throttleUntil = expiresAt.AddMinutes(-1);
        var users = db.Users.Where(user => user.Id == account.Id && user.SessionVersion == account.SessionVersion);
        var updated = await users.Where(user => user.ResetTokenExpiresAt == null || user.ResetTokenExpiresAt <= throttleUntil)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(user => user.ResetTokenHash, tokenHash)
                .SetProperty(user => user.ResetTokenExpiresAt, expiresAt), cancellationToken);
        if (updated == 0)
            return Accepted();

        try
        {
            await mail.SendAsync(email, link, cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested &&
            exception is SmtpException or IOException or UnauthorizedAccessException or FormatException or OperationCanceledException)
        {
            logger.LogWarning("Password reset delivery failed for account {Id} ({ErrorType}).",
                account.Id, exception.GetType().Name);
            await users.Where(user => user.ResetTokenHash == tokenHash).ExecuteUpdateAsync(setters => setters
                .SetProperty(user => user.ResetTokenHash, (string?)null)
                .SetProperty(user => user.ResetTokenExpiresAt, (DateTime?)null), cancellationToken);
        }

        return Accepted();
    }

    [HttpPost("reset-password")]
    [EnableRateLimiting("account")]
    public async Task<IActionResult> ResetPassword(ResetPasswordDto request, CancellationToken cancellationToken)
    {
        var tokenHash = HashToken(request.Token);
        var account = await db.Users.AsNoTracking()
            .SingleOrDefaultAsync(user => user.ResetTokenHash == tokenHash && user.PasswordHash != null, cancellationToken);
        if (account is null || account.ResetTokenExpiresAt is not DateTime expiry || expiry <= DateTime.UtcNow)
            return InvalidResetToken();

        var passwordHash = passwordHasher.HashPassword(account, request.NewPassword);
        var now = DateTime.UtcNow;
        var updated = await db.Users.Where(user => user.Id == account.Id && user.SessionVersion == account.SessionVersion &&
                user.ResetTokenHash == tokenHash && user.ResetTokenExpiresAt > now)
            .ExecuteUpdateAsync(setters => setters
                .SetProperty(user => user.PasswordHash, passwordHash)
                .SetProperty(user => user.SessionVersion, user => user.SessionVersion + 1)
                .SetProperty(user => user.ResetTokenHash, (string?)null)
                .SetProperty(user => user.ResetTokenExpiresAt, (DateTime?)null), cancellationToken);

        return updated == 0 ? InvalidResetToken() : NoContent();
    }

    private static string HashToken(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private ObjectResult InvalidResetToken() =>
        Problem(statusCode: StatusCodes.Status400BadRequest, detail: "Ссылка недействительна или срок её действия истёк.");
}
