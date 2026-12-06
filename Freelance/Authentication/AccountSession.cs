using System.Globalization;
using System.Security.Claims;
using Freelance.Data;
using Freelance.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;

namespace Freelance.Authentication;

internal static class AccountSession
{
    private const string VersionClaim = "freelance:session-version";

    public static Task SignInAsync(HttpContext context, User user)
    {
        var scheme = CookieAuthenticationDefaults.AuthenticationScheme;
        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString(CultureInfo.InvariantCulture)),
            new Claim(VersionClaim, user.SessionVersion.ToString(CultureInfo.InvariantCulture))
        ], scheme);
        return context.SignInAsync(scheme, new ClaimsPrincipal(identity));
    }

    public static async Task ValidateAsync(CookieValidatePrincipalContext context)
    {
        var id = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        // Cookies issued before password changes were supported belong to version zero.
        var version = context.Principal?.FindFirstValue(VersionClaim) ?? "0";
        if (int.TryParse(id, out var userId) && long.TryParse(version, out var sessionVersion))
        {
            var db = context.HttpContext.RequestServices.GetRequiredService<FreelanceDbContext>();
            var valid = await db.Users.AnyAsync(user => user.Id == userId &&
                user.PasswordHash != null && user.SessionVersion == sessionVersion,
                context.HttpContext.RequestAborted);
            if (valid)
                return;
        }

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(context.Scheme.Name);
    }
}
