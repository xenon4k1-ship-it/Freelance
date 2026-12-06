using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Freelance.Authentication;
using Freelance.Data;
using Freelance.Models;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

var createAdmin = args.FirstOrDefault() == "create-admin";
var builder = WebApplication.CreateBuilder(createAdmin ? [] : args);

builder.Services.AddControllers().AddJsonOptions(options =>
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddRazorPages();
builder.Services.AddProblemDetails();
var cookieSecurity = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
var keysPath = builder.Configuration["DataProtection:KeysPath"];
if (!string.IsNullOrWhiteSpace(keysPath))
{
    var dataProtection = builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(keysPath));
    if (OperatingSystem.IsWindows())
        dataProtection.ProtectKeysWithDpapi();
}

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
{
    options.Cookie.Name = "Freelance.Session";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = cookieSecurity;
    options.ExpireTimeSpan = TimeSpan.FromHours(8);
    options.SlidingExpiration = false;
    options.Events.OnValidatePrincipal = AccountSession.ValidateAsync;
});
builder.Services.AddAntiforgery(options =>
{
    options.HeaderName = "X-CSRF-Token";
    options.Cookie.Name = "Freelance.Antiforgery";
    options.Cookie.SameSite = SameSiteMode.Strict;
    options.Cookie.SecurePolicy = cookieSecurity;
});
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("account", context =>
    {
        var pageRequest = !context.Request.Path.StartsWithSegments("/api");
        var profile = context.Request.Path.Equals("/profile.html", StringComparison.OrdinalIgnoreCase);
        if (pageRequest && (!HttpMethods.IsPost(context.Request.Method) ||
            (profile && !string.Equals(context.Request.Query["handler"], "Password", StringComparison.OrdinalIgnoreCase))))
            return RateLimitPartition.GetNoLimiter("account-page");

        return RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 12, Window = TimeSpan.FromMinutes(1) });
    });
});
builder.Services.AddScoped<IPasswordHasher<User>, PasswordHasher<User>>();
builder.Services.AddScoped<PasswordResetMail>();
builder.Services.AddDbContext<FreelanceDbContext>(options =>
{
    var connectionString = builder.Configuration.GetConnectionString("Freelance");
    if (string.IsNullOrWhiteSpace(connectionString))
    {
        throw new InvalidOperationException("Set the ConnectionStrings:Freelance configuration value.");
    }

    options.UseNpgsql(connectionString);
});

var app = builder.Build();
if (createAdmin)
{
    Environment.ExitCode = await AdminProvisioning.CreateAsync(app.Services, args);
    return;
}

app.UseExceptionHandler();
app.UseStaticFiles();

app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.Use(async (context, next) =>
{
    if (context.Request.Path.StartsWithSegments("/api") &&
        (context.User.Identity?.IsAuthenticated == true || context.Request.Path.StartsWithSegments("/api/account")) &&
        ((!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method) &&
          !HttpMethods.IsOptions(context.Request.Method) && !HttpMethods.IsTrace(context.Request.Method) &&
          string.IsNullOrEmpty(context.Request.Headers["X-CSRF-Token"])) ||
         !await context.RequestServices.GetRequiredService<IAntiforgery>().IsRequestValidAsync(context)))
    {
        await Results.Problem(
            detail: "Не удалось подтвердить сессию. Обновите страницу и повторите действие.",
            statusCode: StatusCodes.Status400BadRequest).ExecuteAsync(context);
        return;
    }

    await next(context);
});
app.MapControllers();
app.MapRazorPages();
app.MapGet("/index.html", (HttpRequest request) => Results.LocalRedirect("/" + request.QueryString));
app.Run();
